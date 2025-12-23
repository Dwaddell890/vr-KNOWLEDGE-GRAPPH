using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// On-demand VR knowledge graph - spawns nodes ONLY when trigger is pressed on a sphere
/// Updated for Unity XR Interaction Toolkit 3.0+
/// 
/// VR INTERACTION:
/// - Point VR controller at a sphere and PRESS TRIGGER to spawn connected spheres
/// - Physics runs continuously to organize the graph
/// - Each trigger press spawns new nodes
/// </summary>
public class PhysicsGraph : MonoBehaviour
{
    //
    // INSPECTOR SETTINGS
  

    [Header("Prefabs and Spawn Settings")]
    [Tooltip("Optional prefab for nodes. If null, creates default spheres")]
    public GameObject nodePrefab;

    [Tooltip("Create a single starter node on scene load")]
    public bool createStarterNode = true;

    [Tooltip("Position where the first node spawns")]
    public Vector3 starterNodePosition = Vector3.zero;

    [Tooltip("Number of new nodes to spawn when a sphere is clicked")]
    [Range(1, 10)]
    public int nodesPerClick = 3;

    [Tooltip("Distance new nodes spawn from clicked node")]
    public float spawnDistance = 2f;

    [Header("Physics Parameters")]
    [Tooltip("Force pushing nodes away from each other")]
    public float repulsionForce = 10f;

    [Tooltip("Strength of spring connections between nodes")]
    public float springStrength = 3f;

    [Tooltip("Desired rest length of spring connections")]
    public float springLength = 2f;

    [Tooltip("Maximum distance at which repulsion still applies")]
    public float maxRepulsionDistance = 10f;

    [Tooltip("Damping applied to slow down node movement")]
    public float damping = 2f;

    [Tooltip("Maximum force per node per frame")]
    public float maxForcePerNode = 50f;

    [Header("VR Controllers")]
    [Tooltip("Left hand XR Ray Interactor (auto-detected if null)")]
    public UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor leftHandRay;

    [Tooltip("Right hand XR Ray Interactor (auto-detected if null)")]
    public UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor rightHandRay;

    // PUBLIC VARIABLES (visible in inspector for debugging)
    

    [Header("Runtime State (Read-Only)")]
    public List<Rigidbody> nodeBodies = new();
    public List<(Rigidbody, Rigidbody)> edges = new();
    public int totalNodesSpawned = 0;

   
    // PRIVATE VARIABLES
  

    /// <summary>
    /// Tracks which interactors triggered select this frame (for XR Toolkit 3.0+)
    /// This set is populated when trigger is pressed and cleared after processing
    /// </summary>
    private HashSet<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor> triggerPressedThisFrame = new();

    
    // UNITY LIFECYCLE
\

    /// <summary>
    /// Initialize graph and find VR controllers on start
    /// </summary>
    void Start()
    {
        // Add delay for VR initialization
        StartCoroutine(InitializeAfterVRReady());
    }

    /// <summary>
    /// Wait for VR to fully initialize before setting up graph
    /// </summary>
    System.Collections.IEnumerator InitializeAfterVRReady()
    {
        // Wait a few frames for VR subsystems to initialize
        yield return new WaitForSeconds(0.5f);

        Debug.Log("[PhysicsGraph] Initializing...");

        // Only create starter node if enabled
        if (createStarterNode)
        {
            CreateStarterNode();
        }

        FindVRControllers();
        SubscribeToInteractorEvents();

        Debug.Log("[PhysicsGraph] Initialization complete!");
    }

    /// <summary>
    /// Physics update - applies forces continuously
    /// </summary>
    void FixedUpdate()
    {
        // Only apply physics if we have nodes
        if (nodeBodies.Count > 0)
        {
            ApplyRepulsion();
            ApplySprings();
        }
    }

    /// <summary>
    /// Check for VR trigger presses each frame
    /// </summary>
    void Update()
    {
        CheckVRTrigger(leftHandRay);
        CheckVRTrigger(rightHandRay);
    }

