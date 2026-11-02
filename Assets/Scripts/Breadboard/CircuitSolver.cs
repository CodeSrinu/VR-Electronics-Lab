using System.Collections.Generic;
using UnityEngine;
using Simulation.Core;

public class CircuitSolver : MonoBehaviour
{
    [Header("Ref")]
    public BreadboardManager breadboardManager;

    [Header("Voltage")]
    public float supplyVoltage = 5f;

    private float simulationStepRate = 50f; //solves per second
    private float simulationTimer = 0f;
    private bool hasDynamicComponents = false;

    private Dictionary<string, Node> nodeMap = new Dictionary<string, Node>();
    private List<CircuitComponent> components = new List<CircuitComponent>();

    private CircuitEngine engine = new CircuitEngine();
    int nextNodeId;

    private void Update()
    {
        if(!hasDynamicComponents) return;

        float stepInterval = 1f /simulationStepRate;
        simulationTimer += Time.deltaTime;

        if(simulationTimer >= stepInterval)
        {
            simulationTimer = 0f;
            SolveStep(stepInterval);
        }
    }

    public void Solve()
    {
        if (hasDynamicComponents) return;
        SolveStep(0f);
    }

    public void SetHasDynamicComponents(bool value)
    {
        hasDynamicComponents = value;
    }

    private void SolveStep(float deltaTime)
    {
        nodeMap.Clear();
        nextNodeId = 0;

        //creating nodeMap
        foreach (CircuitComponent comp in components)
        {
            foreach (ComponentLeg leg in comp.legs)
            {
                if (!leg.isSnapped) continue;

                string key = GetKeyNode(leg);
                if (!nodeMap.ContainsKey(key))
                {
                    nodeMap[key] = new Node(nextNodeId++);
                }
                leg.node = nodeMap[key];
            }
        }

        MergeWireNodes();

        //setting battery
        foreach (CircuitComponent comp in components)
        {
            if (comp is BatteryComponent battery)
            {
                if (battery.isPowerOn && battery.legs[0].node != null && battery.legs[1].node != null)
                {
                    battery.legs[0].node.voltage = supplyVoltage;
                    battery.legs[1].node.voltage = 0f;
                }
            }
        }

        if (IsCircuitValid())
        {
            // Iterative solve for non-linear components (like LEDs)
            // We solve the circuit, update component resistances based on results, and repeat until convergence
            int maxIterations = 5;
            for (int i = 0; i < maxIterations; i++)
            {
                SolveNodalAnalysis(deltaTime);

                // Update internal states of components (e.g., LED resistance based on V_drop)
                foreach(CircuitComponent comp in components)
                {
                    comp.UpdateState(deltaTime, nodeMap);
                }
            }

            foreach (CircuitComponent comp in components)
            {
                comp.Simulate(this);
            }
        }
        else
        {
            foreach(CircuitComponent comp in components)
            {
                comp.ResetState();
            }
        }
    }

    public void RegisterComponent(CircuitComponent comp)
    {
        if (!components.Contains(comp))
        {
            components.Add(comp);
            RefreshDynamicFlag();
            Solve();
        }
    }

    public void UnRegisterComponent(CircuitComponent comp)
    {
        components.Remove(comp);

        foreach (ComponentLeg leg in comp.legs)
        {
            leg.node = null;
        }

        comp.ResetState();
        RefreshDynamicFlag();

        Solve();
    }

    private void RefreshDynamicFlag()
    {
        hasDynamicComponents = false;

        foreach (CircuitComponent comp in components)
        {
            if(comp is CapacitorComponent)
            {
                hasDynamicComponents = true;
                return;
            }
        }
    }

