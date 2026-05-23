using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Skellam Distribution Model — directly models the goal DIFFERENCE.
/// P(Z=k) = e^{-(λ₁+λ₂)} · (λ₁/λ₂)^{k/2} · I_{|k|}(2√(λ₁λ₂))
/// where I_k is the modified Bessel function of the first kind.
/// Advantage: directly predicts win/draw/loss without score matrix.
/// </summary>
public class SkellamModel : IPredictionModel
{
    public string ModelType => "Skellam";
    public string DisplayName => "Skellam Dağılımı";

    private readonly Dictionary<int, double> _ratings = new();
    private double _homeAdvantage = 0.25;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Simple rating: average goal difference per match
        var teamDiffs = new Dictionary<int, (double Sum, int Count)>();
        foreach (var m in played)
        {
            if (!teamDiffs.ContainsKey(m.HomeTeamId))
                teamDiffs[m.HomeTeamId] = (0, 0);
            if (!teamDiffs.ContainsKey(m.AwayTeamId))
                teamDiffs[m.AwayTeamId] = (0, 0);

            var diff = (m.HomeScore ?? 0) - (m.AwayScore ?? 0);
            var ht = teamDiffs[m.HomeTeamId];
            teamDiffs[m.HomeTeamId] = (ht.Sum + diff, ht.Count + 1);
            var at = teamDiffs[m.AwayTeamId];
            teamDiffs[m.AwayTeamId] = (at.Sum - diff, at.Count + 1);
        }

        var allDiffs = new List<double>();
        foreach (var (_, (sum, count)) in teamDiffs)
        {
            if (count > 0)
            {
                _ratings[teamDiffs.First(x => x.Value == (sum, count)).Key] = sum / count;
                allDiffs.Add(sum / count);
            }
        }

        // Home advantage from data
        if (played.Count > 0)
        {
            var homeAvgDiff = played.Average(m => (double)((m.HomeScore ?? 0) - (m.AwayScore ?? 0)));
            _homeAdvantage = Math.Clamp(homeAvgDiff / 2.0, 0.1, 0.6);
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeRating = _ratings.GetValueOrDefault(input.Match.HomeTeamId, 0.0);
        var awayRating = _ratings.GetValueOrDefault(input.Match.AwayTeamId, 0.0);

        // Expected goal difference: home_adv + rating_diff
        var expectedDiff = _homeAdvantage + homeRating - awayRating;

        // Map to λ values: λ₁ + λ₂ = league avg goals, λ₁ - λ₂ = expectedDiff
        var leagueAvg = 2.5;
        var lambdaSum = leagueAvg;
        var lambdaDiff = Math.Clamp(expectedDiff, -3.0, 3.0);

        var lambda1 = (lambdaSum + lambdaDiff) / 2.0;
        var lambda2 = (lambdaSum - lambdaDiff) / 2.0;

        lambda1 = Math.Clamp(lambda1, 0.1, 5.0);
        lambda2 = Math.Clamp(lambda2, 0.1, 5.0);

        // Compute outcome probabilities via Skellam
        var (pHome, pDraw, pAway) = SkellamOutcomes(lambda1, lambda2);
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Score matrix for compatibility (via Poisson with these lambdas)
        var matrix = MathUtils.BuildScoreMatrix(lambda1, lambda2);

        double probUnder25 = 0, probOver25 = 0, probBtts = 0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var a))
                continue;
            if (h + a <= 2) probUnder25 += prob;
            else probOver25 += prob;
            if (h > 0 && a > 0) probBtts += prob;
        }

        var predictedResult = pHome >= pDraw && pHome >= pAway ? "1"
                            : pAway >= pDraw && pAway >= pHome ? "2" : "0";

        // Skellam-specific: probability of each exact goal difference
        var diffProbs = new Dictionary<string, double>();
        for (int d = -4; d <= 4; d++)
        {
            var p = SkellamPmf(d, lambda1, lambda2);
            if (p > 0.001)
                diffProbs[$"diff_{d:+0;-#}"] = Math.Round(p, 4);
        }

        return Task.FromResult(new PredictionResult
        {
            ProbHome = Math.Round(pHome, 4),
            ProbDraw = Math.Round(pDraw, 4),
            ProbAway = Math.Round(pAway, 4),
            HomeExpectedGoals = Math.Round(lambda1, 3),
            AwayExpectedGoals = Math.Round(lambda2, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["expected_diff"] = Math.Round(expectedDiff, 3),
                ["lambda1"] = Math.Round(lambda1, 3),
                ["lambda2"] = Math.Round(lambda2, 3),
                ["home_advantage"] = Math.Round(_homeAdvantage, 3),
                ["skellam_pdraw"] = Math.Round(SkellamPmf(0, lambda1, lambda2), 4),
            }
        });
    }

    /// <summary>Skellam PMF: P(Z=k) = e^{-(λ₁+λ₂)} · (λ₁/λ₂)^{k/2} · I_{|k|}(2√(λ₁λ₂))</summary>
    public static double SkellamPmf(int k, double lambda1, double lambda2)
    {
        if (lambda1 <= 0 || lambda2 <= 0) return 0;
        var t = 2.0 * Math.Sqrt(lambda1 * lambda2);
        var bessel = ModifiedBesselI(Math.Abs(k), t);
        var result = Math.Exp(-(lambda1 + lambda2))
                     * Math.Pow(lambda1 / lambda2, k / 2.0)
                     * bessel;
        return Math.Max(0, result);
    }

    /// <summary>Compute P(home win), P(draw), P(away win) from Skellam.</summary>
    public static (double home, double draw, double away) SkellamOutcomes(double lambda1, double lambda2)
    {
        double pHome = 0, pDraw = 0, pAway = 0;
        // Sum over reasonable difference range
        for (int diff = -10; diff <= 10; diff++)
        {
            var prob = SkellamPmf(diff, lambda1, lambda2);
            if (diff > 0) pHome += prob;
            else if (diff == 0) pDraw += prob;
            else pAway += prob;
        }
        return (pHome, pDraw, pAway);
    }

    /// <summary>
    /// Modified Bessel function of the first kind I_n(x).
    /// Uses series expansion: I_n(x) = Σ_{m=0}^∞ (x/2)^(2m+n) / (m! · Γ(m+n+1))
    /// </summary>
    public static double ModifiedBesselI(int n, double x)
    {
        if (x < 0) x = -x;
        if (x == 0) return n == 0 ? 1.0 : 0.0;

        double sum = 0;
        double term = 1.0; // m=0 term
        var xHalf = x / 2.0;

        // Precompute factorial of n
        double nFact = 1;
        for (int i = 2; i <= n; i++) nFact *= i;

        for (int m = 0; m < 100; m++)
        {
            if (m > 0)
            {
                term *= xHalf * xHalf / (m * (m + n));
            }
            else
            {
                term = Math.Pow(xHalf, n) / nFact;
            }

            sum += term;
            if (term < 1e-15 * sum) break;
        }

        return sum;
    }
}