    /// <summary>
    /// Clear trigger tracking at end of each frame
    /// </summary>
    void LateUpdate()
    {
        triggerPressedThisFrame.Clear();
    }

    /// <summary>
    /// Clean up event subscriptions when destroyed
    /// </summary>
    void OnDestroy()
    {
        UnsubscribeFromInteractorEvents();
    }


    // VR CONTROLLER SETUP & INTERACTION


    /// <summary>
    /// Automatically finds VR ray interactors in the scene
    /// Looks for objects with "left" or "right" in their names
    /// </summary>
    void FindVRControllers()
    {
        // Only search if not manually assigned
        if (leftHandRay == null || rightHandRay == null)
        {
            // Use FindObjectsByType (non-allocating, faster than FindObjectsOfType)
            UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor[] allRays =
                FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(FindObjectsSortMode.None);

            Debug.Log($"[PhysicsGraph] Found {allRays.Length} ray interactors in scene");

            foreach (var ray in allRays)
            {
                string nameLower = ray.name.ToLower();
                Debug.Log($"[PhysicsGraph] Checking ray: {ray.name}");

                if (nameLower.Contains("left") && leftHandRay == null)
                    leftHandRay = ray;
                else if (nameLower.Contains("right") && rightHandRay == null)
                    rightHandRay = ray;
            }
        }

        // Validation
        if (leftHandRay == null && rightHandRay == null)
        {
            Debug.LogWarning("PhysicsGraph: No VR Ray Interactors found! Graph will work but VR interaction won't. Assign controllers manually in Inspector.");
        }
        else
        {
            Debug.Log($"PhysicsGraph: Controllers ready - Left: {leftHandRay?.name ?? "None"}, Right: {rightHandRay?.name ?? "None"}");
        }
    }

