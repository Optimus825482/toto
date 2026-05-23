namespace Sportoto.Prediction.Models;

/// <summary>
/// Mathematical utilities for prediction models.
/// </summary>
public static class MathUtils
{
    /// <summary>Poisson probability mass function: P(X=k) = (λ^k * e^-λ) / k!</summary>
    public static double PoissonPmf(int k, double lambda)
    {
        if (lambda <= 0) return k == 0 ? 1.0 : 0.0;
        return Math.Exp(k * Math.Log(lambda) - lambda - LogFactorial(k));
    }

    /// <summary>Natural log of factorial using Stirling's approximation for large n.</summary>
    public static double LogFactorial(int n)
    {
        if (n <= 1) return 0;
        // Use precomputed table for small n
        if (n <= 15) return _logFactorials[n];
        // Stirling's approximation for larger n
        return n * Math.Log(n) - n + 0.5 * Math.Log(2 * Math.PI * n);
    }

    private static readonly double[] _logFactorials = new double[16];
    
    static MathUtils()
    {
        double accum = 0;
        _logFactorials[0] = 0;
        for (int i = 1; i <= 15; i++)
        {
            accum += Math.Log(i);
            _logFactorials[i] = accum;
        }
    }

    /// <summary>
    /// Build a score probability matrix for home/away expected goals.
    /// </summary>
    public static Dictionary<string, double> BuildScoreMatrix(double lambdaHome, double lambdaAway, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();
        for (int h = 0; h <= maxGoals; h++)
        {
            for (int a = 0; a <= maxGoals; a++)
            {
                var prob = PoissonPmf(h, lambdaHome) * PoissonPmf(a, lambdaAway);
                if (prob > 0.0001)
                    matrix[$"{h}-{a}"] = prob;
            }
        }
        return matrix;
    }

    /// <summary>Compute match outcome probabilities from a score matrix.</summary>
    public static (double pHome, double pDraw, double pAway) OutcomeProbsFromMatrix(
        IReadOnlyDictionary<string, double> matrix)
    {
        double pHome = 0, pDraw = 0, pAway = 0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var a))
            {
                if (h > a) pHome += prob;
                else if (h == a) pDraw += prob;
                else pAway += prob;
            }
        }
        return (pHome, pDraw, pAway);
    }

    /// <summary>Normalize probabilities to sum to 1.0.</summary>
    public static (double, double, double) NormalizeProbs(double p1, double p2, double p3)
    {
        var sum = p1 + p2 + p3;
        if (sum <= 0) return (1.0 / 3, 1.0 / 3, 1.0 / 3);
        return (p1 / sum, p2 / sum, p3 / sum);
    }

    /// <summary>Compute confidence based on probability spread.</summary>
    public static double ComputeConfidence(double probHome, double probDraw, double probAway)
    {
        var max = Math.Max(probHome, Math.Max(probDraw, probAway));
        // Confidence = how much the top pick exceeds uniform distribution (0.333)
        return Math.Max(0, Math.Min(1, (max - 1.0 / 3) / (1.0 - 1.0 / 3)));
    }

    /// <summary>Cumulative Poisson distribution.</summary>
    public static double PoissonCdf(int k, double lambda)
    {
        double sum = 0;
        for (int i = 0; i <= k; i++)
            sum += PoissonPmf(i, lambda);
        return Math.Min(1, sum);
    }
}
