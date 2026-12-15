namespace Pricing.Entities;

public static class NelderMead
{
    public static double[] Minimise(double[] start, Func<double[], double> objective, int maximumIterations = 600, double step = 0.5)
    {
        var dimension = start.Length;
        var simplex = InitialSimplex(start, step);
        var values = new double[dimension + 1];
        for (var vertex = 0; vertex <= dimension; vertex++)
        {
            values[vertex] = objective(simplex[vertex]);
        }

        for (var iteration = 0; iteration < maximumIterations; iteration++)
        {
            Array.Sort(values, simplex);
            if (Math.Abs(values[dimension] - values[0]) < 1e-12)
            {
                break;
            }

            var centroid = CentroidOfAllButTheWorst(simplex, dimension);

            var reflected = Towards(centroid, simplex[dimension], -1.0);
            var reflectedValue = objective(reflected);
            if (reflectedValue < values[0])
            {
                var expanded = Towards(centroid, simplex[dimension], -2.0);
                var expandedValue = objective(expanded);
                (simplex[dimension], values[dimension]) = expandedValue < reflectedValue ? (expanded, expandedValue) : (reflected, reflectedValue);
                continue;
            }

            if (reflectedValue < values[dimension - 1])
            {
                (simplex[dimension], values[dimension]) = (reflected, reflectedValue);
                continue;
            }

            var contracted = Towards(centroid, simplex[dimension], 0.5);
            var contractedValue = objective(contracted);
            if (contractedValue < values[dimension])
            {
                (simplex[dimension], values[dimension]) = (contracted, contractedValue);
                continue;
            }

            ShrinkTowardsTheBest(simplex, values, objective);
        }

        Array.Sort(values, simplex);
        return simplex[0];
    }

    private static double[][] InitialSimplex(double[] start, double step)
    {
        var simplex = new double[start.Length + 1][];
        simplex[0] = start;
        for (var vertex = 1; vertex <= start.Length; vertex++)
        {
            simplex[vertex] = (double[])start.Clone();
            simplex[vertex][vertex - 1] += step;
        }

        return simplex;
    }

    private static double[] CentroidOfAllButTheWorst(double[][] simplex, int dimension)
    {
        var centroid = new double[dimension];
        for (var vertex = 0; vertex < dimension; vertex++)
        {
            for (var axis = 0; axis < dimension; axis++)
            {
                centroid[axis] += simplex[vertex][axis] / dimension;
            }
        }

        return centroid;
    }

    private static void ShrinkTowardsTheBest(double[][] simplex, double[] values, Func<double[], double> objective)
    {
        for (var vertex = 1; vertex < simplex.Length; vertex++)
        {
            simplex[vertex] = Towards(simplex[0], simplex[vertex], 0.5);
            values[vertex] = objective(simplex[vertex]);
        }
    }

    private static double[] Towards(double[] from, double[] to, double share)
    {
        var point = new double[from.Length];
        for (var axis = 0; axis < from.Length; axis++)
        {
            point[axis] = from[axis] + (share * (to[axis] - from[axis]));
        }

        return point;
    }
}
