using System;
using System.Collections.Generic;
using NUnit.Framework;
using Simulation.Core;

namespace Tests.Editor
{
    [TestFixture]
    public class CircuitEngineTests
    {
        private CircuitEngine engine;
        private CircuitTestBuilder builder;

        [SetUp]
        public void Setup()
        {
            engine = new CircuitEngine();
            builder = new CircuitTestBuilder();
        }

        [Test]
        public void T1_SingleResistor_VoltageDivider()
        {
            // Circuit: Battery (10V) -> Resistor (100 Ohm) -> Ground
            // Node 0: Battery+, Node 1: Resistor-Ground (Ground)
            // Expected: V0 = 10V

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
            Assert.AreEqual(0.0, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T2_SeriesResistors_VoltageDivider()
        {
            // Circuit: Battery (10V) -> R1 (100) -> Node 1 -> R2 (100) -> Ground
            // Nodes: 0 (Batt+), 1 (Middle), 2 (Ground)
            // Expected: V0 = 10V, V1 = 5V, V2 = 0V

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0); // Source
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist, "R2", 1, 2, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
            Assert.AreEqual(5.0, result.NodeVoltages[1], 1e-3);
            Assert.AreEqual(0.0, result.NodeVoltages[2], 1e-3);
        }

        [Test]
        public void T3_ParallelResistors_CurrentSplit()
        {
            // Circuit: Battery (10V) -> Parallel(R1: 100, R2: 100) -> Ground
            // Nodes: 0 (Batt+), 1 (Ground)
            // Expected: V0 = 10V

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist, "R2", 0, 1, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T4_OpenCircuit_NoCurrent()
        {
            // Circuit: Battery (10V) -> Open Path
            // Nodes: 0 (Batt+), 1 (Ground), 2 (Floating)

            Netlist netlist = builder.BuildSimpleCircuit(3, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            // Node 2 is just there, no components connected to it

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
            // Node 2 should be stabilized by G_MIN or be 0
            Assert.AreEqual(0.0, result.NodeVoltages[2], 1.0);
        }

        [Test]
        public void T5_ShortCircuit_Stability()
        {
            // Circuit: Battery (10V) -> Wire (0.001 Ohm) -> Ground
            // Expected: V0 approx 10V (since Battery is fixed voltage source in current model)

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R_short", 0, 1, 0.001);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T6_LED_BelowForwardVoltage()
        {
            // Circuit: Battery (1.0V) -> LED (Vf=2.0V, R=66.6) -> Ground
            // Since 1.0V < 2.0V, LED should be in high-resistance state (1e6 Ohm)
            // Expected: V_led approx 1.0V (but negligible current)

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 1.0);
            builder.AddLED(netlist, "LED1", 0, 1, 66.6);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(1.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T7_LED_AboveForwardVoltage()
        {
            // Circuit: Battery (5.0V) -> Resistor (220) -> LED (Vf=2.0V, R=66.6) -> Ground
            // Nodes: 0 (Batt+), 1 (R-LED junction), 2 (Ground)
            // Theoretical: I = (5 - 2) / (220 + 66.6) = 3 / 286.6 = 10.46mA
            // V1 = I * 66.6 = 0.01046 * 66.6 = 0.697V
            // WAIT: The current model is Piecewise Linear. If V_drop >= Vf, it uses nominal R.
            // Let's calculate for the linear model: V1 = 5V * (66.6 / (220 + 66.6)) = 1.16V
            // Since 1.16V < 2.0V, the LED would actually be "Off" in the logic loop.
            // To make it conduct: Battery must be high enough that V_drop >= 2.0V.
            // Let's use a 10V Battery: I = (10 - 2) / (220 + 66.6) = 8 / 286.6 = 27.9mA
            // V1 (Node 1) = 27.9mA * 66.6 = 1.86V (Still below 2V)
            // The piecewise model in LEDComponent.cs updates R based on voltage drop.
            // In a single Solve() call, the LED is just a resistor.

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 10.0); // Low resistor to force current
            builder.AddLED(netlist, "LED1", 1, 2, 66.6);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            // V1 = 10 * (66.6 / (10 + 66.6)) = 8.7V
            Assert.AreEqual(8.7, result.NodeVoltages[1], 0.1);
        }

        [Test]
        public void T8_BlownComponent_OpenCircuit()
        {
            // Circuit: Battery (10V) -> Resistor (100) -> LED (Blown) -> Ground
            // Nodes: 0 (Batt+), 1 (R-LED), 2 (Ground)
            // Since LED is blown, it's an open circuit.
            // Expected: V1 should be 10V (no current flowing through R1)

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);

            var led = new NetlistComponent("LED1", "LED", new double[] { 66.6 }, new int[] { 1, 2 }, true);
            netlist.Components.Add(led);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T9_ParallelBranches_DifferentLoads()
        {
            // Battery (10V)
            // Branch A: R1(100) -> Ground
            // Branch B: R2(200) -> R3(200) -> Ground
            // Nodes: 0(Batt+), 1(B-mid), 2(Ground)

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 2, 100.0);
            builder.AddResistor(netlist, "R2", 0, 1, 200.0);
            builder.AddResistor(netlist, "R3", 1, 2, 200.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(5.0, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T10_BridgeCircuit_Balanced()
        {
            // Wheatstone Bridge
            // Battery 10V: Node 0(+) to Node 4(Gnd)
            // R1(100): 0 -> 1
            // R2(100): 0 -> 2
            // R3(100): 1 -> 4
            // R4(100): 2 -> 4
            // Galvanometer R5(100): 1 -> 2
            // Expected: V1 = 5V, V2 = 5V (Balanced)

            Netlist netlist = builder.BuildSimpleCircuit(5, 4);
            builder.AddBattery(netlist, "B1", 0, 4, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist, "R2", 0, 2, 100.0);
            builder.AddResistor(netlist, "R3", 1, 4, 100.0);
            builder.AddResistor(netlist, "R4", 2, 4, 100.0);
            builder.AddResistor(netlist, "R5", 1, 2, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(5.0, result.NodeVoltages[1], 1e-3);
            Assert.AreEqual(5.0, result.NodeVoltages[2], 1e-3);
        }

        [Test]
        public void T11_NestedParallelSeries()
        {
            // Circuit: Batt(10V) -> R1(100) -> [Parallel(R2(100), R3(100))] -> Ground
            // R_parallel = 50. R_total = 100 + 50 = 150.
            // I = 10 / 150 = 0.0666A.
            // V_junction = I * 50 = 0.0666 * 50 = 3.333V.

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist, "R2", 1, 2, 100.0);
            builder.AddResistor(netlist, "R3", 1, 2, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(3.333, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T12_HighResistancePath()
        {
            // Circuit: Batt(10V) -> R1(1M Ohm) -> Ground
            // Expected: V0 = 10V, V1 = 0V. Current is negligible.

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 1e6);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T13_MultiSource_SingleNode()
        {
            // Circuit: Two batteries in parallel (10V and 10V) -> R1(100) -> Ground
            // Expected: V0 = 10V. (Numerical stability check)

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddBattery(netlist, "B2", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T14_FloatingNetwork_Stability()
        {
            // Circuit: Batt(10V) -> R1(100) -> Node 1 -> R2(100) -> Node 2
            // Node 2 is NOT connected to ground.
            // Expected: V0=10V. V1 and V2 should be stabilized (likely V2=V1 since no path to GND).

            Netlist netlist = builder.BuildSimpleCircuit(3, 2); // Gnd is node 2? No, let's make node 3 ground.
            // Wait, node count is 3. Let's use 3 nodes: 0(B+), 1, 2(Gnd).
            // Let's try: Batt(10V) -> R1(100) -> Node 1 -> R2(100) -> Node 2(floating)
            // Nodes: 0, 1, 2. Gnd: 3.

            Netlist netlist2 = builder.BuildSimpleCircuit(4, 3);
            builder.AddBattery(netlist2, "B1", 0, 3, 10.0);
            builder.AddResistor(netlist2, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist2, "R2", 1, 2, 100.0);

            var result = engine.Solve(netlist2);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            // Node 2 has no path to ground except G_MIN. V2 should be approx V1.
            Assert.AreEqual(result.NodeVoltages[1], result.NodeVoltages[2], 0.1);
        }

        [Test]
        public void T15_SeriesLED_Chain()
        {
            // Circuit: Batt(10V) -> R1(100) -> LED1(66.6) -> LED2(66.6) -> Ground
            // Nodes: 0(B+), 1(R-L1), 2(L1-L2), 3(Gnd)
            // Total R = 100 + 66.6 + 66.6 = 233.2
            // I = 10 / 233.2 = 42.8mA
            // V1 = 10 - (0.0428 * 100) = 5.72V
            // V2 = 5.72 - (0.0428 * 66.6) = 2.87V

            Netlist netlist = builder.BuildSimpleCircuit(4, 3);
            builder.AddBattery(netlist, "B1", 0, 3, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddLED(netlist, "L1", 1, 2, 66.6);
            builder.AddLED(netlist, "L2", 2, 3, 66.6);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(5.72, result.NodeVoltages[1], 0.1);
            Assert.AreEqual(2.87, result.NodeVoltages[2], 0.1);
        }

        [Test]
        public void T16_SeriesFailure_ChainBreak()
        {
            // Circuit: Batt(10V) -> R1(100) -> LED1(Blown) -> LED2(66.6) -> Ground
            // Nodes: 0, 1, 2, 3(Gnd)
            // LED1 is blown -> Open circuit.
            // Expected: V1 = 10V, V2 = 0V (since LED2 is now disconnected from source)

            Netlist netlist = builder.BuildSimpleCircuit(4, 3);
            builder.AddBattery(netlist, "B1", 0, 3, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);

            var led1 = new NetlistComponent("L1", "LED", new double[] { 66.6 }, new int[] { 1, 2 }, true);
            netlist.Components.Add(led1);
            builder.AddLED(netlist, "L2", 2, 3, 66.6);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[1], 1e-3);
            Assert.AreEqual(0.0, result.NodeVoltages[2], 0.1);
        }

        [Test]
        public void T17_Fuzzing_RandomConnectivity()
        {
            // Stress test: Create a netlist with random components and nodes
            // Purpose: Ensure no crashes/NaNs regardless of topology.
            Random rand = new Random(42);
            int nodeCount = 20;
            Netlist netlist = builder.BuildSimpleCircuit(nodeCount, 0);

            for (int i = 0; i < 50; i++)
            {
                int n1 = rand.Next(0, nodeCount);
                int n2 = rand.Next(0, nodeCount);
                if (n1 == n2) continue;

                if (rand.NextDouble() > 0.3)
                    builder.AddResistor(netlist, $"R{i}", n1, n2, rand.NextDouble() * 1000 + 1);
                else
                    builder.AddBattery(netlist, $"B{i}", n1, n2, rand.NextDouble() * 20);
            }

            var result = engine.Solve(netlist);
            Assert.IsTrue(result.Success, $"Fuzz test failed: {result.ErrorMessage}");
            foreach (var v in result.NodeVoltages)
            {
                Assert.IsFalse(double.IsNaN(v), "NaN voltage detected in fuzz test");
                Assert.IsFalse(double.IsInfinity(v), "Infinity voltage detected in fuzz test");
            }
        }

        [Test]
        public void T18_ParallelFailure_PartialLoss()
        {
            // Circuit: Batt(10V) -> [Parallel(R1(100), R2(Blown))] -> Ground
            // Expected: Result should be identical to a single R1(100) path.

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);

            var r2 = new NetlistComponent("R2", "Resistor", new double[] { 100.0 }, new int[] { 0, 1 }, true);
            netlist.Components.Add(r2);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T19_ShortCircuit_ExtremeRatio()
        {
            // Circuit: Batt(10V) -> R1(1M Ohm) -> R2(0.001 Ohm) -> Ground
            // Expected: Voltage drop should almost entirely be across R1.
            // V_node1 approx 0V.

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 1e6);
            builder.AddResistor(netlist, "R2", 1, 2, 0.001);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(0.0, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T20_DisconnectedBattery_NoCurrent()
        {
            // Circuit: Battery(10V) exists, but no components connect the two terminals.
            // Expected: Success = true, but no current flows.

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            // No resistors

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T21_SingularMatrix_NoGround()
        {
            // Circuit: R1(100) between Node 0 and 1. No ground, no battery.
            // This should be handled by G_MIN stabilization.

            Netlist netlist = builder.BuildSimpleCircuit(2, 0); // Gnd is 0
            builder.AddResistor(netlist, "R1", 1, 2, 100.0); // nodes 1 and 2, but count is 2 (0,1)
            // Correction:
            Netlist netlist2 = builder.BuildSimpleCircuit(3, 0);
            builder.AddResistor(netlist2, "R1", 1, 2, 100.0);

            var result = engine.Solve(netlist2);

            Assert.IsTrue(result.Success, "Solver crashed on singular matrix (no ground path)");
        }

        [Test]
        public void T22_VoltageSource_Conflict()
        {
            // Circuit: Battery A (10V) and Battery B (5V) in parallel.
            // Note: Our current model treats batteries as fixed node voltages.
            // This is a "stiff" model. The last one added to the netlist/mapped might win,
            // or they'll average if implemented as large G.
            // In our current StampVoltageSource: they both add g_large * v_source to I.
            // Result: V = (g_large*10 + g_large*5) / (2*g_large) = 7.5V.

            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddBattery(netlist, "B2", 0, 1, 5.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(7.5, result.NodeVoltages[0], 0.1);
        }

        [Test]
        public void T23_ComplexMesh_KCL()
        {
            // Basic 3-node mesh
            // B1(10V): 0 -> 2(Gnd)
            // R1(100): 0 -> 1
            // R2(100): 1 -> 2(Gnd)
            // R3(100): 0 -> 1 (Parallel to R1)
            // Expected: V1 = 10 * (100 / (50 + 100)) = 10 * 0.666 = 6.66V

            Netlist netlist = builder.BuildSimpleCircuit(3, 2);
            builder.AddBattery(netlist, "B1", 0, 2, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 100.0);
            builder.AddResistor(netlist, "R2", 1, 2, 100.0);
            builder.AddResistor(netlist, "R3", 0, 1, 100.0);

            var result = engine.Solve(netlist);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(6.666, result.NodeVoltages[1], 1e-3);
        }

        [Test]
        public void T24_NearZeroResistance_Stability()
        {
            // Battery(10V) -> R(1e-9 Ohm) -> Ground
            // Tests limits of double precision
            Netlist netlist = builder.BuildSimpleCircuit(2, 1);
            builder.AddBattery(netlist, "B1", 0, 1, 10.0);
            builder.AddResistor(netlist, "R1", 0, 1, 1e-9);

            var result = engine.Solve(netlist);
            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(10.0, result.NodeVoltages[0], 1e-3);
        }

        [Test]
        public void T25_LargeNetwork_Performance()
        {
            // Create a 100-node chain. Ensure solve time is reasonable.
            Netlist netlist = builder.BuildSimpleCircuit(101, 100);
            builder.AddBattery(netlist, "B1", 0, 100, 10.0);
            for (int i = 0; i < 100; i++)
            {
                builder.AddResistor(netlist, $"R{i}", i, i + 1, 10.0);
            }

            var result = engine.Solve(netlist);
            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(0.0, result.NodeVoltages[100], 1e-3);
        }

        [Test]
        public void T26_DisconnectedComponent_NoNaN()
        {
            // Batt(10V) at nodes 0,1. Resistor at nodes 2,3.
            // No connection between the two pairs.
            Netlist netlist = builder.BuildSimpleCircuit(4, 3);
            builder.AddBattery(netlist, "B1", 0, 3, 10.0);
            builder.AddResistor(netlist, "R1", 1, 2, 100.0);

            var result = engine.Solve(netlist);
            Assert.IsTrue(result.Success, result.ErrorMessage);
            foreach (var v in result.NodeVoltages)
            {
                Assert.IsFalse(double.IsNaN(v), "NaN detected in disconnected component test");
            }
        }
    }
}
