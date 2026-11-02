using System.Collections.Generic;
using UnityEngine;
using Simulation;

public class JumperWireComponent : CircuitComponent
{
    public PlugSnappable plugA;
    public PlugSnappable plugB;
    public float wireResistance = 0.0001f;
    private CircuitSolver solver;

    private void Awake()
    {
        solver = FindAnyObjectByType<CircuitSolver>();

        legs = new ComponentLeg[2];
        if(plugA != null) legs[0] = plugA.leg;
        if(plugB != null) legs[1] = plugB.leg;
    }

    public override void Simulate(CircuitSolver solver)
    {
        if (!IsFullyConnected()) return;

        float current = GetVoltageDrop(0, 1) / wireResistance;
    }

    public override void Stamp(double[,] G, double[] I, int groundNodeIndex)
    {
        if (legs.Length < 2) return;
        Node nodeA = legs[0].node;
        Node nodeB = legs[1].node;
        if (nodeA == null || nodeB == null) return;

        double g = 1.0 / wireResistance;
        int matrixA = (nodeA.nodeId == groundNodeIndex) ? -1 : (nodeA.nodeId < groundNodeIndex ? nodeA.nodeId : nodeA.nodeId - 1);
        int matrixB = (nodeB.nodeId == groundNodeIndex) ? -1 : (nodeB.nodeId < groundNodeIndex ? nodeB.nodeId : nodeB.nodeId - 1);

        if (matrixA != -1 && matrixB != -1)
        {
            G[matrixA, matrixA] += g;
            G[matrixB, matrixB] += g;
            G[matrixA, matrixB] -= g;
            G[matrixB, matrixA] -= g;
        }
        else if (matrixA == -1 && matrixB != -1) G[matrixB, matrixB] += g;
        else if (matrixA != -1 && matrixB == -1) G[matrixA, matrixA] += g;
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        // Legacy stamp - no longer used by CircuitEngine
    }

    public override void ResetState()
    {
        //no reset needed
    }
    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        //no need to update
    }

    public override void SetValue(float value)
    {

    }

    public void OnPlugSnapped()
    {
        if(plugA.isSnapped && plugB.isSnapped)
        {
            if (solver != null) solver.RegisterComponent(this);
        }
        AudioManager.instance?.PlayAttachSound();
    }

    public void OnPlugUnsnapped()
    {
        if (solver != null) solver.UnRegisterComponent(this);
        AudioManager.instance?.PlayDetachSound();
    }

}