    /// <summary>
    /// Subscribe to XR Interaction Toolkit events for trigger detection
    /// This is the recommended approach for XR Toolkit 3.0+
    /// </summary>
    void SubscribeToInteractorEvents()
    {
        try
        {
            if (leftHandRay != null)
            {
                leftHandRay.selectEntered.AddListener(OnSelectEntered);
                Debug.Log("[PhysicsGraph] Subscribed to left hand events");
            }

            if (rightHandRay != null)
            {
                rightHandRay.selectEntered.AddListener(OnSelectEntered);
                Debug.Log("[PhysicsGraph] Subscribed to right hand events");
            }

            if (leftHandRay == null && rightHandRay == null)
            {
                Debug.LogWarning("[PhysicsGraph] No controllers to subscribe to - VR interaction disabled");
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[PhysicsGraph] Error subscribing to events: {e.Message}");
        }
    }

    /// <summary>
    /// Unsubscribe from XR Interaction Toolkit events
    /// </summary>
    void UnsubscribeFromInteractorEvents()
    {
        if (leftHandRay != null)
        {
            leftHandRay.selectEntered.RemoveListener(OnSelectEntered);
        }

        if (rightHandRay != null)
        {
            rightHandRay.selectEntered.RemoveListener(OnSelectEntered);
        }
    }

    /// <summary>
    /// Called by XR Interaction Toolkit when select (trigger) is pressed
    /// Tracks which interactor fired this frame
    /// CRITICAL: This is the ONLY way to detect trigger presses
    /// </summary>
    /// <param name="args">Event arguments containing interactor info</param>
    void OnSelectEntered(SelectEnterEventArgs args)
    {
        var rayInteractor = args.interactorObject as UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor;
        if (rayInteractor != null)
        {
            Debug.Log($"[PhysicsGraph] ✓ Trigger pressed on {rayInteractor.name}");
            triggerPressedThisFrame.Add(rayInteractor);
        }
    }

    /// <summary>
    /// Checks if a VR controller is pointing at a node and trigger is pressed
    /// This is called every frame for both controllers
    /// ONLY spawns if trigger was actually pressed this frame
    /// </summary>
    /// <param name="rayInteractor">The VR controller to check</param>
    void CheckVRTrigger(UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor rayInteractor)
    {
        // Skip if controller not assigned
        if (rayInteractor == null) return;

        // CRITICAL CHECK: Only process if this controller's trigger was pressed this frame
        if (!triggerPressedThisFrame.Contains(rayInteractor)) return;

        // Check if the ray is currently hitting something in 3D space
        if (rayInteractor.TryGetCurrent3DRaycastHit(out RaycastHit hit))
        {
            // Get the rigidbody of the hit object
            Rigidbody hitRb = hit.collider.attachedRigidbody;

            // Verify it's one of our graph nodes
            if (hitRb != null && nodeBodies.Contains(hitRb))
            {
                HandleNodeClick(hitRb);

                // Remove from set to prevent multiple spawns from same trigger press
                triggerPressedThisFrame.Remove(rayInteractor);
            }
        }
    }

    /// <summary>
    /// Handles node click - spawns new connected nodes
    /// ONLY called when trigger is confirmed pressed on a valid node
    /// </summary>
    /// <param name="clickedNode">The node that was clicked</param>
    void HandleNodeClick(Rigidbody clickedNode)
    {
        if (clickedNode == null)
        {
            Debug.LogWarning("[VR] Tried to handle click on null node!");
            return;
        }

        Debug.Log($"[VR] ⚡ SPAWNING {nodesPerClick} nodes from: {clickedNode.name}");

        // Flash the clicked node for visual feedback
        FlashNode(clickedNode);

        // Spawn multiple new nodes around the clicked node
        for (int i = 0; i < nodesPerClick; i++)
        {
            SpawnConnectedNode(clickedNode);
        }
    }

    // ═══════════════════════════════════════════════════════
    // NODE CREATION & GRAPH BUILDING
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// Creates the initial starter node at the specified position
    /// </summary>
    void CreateStarterNode()
    {
        Debug.Log("[PhysicsGraph] Creating starter node...");

        nodeBodies.Clear();
        edges.Clear();
        totalNodesSpawned = 0;

        Rigidbody starterNode = CreateNode(starterNodePosition);
        if (starterNode != null)
        {
            starterNode.name = "StarterNode";
            Debug.Log($"[PhysicsGraph] ✓ Starter node created at {starterNodePosition}");
        }
    }

    /// <summary>
    /// Creates a single node at the specified position
    /// </summary>
    /// <param name="position">World position for new node</param>
    /// <returns>Rigidbody of the created node</returns>
    Rigidbody CreateNode(Vector3 position)
    {
        GameObject obj;

        try
        {
            // Create visual representation
            if (nodePrefab == null)
            {
                // Fallback: create default sphere
                obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                obj.transform.localScale = Vector3.one * 0.5f;
                obj.transform.position = position;
                obj.name = $"GraphNode_{totalNodesSpawned}";

                // Ensure material is VR-compatible
                Renderer renderer = obj.GetComponent<Renderer>();
                if (renderer != null && renderer.material != null)
                {
                    // Use Standard shader for VR compatibility
                    renderer.material.shader = Shader.Find("Standard");
                    renderer.material.color = Color.cyan;
                }
            }
            else
            {
                obj = Instantiate(nodePrefab, position, Quaternion.identity);
                obj.name = $"GraphNode_{totalNodesSpawned}";
            }

            // Setup rigidbody for physics
            Rigidbody rb = obj.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = obj.AddComponent<Rigidbody>();
            }

            rb.useGravity = false;
            rb.linearDamping = damping;
            rb.angularDamping = damping;
            rb.mass = 1f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            // Ensure collider exists for raycasting
            if (obj.GetComponent<Collider>() == null)
            {
                SphereCollider col = obj.AddComponent<SphereCollider>();
                col.radius = 0.25f;
            }

            nodeBodies.Add(rb);
            totalNodesSpawned++;

            return rb;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[PhysicsGraph] ERROR creating node: {e.Message}\n{e.StackTrace}");
            return null;
        }
    }

