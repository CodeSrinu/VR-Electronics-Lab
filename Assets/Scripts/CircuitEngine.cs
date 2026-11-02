using System;
using System.Collections.Generic;
using System.Linq;

namespace Simulation.Core
{
    /// <summary>
    /// Pure data representation of a circuit. No Unity dependencies.
    /// </summary>
    public class Netlist
    {
        public List<NetlistComponent> Components = new List<NetlistComponent>();
        public int NodeCount;
        public int GroundNodeIndex;
    }

    public class NetlistComponent
    {
        public string Id;
        public string Type;
        public double[] Parameters;
        public int[] TerminalNodes;
        public bool IsBlown;

        public NetlistComponent(string id, string type, double[] parameters, int[] terminals, bool isBlown = false)
        {
            Id = id;
            Type = type;
            Parameters = parameters;
            TerminalNodes = terminals;
            IsBlown = isBlown;
        }
    }

    public class CircuitEngine
    {
        public const double G_OPEN = 1e-12;
        public const double R_WIRE = 1e-3;
        public const double G_MIN = 1e-12;

        public struct SolveResult
        {
            public double[] NodeVoltages;
            public bool Success;
            public string ErrorMessage;
        }

        public SolveResult Solve(Netlist netlist)
        {
            if (netlist == null || netlist.NodeCount <= 0)
                return new SolveResult { Success = false, ErrorMessage = "Invalid netlist." };

            int groundIdx = netlist.GroundNodeIndex;
            int matrixSize = netlist.NodeCount - 1;
            double[,] G = new double[matrixSize, matrixSize];
            double[] I = new double[matrixSize];

            // GMIN stabilization (R5)
            for (int i = 0; i < matrixSize; i++) G[i, i] += G_MIN;

            // Component Stamping
            foreach (var comp in netlist.Components)
            {
                if (comp.IsBlown) continue;

                if (comp.Type == "Resistor")
                {
                    StampResistor(G, I, comp, groundIdx);
                }
                else if (comp.Type == "Battery")
                {
                    StampVoltageSource(G, I, comp, groundIdx);
                }
                else if (comp.Type == "LED")
                {
                    StampLED(G, I, comp, groundIdx);
                }
            }

            double[] voltages = SolveGaussian(G, I);

            if (voltages == null)
                return new SolveResult { Success = false, ErrorMessage = "Singular matrix." };

            double[] fullVoltages = new double[netlist.NodeCount];
            int currentIdx = 0;
            for (int i = 0; i < netlist.NodeCount; i++)
            {
                if (i == groundIdx) fullVoltages[i] = 0.0;
                else fullVoltages[i] = voltages[currentIdx++];
            }

            return new SolveResult { NodeVoltages = fullVoltages, Success = true };
        }

        private void StampResistor(double[,] G, double[] I, NetlistComponent comp, int groundIdx)
        {
            double g = 1.0 / comp.Parameters[0];
            int n1 = comp.TerminalNodes[0];
            int n2 = comp.TerminalNodes[1];

            int m1 = MapToMatrix(n1, groundIdx);
            int m2 = MapToMatrix(n2, groundIdx);

            if (m1 != -1 && m2 != -1)
            {
                G[m1, m1] += g; G[m2, m2] += g;
                G[m1, m2] -= g; G[m2, m1] -= g;
            }
            else if (m1 == -1 && m2 != -1) G[m2, m2] += g;
            else if (m1 != -1 && m2 == -1) G[m1, m1] += g;
        }

        private void StampVoltageSource(double[,] G, double[] I, NetlistComponent comp, int groundIdx)
        {
            double g_large = 1e6;
            double v_source = comp.Parameters[0];
            int n1 = comp.TerminalNodes[0];
            int n2 = comp.TerminalNodes[1];

            int m1 = MapToMatrix(n1, groundIdx);
            int m2 = MapToMatrix(n2, groundIdx);

            if (m1 != -1) { G[m1, m1] += g_large; I[m1] += g_large * v_source; }
            if (m2 != -1) { G[m2, m2] += g_large; I[m2] -= g_large * v_source; }
        }

        private void StampLED(double[,] G, double[] I, NetlistComponent comp, int groundIdx)
        {
            double g = 1.0 / comp.Parameters[0];
            int n1 = comp.TerminalNodes[0];
            int n2 = comp.TerminalNodes[1];

            int m1 = MapToMatrix(n1, groundIdx);
            int m2 = MapToMatrix(n2, groundIdx);

            if (m1 != -1 && m2 != -1)
            {
                G[m1, m1] += g; G[m2, m2] += g;
                G[m1, m2] -= g; G[m2, m1] -= g;
            }
            else if (m1 == -1 && m2 != -1) G[m2, m2] += g;
            else if (m1 != -1 && m2 == -1) G[m1, m1] += g;
        }

        private int MapToMatrix(int nodeIdx, int groundIdx)
        {
            if (nodeIdx == groundIdx) return -1;
            return nodeIdx < groundIdx ? nodeIdx : nodeIdx - 1;
        }

        private double[] SolveGaussian(double[,] G, double[] I)
        {
            int n = I.Length;
            double[,] a = (double[,])G.Clone();
            double[] b = (double[])I.Clone();

            for (int i = 0; i < n; i++)
            {
                int pivot = i;
                for (int j = i + 1; j < n; j++)
                    if (Math.Abs(a[j, i]) > Math.Abs(a[pivot, i])) pivot = j;

                for (int k = i; k < n; k++)
                {
                    double temp = a[i, k]; a[i, k] = a[pivot, k]; a[pivot, k] = temp;
                }
                double tempB = b[i]; b[i] = b[pivot]; b[pivot] = tempB;

                if (Math.Abs(a[i, i]) < 1e-18) continue;

                for (int j = i + 1; j < n; j++)
                {
                    double factor = a[j, i] / a[i, i];
                    b[j] -= factor * b[i];
                    for (int k = i; k < n; k++) a[j, k] -= factor * a[i, k];
                }
            }

            double[] x = new double[n];
            for (int i = n - 1; i >= 0; i--)
            {
                double sum = 0;
                for (int j = i + 1; j < n; j++) sum += a[i, j] * x[j];
                if (Math.Abs(a[i, i]) < 1e-18) x[i] = 0;
                else x[i] = (b[i] - sum) / a[i, i];
            }
            return x;
        }
    }
}