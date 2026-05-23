using Sportoto.Core.Interfaces;

namespace Sportoto.Prediction.Validation;

/// <summary>
/// Validation metrics for prediction model evaluation.
/// Supports RPS, Brier, LogLoss, and Calibration.
/// </summary>
public static class ValidationMetrics
{
    #region RPS — Ranked Probability Score

    /// <summary>
    /// Compute RPS for a single match prediction.
    /// RPS = (1/4) × Σ(P_cumulative - O_cumulative)²
    /// Range: 0 (perfect) to 1 (worst)
    /// </summary>
    public static double RpsScore(double pHome, double pDraw, double pAway, string actualResult)
    {
        // Cumulative probabilities
        double[] predCumulative;
        double[] obsCumulative;

        // Order: Home, Draw, Away (1, 0, 2)
        var orderedProbs = actualResult switch
        {
            "1" => new[] { 1.0, 0.0, 0.0 },
            "0" => new[] { 0.0, 1.0, 0.0 },
            "2" => new[] { 0.0, 0.0, 1.0 },
            _ => new[] { 1.0 / 3, 1.0 / 3, 1.0 / 3 }
        };

        // RPS uses ordered categories: sort by the natural order (Home < Draw < Away)
        predCumulative = new[] { pHome, pHome + pDraw, 1.0 };
        obsCumulative = new[] { orderedProbs[0], orderedProbs[0] + orderedProbs[1], 1.0 };

        double sumSquared = 0;
        for (int i = 0; i < 3; i++)
        {
            var diff = predCumulative[i] - obsCumulative[i];
            sumSquared += diff * diff;
        }

        // RPS = sum of squared cumulative differences / (K - 1), where K = 3
        return sumSquared / 2.0;
    }

    /// <summary>Average RPS over multiple predictions.</summary>
    public static double AverageRps(IReadOnlyList<(double pHome, double pDraw, double pAway, string actual)> predictions)
    {
        if (predictions.Count == 0) return 1.0;
        return predictions.Average(p => RpsScore(p.pHome, p.pDraw, p.pAway, p.actual));
    }

    #endregion

    #region Brier Score

    /// <summary>
    /// Brier Score = (1/N) × Σ(p_i - o_i)²
    /// Lower is better. Perfect = 0, Worst = 2.
    /// </summary>
    public static double BrierScore(double pHome, double pDraw, double pAway, string actualResult)
    {
        var obs = actualResult switch
        {
            "1" => new[] { 1.0, 0.0, 0.0 },
            "0" => new[] { 0.0, 1.0, 0.0 },
            "2" => new[] { 0.0, 0.0, 1.0 },
            _ => new[] { 1.0 / 3, 1.0 / 3, 1.0 / 3 }
        };

        var pred = new[] { pHome, pDraw, pAway };
        double sum = 0;
        for (int i = 0; i < 3; i++)
            sum += (pred[i] - obs[i]) * (pred[i] - obs[i]);

        return sum / 3.0;
    }

    public static double AverageBrier(IReadOnlyList<(double pHome, double pDraw, double pAway, string actual)> predictions)
    {
        if (predictions.Count == 0) return 1.0;
        return predictions.Average(p => BrierScore(p.pHome, p.pDraw, p.pAway, p.actual));
    }

    #endregion

    #region Log Loss (Cross-Entropy)

    /// <summary>
    /// Log Loss = -Σ o_i × log(p_i)
    /// Penalizes confident wrong predictions heavily.
    /// </summary>
    public static double LogLoss(double pHome, double pDraw, double pAway, string actualResult)
    {
        var predictedProb = actualResult switch
        {
            "1" => Math.Clamp(pHome, 0.001, 0.999),
            "0" => Math.Clamp(pDraw, 0.001, 0.999),
            "2" => Math.Clamp(pAway, 0.001, 0.999),
            _ => 1.0 / 3
        };

        return -Math.Log(predictedProb);
    }

    public static double AverageLogLoss(IReadOnlyList<(double pHome, double pDraw, double pAway, string actual)> predictions)
    {
        if (predictions.Count == 0) return 10.0;
        return predictions.Average(p => LogLoss(p.pHome, p.pDraw, p.pAway, p.actual));
    }

    #endregion

    #region Calibration

    /// <summary>
    /// Expected Calibration Error (ECE).
    /// Groups predictions by confidence bins and measures accuracy vs confidence.
    /// </summary>
    public static double CalibrationError(
        IReadOnlyList<(double confidence, bool correct)> predictions, int bins = 10)
    {
        if (predictions.Count == 0) return 1.0;

        var binSize = 1.0 / bins;
        double totalError = 0;
        int totalCount = 0;

        for (int b = 0; b < bins; b++)
        {
            var lower = b * binSize;
            var upper = (b + 1) * binSize;

            var inBin = predictions.Where(p => p.confidence >= lower && p.confidence < upper).ToList();
            if (inBin.Count == 0) continue;

            var avgConfidence = inBin.Average(p => p.confidence);
            var accuracy = (double)inBin.Count(p => p.correct) / inBin.Count;

            totalError += inBin.Count * Math.Abs(avgConfidence - accuracy);
            totalCount += inBin.Count;
        }

        return totalCount > 0 ? totalError / totalCount : 0;
    }

    #endregion

    #region Accuracy

    /// <summary>Simple accuracy: correct predictions / total.</summary>
    public static double Accuracy(int correct, int total)
    {
        return total > 0 ? (double)correct / total : 0;
    }

    #endregion
}