    /// <summary>
    /// Spawns a new node connected to the specified parent node
    /// Called when a node is clicked with trigger
    /// </summary>
    /// <param name="parentNode">Node to connect the new node to</param>
    void SpawnConnectedNode(Rigidbody parentNode)
    {
        if (parentNode == null)
        {
            Debug.LogWarning("[PhysicsGraph] Tried to spawn node with null parent!");
            return;
        }

        // Position new node randomly around parent at spawn distance
        Vector3 randomDirection = Random.onUnitSphere;
        Vector3 newPos = parentNode.position + randomDirection * spawnDistance;

        // Create node and connection
        Rigidbody newNode = CreateNode(newPos);

        if (newNode != null)
        {
            edges.Add((parentNode, newNode));

            // Give it a small initial velocity away from parent for visual effect
            Vector3 pushDirection = (newPos - parentNode.position).normalized;
            newNode.linearVelocity = pushDirection * 2f;

            Debug.Log($"[PhysicsGraph] ✓ Node spawned. Total: {nodeBodies.Count} nodes, {edges.Count} edges");
        }
    }

    // ═══════════════════════════════════════════════════════
    // VISUAL FEEDBACK
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// Flashes a node white briefly when clicked for visual feedback
    /// </summary>
    /// <param name="node">Node to flash</param>
    void FlashNode(Rigidbody node)
    {
        if (node == null) return;

        Renderer r = node.GetComponent<Renderer>();
        if (r != null)
        {
            StartCoroutine(FlashNodeCoroutine(r));
        }
    }

    /// <summary>
    /// Coroutine that flashes node white then back to original color
    /// </summary>
    System.Collections.IEnumerator FlashNodeCoroutine(Renderer renderer)
    {
        Color originalColor = renderer.material.color;
        renderer.material.color = Color.white;
        yield return new WaitForSeconds(0.1f);
        renderer.material.color = originalColor;
    }

    // ═══════════════════════════════════════════════════════
    // PHYSICS FORCES
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// Applies repulsion forces between all node pairs
    /// Prevents nodes from clustering together
    /// Uses inverse square law: F = k / d²
    /// </summary>
    void ApplyRepulsion()
    {
        for (int i = 0; i < nodeBodies.Count; i++)
        {
            var a = nodeBodies[i];
            if (a == null) continue;

            Vector3 totalForce = Vector3.zero;

            // Calculate repulsion from all other nodes
            for (int j = 0; j < nodeBodies.Count; j++)
            {
                if (i == j) continue;

                var b = nodeBodies[j];
                if (b == null) continue;

                Vector3 dir = a.position - b.position;
                float dist = dir.magnitude;

                if (dist < 0.1f) dist = 0.1f;
                if (dist > maxRepulsionDistance) continue;

                float forceMag = repulsionForce / (dist * dist);
                totalForce += dir.normalized * forceMag;
            }

            // Apply clamped force
            Vector3 clamped = Vector3.ClampMagnitude(totalForce, maxForcePerNode);
            a.AddForce(clamped, ForceMode.Force);
        }
    }

    /// <summary>
    /// Applies spring forces to connected nodes
    /// Springs pull nodes together when too far, push apart when too close
    /// Maintains desired connection length (Hooke's Law: F = k * Δx)
    /// </summary>
    void ApplySprings()
    {
        foreach (var (a, b) in edges)
        {
            if (a == null || b == null) continue;

            Vector3 dir = b.position - a.position;
            float dist = dir.magnitude;
            if (dist < 0.001f) continue;

            // Calculate spring force
            Vector3 force = dir.normalized * ((dist - springLength) * springStrength);
            force = Vector3.ClampMagnitude(force, maxForcePerNode * 0.5f);

            // Apply equal and opposite forces
            a.AddForce(force, ForceMode.Force);
            b.AddForce(-force, ForceMode.Force);
        }
    }
}