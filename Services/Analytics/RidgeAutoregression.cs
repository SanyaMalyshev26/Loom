namespace Loom.Services.Analytics;

/// <summary>One-step ridge regression with recursive multi-day inference.</summary>
internal sealed class RidgeAutoregression
{
    public const int Window = 14;
    private const int FeatureCount = 11;
    private const double Penalty = 5;
    private readonly double[] means = new double[FeatureCount];
    private readonly double[] scales = new double[FeatureCount];
    private readonly double[] weights;
    private readonly double intercept;

    private static double[] Features(DateOnly date, IReadOnlyList<double> series, int t)
    {
        var row = new double[FeatureCount];
        row[0] = series[t - 1];
        row[1] = series[t - 7];
        for (int i = 1; i <= Window; i++)
        {
            if (i <= 7) row[2] += series[t - i] / 7;
            row[3] += series[t - i] / Window;
        }
        row[4 + (int)date.DayOfWeek] = 1;
        return row;
    }

    public RidgeAutoregression(DateOnly start, double[] history)
    {
        int n = history.Length - Window;
        if (n <= 0) throw new ArgumentException("Insufficient history.", nameof(history));
        var rows = Enumerable.Range(Window, n)
            .Select(t => Features(start.AddDays(t), history, t)).ToArray();
        intercept = history.Skip(Window).Average();

        // Fit scaling on training rows only. A constant column becomes zero.
        for (int j = 0; j < FeatureCount; j++)
        {
            means[j] = rows.Average(x => x[j]);
            double sigma = Math.Sqrt(rows.Average(x => Math.Pow(x[j] - means[j], 2)));
            scales[j] = sigma < 1e-8 ? 1 : sigma;
            foreach (var x in rows) x[j] = (x[j] - means[j]) / scales[j];
        }

        // Centering y leaves the intercept unpenalized.
        var gram = new double[FeatureCount, FeatureCount];
        var rhs = new double[FeatureCount];
        for (int j = 0; j < FeatureCount; j++)
        {
            gram[j, j] = Penalty;
            for (int r = 0; r < n; r++)
            {
                rhs[j] += rows[r][j] * (history[r + Window] - intercept);
                for (int k = 0; k < FeatureCount; k++)
                    gram[j, k] += rows[r][j] * rows[r][k];
            }
        }
        weights = SolveCholesky(gram, rhs);
    }

    // X'X + lambda I is positive definite even with correlated weekly features.
    private static double[] SolveCholesky(double[,] matrix, double[] rhs)
    {
        int n = rhs.Length;
        var lower = new double[n, n];
        for (int i = 0; i < n; i++)
        for (int j = 0; j <= i; j++)
        {
            double value = matrix[i, j];
            for (int k = 0; k < j; k++) value -= lower[i, k] * lower[j, k];
            lower[i, j] = i == j ? Math.Sqrt(value) : value / lower[j, j];
        }
        var result = new double[n];
        for (int i = 0; i < n; i++)
        {
            double value = rhs[i];
            for (int j = 0; j < i; j++) value -= lower[i, j] * result[j];
            result[i] = value / lower[i, i];
        }
        for (int i = n - 1; i >= 0; i--)
        {
            double value = result[i];
            for (int j = i + 1; j < n; j++) value -= lower[j, i] * result[j];
            result[i] = value / lower[i, i];
        }
        return result;
    }

    public double[] Predict(DateOnly start, double[] history, int days)
    {
        var series = new List<double>(history);
        double ceiling = 2 * history.Max();
        for (int i = 0; i < days; i++)
        {
            var row = Features(start.AddDays(series.Count), series, series.Count);
            double prediction = intercept;
            for (int j = 0; j < FeatureCount; j++)
                prediction += weights[j] * (row[j] - means[j]) / scales[j];
            // Bound recursive extrapolation in the presence of outliers.
            series.Add(Math.Clamp(prediction, 0, ceiling));
        }
        return series.Skip(history.Length).ToArray();
    }
}
