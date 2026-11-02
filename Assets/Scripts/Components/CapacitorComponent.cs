using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Simulation;

public class CapacitorComponent : CircuitComponent
{


    [Header("Capacitor Properties")]
    public float capacitance = 0.001f;
    private float V_prev = 0f;

    private CircuitSolver solver;

    private void Start()
    {
        solver = FindAnyObjectByType<CircuitSolver>();
    }


    public override void Simulate(CircuitSolver solver)
    {
        //nothing to visualize
    }
    public override void Stamp(double[,] G, double[] I, int groundNodeIndex)
    {
        // Capacitors are dynamic. In a steady-state DC solve, they are open circuits.
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        // Legacy stamp - no longer used by CircuitEngine
    }

    public override void SetValue(float value)
    {
        capacitance = value;
    }

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        if (legs[0].node == null || legs[1].node == null) return;

        V_prev = legs[0].node.voltage - legs[1].node.voltage;

    }

    public override void ResetState()
    {
        V_prev = 0f;
    }
}