    private string GetKeyNode(ComponentLeg leg)
    {
        if (leg.snapTarget != null)
        {
            return leg.snapTarget.nodeKey;
        }

        GridRegion legRegion = leg.snappedRegion;

        Vector3 legLocalPos = breadboardManager.breadboardRoot.InverseTransformPoint(leg.transform.position);
        Vector3 legPosRelToRegion = legLocalPos - legRegion.localOrigin;

        if (legRegion.connectivityType == GridRegion.ConnectivityType.rowsConnected)
        {
            int col;
            if (legRegion.isSegmentedCol)
            {
                col = 0;
                float minDistance = Mathf.Infinity;
                for (int c = 0; c < legRegion.columns; c++)
                {
                    float colZPos = legRegion.GetColumnXOffset(c);
                    float distance = Mathf.Abs(legPosRelToRegion.z - colZPos);
                    if (distance < minDistance)
                    {
                        minDistance = distance;
                        col = c;
                    }
                }
            }
            else
            {
                col = Mathf.RoundToInt(legPosRelToRegion.z / legRegion.columnSpacing);
                col = Mathf.Clamp(col, 0, legRegion.columns - 1);
            }

            return $"{legRegion.regionName}_col_{col}";
        }
        else
        {
            int col = Mathf.RoundToInt(legPosRelToRegion.z / legRegion.columnSpacing);
            col = Mathf.Clamp(col, 0, legRegion.columns - 1);

            int row = Mathf.RoundToInt(legPosRelToRegion.x / legRegion.rowSpacing);
            row = Mathf.Clamp(row, 0, legRegion.rows - 1);

            if (legRegion.isSegmentedCol)
            {
                int segmentIndex = col / legRegion.segmentedColSize;
                return $"{legRegion.regionName}_row{row}_seg_{segmentIndex}";
            }
            else
            {
                return $"{legRegion.regionName}_rail";
            }
        }
    }

    public void SolveNodalAnalysis(float deltaTime)
    {
        // Note: The special LED pre-step logic is now considered a 'companion model'
        // and should be moved to the LED component's Stamp() method in Phase 1.
        // For now, we keep the logic flow but use the Engine for the matrix solve.

        List<Node> unknownNodes = new List<Node>();
        foreach (var kvp in nodeMap)
        {
            if (kvp.Value.voltage == -1f)
            {
                unknownNodes.Add(kvp.Value);
            }
        }

        // Create a list of stampers based on current components
        List<IComponentStamp> stampers = new List<IComponentStamp>();
        foreach (var comp in components)
        {
            if (comp is IComponentStamp stamper)
            {
                stampers.Add(stamper);
            }
        }

        // Solve using the pure math engine
        var result = engine.Solve(nodeMap.Count, stampers, 0); // Assuming node 0 as ground for now

        if (result.Success)
        {
            int idx = 0;
            foreach (var node in nodeMap.Values)
            {
                node.voltage = (float)result.NodeVoltages[idx++];
            }
        }
    }

    public bool IsCircuitValid()
    {
        foreach (CircuitComponent comp in components)
        {
            if(comp is BatteryComponent b && b.isPowerOn)
            {
                if (HasCompletePath(b.legs[0].node, b.legs[1].node, out bool resistorInPath))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool HasCompletePath(Node startNode, Node endNode, out bool resistorInPath)
    {
        HashSet<Node> visited = new HashSet<Node>();
        Queue<Node> hasToCheck = new Queue<Node>();
        resistorInPath = false;

        hasToCheck.Enqueue(startNode);
        visited.Add(startNode);

        while(hasToCheck.Count > 0)
        {
            Node currentNode = hasToCheck.Dequeue();

            if (currentNode == endNode)
            {
                return true;
            }

            foreach(CircuitComponent comp in components)
            {
                if(comp is BatteryComponent) continue;
                if (comp is ResisterComponent) resistorInPath = true;

                for(int i = 0; i < comp.legs.Length; i++)
                {
                    for(int j = 0; j < comp.legs.Length; j++)
                    {
                        if (i == j) continue;
                        if (comp.legs[i].node == currentNode)
                        {
                            Node nextNode = comp.legs[j].node;
                            if (nextNode == null) continue;

                            if (!visited.Contains(nextNode))
                            {
                                hasToCheck.Enqueue(nextNode);
                                visited.Add(nextNode);
                            }
                        }
                    }
                }
            }
        }
        return false;
    }

    private void MergeWireNodes()
    {
        foreach (CircuitComponent comp in components)
        {
            if (comp is JumperWireComponent wireComponent)
            {
                if (wireComponent.legs[0].node == null) continue;
                if (wireComponent.legs[1].node == null) continue;

                Node nodeA = wireComponent.legs[0].node;
                Node nodeB = wireComponent.legs[1].node;

                if (nodeA == null || nodeB == null) continue;
                if (nodeA == nodeB) continue;

                MergeIntoOneNode(nodeA, nodeB);
            }
        }
    }

    private void MergeIntoOneNode(Node keepNode, Node removeNode)
    {
        if (keepNode == null || removeNode == null) return;

        foreach(CircuitComponent comp in components)
        {
            foreach(ComponentLeg leg in comp.legs)
            {
                if (leg.node == removeNode)
                {
                    leg.node = keepNode;
                }
            }
        }

        foreach(var key in new List<string>(nodeMap.Keys))
        {
            if (nodeMap[key] == removeNode)
            {
                nodeMap[key] = keepNode;
            }
        }
    }
}