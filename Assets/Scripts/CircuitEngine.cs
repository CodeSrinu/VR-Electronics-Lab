using System;
using System.Collections.Generic;

namespace Simulation.Core
{
    /// <summary>
    /// The pure math engine for the circuit simulation.
    /// Operates on a data-driven netlist, independent of Unity GameObjects/Transforms.
    /// </summary>
    public class CircuitEngine
    {
        // constants as per R5
        public const double G_OPEN = 1e-12; // S (Siemens)
        public const double R_WIRE = 1e-3;   // Ohms
        public const double G_MIN = 1e-12;   // S (to ground for numerical stability)

        public struct SolveResult
        {
            public double[] NodeVoltages;
            public bool Success;
            public string ErrorMessage;
        }

        /// <summary>
        /// Solves the circuit using Nodal Analysis.
        /// </summary>
        /// <param name="nodesCount">Total number of nodes in the circuit.</param>
        /// <param name="components">List of components to stamp into the matrix.</param>
        /// <param name="groundNodeIndex">The index of the node tied to 0V.</param>
        public SolveResult Solve(int nodesCount, List<IComponentStamp> components, int groundNodeIndex)
        {
            if (nodesCount <= 0) return new SolveResult { Success = false, ErrorMessage = "No nodes to solve." };

            // MNA Matrix: (nodesCount-1) x (nodesCount-1) because ground is removed
            int matrixSize = nodesCount - 1;
            double[,] G = new double[matrixSize, matrixSize];
            double[] I = new double[matrixSize];

            // 1. Apply GMIN to all nodes for stability (R5)
            for (int i = 0; i < matrixSize; i++)
            {
                G[i, i] += G_MIN;
            }

            // 2. Stamp components
            foreach (var comp in components)
            {
                comp.Stamp(G, I, groundNodeIndex);
            }

            // 3. Solve using Gaussian Elimination with Partial Pivoting (R6)
            double[] voltages = SolveGaussian(G, I);

            if (voltages == null)
            {
                return new SolveResult { Success = false, ErrorMessage = "Matrix solver failed (singular matrix)." };
            }

            // 4. Expand results back to include ground node (0V)
            double[] fullVoltages = new double[nodesCount];
            int currentIdx = 0;
            for (int i = 0; i < nodesCount; i++)
            {
                if (i == groundNodeIndex)
                {
                    fullVoltages[i] = 0.0;
                }
                else
                {
                    fullVoltages[i] = voltages[currentIdx++];
                }
            }

            return new SolveResult { NodeVoltages = fullVoltages, Success = true };
        }

        private double[] SolveGaussian(double[,] G, double[] I)
        {
            int n = I.Length;
            double[,] a = (double[,])G.Clone();
            double[] b = (double[])I.Clone();

            // Forward Elimination with Partial Pivoting
            for (int i = 0; i < n; i++)
            {
                // Pivoting
                int pivot = i;
                for (int j = i + 1; j < n; j++)
                {
                    if (Math.Abs(a[j, i]) > Math.Abs(a[pivot, i])) pivot = j;
                }

                // Swap rows in G and I
                for (int k = i; k < n; k++)
                {
                    double temp = a[i, k];
                    a[i, k] = a[pivot, k];
                    a[pivot, k] = temp;
                }
                double tempB = b[i];
                b[i] = b[pivot];
                b[pivot] = tempB;

                // Singular matrix check (R6)
                if (Math.Abs(a[i, i]) < 1e-18) continue;

                for (int j = i + 1; j < n; j++)
                {
                    double factor = a[j, i] / a[i, i];
                    b[j] -= factor * b[i];
                    for (int k = i; k < n; k++)
                    {
                        a[j, k] -= factor * a[i, k];
                    }
                }
            }

            // Back Substitution
            double[] x = new double[n];
            for (int i = n - 1; i >= 0; i--)
            {
                double sum = 0;
                for (int j = i + 1; j < n; j++)
                {
                    sum += a[i, j] * x[j];
                }

                if (Math.Abs(a[i, i]) < 1e-18)
                {
                    x[i] = 0; // Handle near-singular nodes
                }
                else
                {
                    x[i] = (b[i] - sum) / a[i, i];
                }
            }

            return x;
        }
    }

    public interface IComponentStamp
    {
        void Stamp(double[,] G, double[] I, int groundNodeIndex);
    }
}
