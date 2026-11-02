namespace Simulation
{
    public interface IComponentStamp
    {
        void Stamp(double[,] G, double[] I, int groundNodeIndex);
    }
}
