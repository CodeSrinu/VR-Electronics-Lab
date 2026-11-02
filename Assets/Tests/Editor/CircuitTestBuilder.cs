using System;
using System.Collections.Generic;
using NUnit.Framework;
using Simulation.Core;

namespace Tests.Editor
{
    public class CircuitTestBuilder
    {
        public Netlist BuildSimpleCircuit(int nodes, int groundIdx)
        {
            return new Netlist
            {
                NodeCount = nodes,
                GroundNodeIndex = groundIdx,
                Components = new List<NetlistComponent>()
            };
        }

        public void AddResistor(Netlist netlist, string id, int n1, int n2, double resistance)
        {
            netlist.Components.Add(new NetlistComponent(id, "Resistor", new double[] { resistance }, new int[] { n1, n2 }));
        }

        public void AddBattery(Netlist netlist, string id, int n1, int n2, double voltage)
        {
            netlist.Components.Add(new NetlistComponent(id, "Battery", new double[] { voltage }, new int[] { n1, n2 }));
        }

        public void AddLED(Netlist netlist, string id, int n1, int n2, double resistance)
        {
            netlist.Components.Add(new NetlistComponent(id, "LED", new double[] { resistance }, new int[] { n1, n2 }));
        }
    }
}
