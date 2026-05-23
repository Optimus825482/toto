using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Zero-Inflated Skellam Model (ZISM).
/// P(Z=k) = π·I(k=0) + (1-π)·Skellam(k; λ₁, λ₂)
/// Where π inflates the draw (difference=0) probability.
/// Combines Skellam's goal difference focus with draw boosting.
/// </summary>
public class ZeroInflatedSkellamModel : IPredictionModel
{
    public string ModelType => "ZISM";
    public string DisplayName => "Sıfır Şişirilmiş Skellam";

    private readonly Dictionary<int, double> _ratings = new();
    private double _homeAdvantage = 0.25;
    private double _pi = 0.10; // draw inflation

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Team ratings from average goal difference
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

        foreach (var kvp in teamDiffs)
        {
            if (kvp.Value.Count > 0)
                _ratings[kvp.Key] = kvp.Value.Sum / kvp.Value.Count;
        }

        // Home advantage
        if (played.Count > 0)
        {
            var homeAvgDiff = played.Average(m => (double)((m.HomeScore ?? 0) - (m.AwayScore ?? 0)));
            _homeAdvantage = Math.Clamp(homeAvgDiff / 2.0, 0.1, 0.6);
        }

        // Zero-inflation: excess draws beyond what Skellam would predict
        var drawCount = played.Count(m => m.Result == "0");
        var drawRatio = (double)drawCount / played.Count;
        // Expected draws from simple model: ~25-30%
        _pi = Math.Clamp(drawRatio - 0.22, 0.02, 0.25);

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeRating = _ratings.GetValueOrDefault(input.Match.HomeTeamId, 0.0);
        var awayRating = _ratings.GetValueOrDefault(input.Match.AwayTeamId, 0.0);

        var expectedDiff = _homeAdvantage + homeRating - awayRating;

        var leagueAvg = 2.5;
        var lambda1 = Math.Clamp((leagueAvg + expectedDiff) / 2.0, 0.1, 5.0);
        var lambda2 = Math.Clamp((leagueAvg - expectedDiff) / 2.0, 0.1, 5.0);

        // ZISM outcomes: combine zero-inflated part with Skellam
        var sHome = 0.0; var sDraw = 0.0; var sAway = 0.0;

        for (int diff = -10; diff <= 10; diff++)
        {
            var prob = ZismPmf(diff, lambda1, lambda2, _pi);
            if (diff > 0) sHome += prob;
            else if (diff == 0) sDraw += prob;
            else sAway += prob;
        }

        var (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(sHome, sDraw, sAway);

        // Score matrix for compatibility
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

        // Draw probability specifically from ZISM
        var zismDrawProb = ZismPmf(0, lambda1, lambda2, _pi);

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
                ["pi_draw"] = Math.Round(_pi, 4),
                ["zism_draw_prob"] = Math.Round(zismDrawProb, 4),
                ["expected_diff"] = Math.Round(expectedDiff, 3),
                ["lambda_home"] = Math.Round(lambda1, 3),
                ["lambda_away"] = Math.Round(lambda2, 3),
            }
        });
    }

    /// <summary>ZISM probability mass function for goal difference k.</summary>
    private static double ZismPmf(int k, double lambda1, double lambda2, double pi)
    {
        if (k == 0)
            return pi + (1 - pi) * SkellamModel.SkellamPmf(0, lambda1, lambda2);
        return (1 - pi) * SkellamModel.SkellamPmf(k, lambda1, lambda2);
    }
}
