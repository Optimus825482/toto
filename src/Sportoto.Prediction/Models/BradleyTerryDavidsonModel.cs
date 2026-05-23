using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Bradley-Terry-Davidson Model — paired comparison with draw parameter.
/// P(i beats j) = s_i / (s_i + s_j + θ·√(s_i·s_j))
/// P(draw)     = θ·√(s_i·s_j) / (s_i + s_j + θ·√(s_i·s_j))
/// Where s_i = team strength, θ = draw propensity.
/// </summary>
public class BradleyTerryDavidsonModel : IPredictionModel
{
    public string ModelType => "BradleyTerry";
    public string DisplayName => "Bradley-Terry-Davidson";

    private readonly Dictionary<int, double> _strengths = new();
    private double _theta = 0.8;    // draw propensity (higher = more draws)
    private double _homeAdv = 0.3;   // multiplicative home advantage on strength

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Initialize strengths from goal difference
        var teamDiffs = new Dictionary<int, (double Diff, int Count)>();
        foreach (var m in played)
        {
            if (!teamDiffs.ContainsKey(m.HomeTeamId))
                teamDiffs[m.HomeTeamId] = (0, 0);
            if (!teamDiffs.ContainsKey(m.AwayTeamId))
                teamDiffs[m.AwayTeamId] = (0, 0);

            var diff = (m.HomeScore ?? 0) - (m.AwayScore ?? 0);
            var ht = teamDiffs[m.HomeTeamId];
            teamDiffs[m.HomeTeamId] = (ht.Diff + diff, ht.Count + 1);
            var at = teamDiffs[m.AwayTeamId];
            teamDiffs[m.AwayTeamId] = (at.Diff - diff, at.Count + 1);
        }

        foreach (var (tid, (diff, count)) in teamDiffs)
        {
            _strengths[tid] = count > 0
                ? Math.Clamp(Math.Exp(diff / count / 2.0), 0.1, 5.0)
                : 1.0;
        }

        // Estimate theta from observed draw frequency vs expected
        var drawCount = played.Count(m => m.Result == "0");
        var drawRatio = (double)drawCount / played.Count;
        _theta = Math.Clamp(drawRatio * 3.0, 0.3, 2.0);

        // Estimate home advantage
        var homeWins = played.Count(m => m.Result == "1");
        var awayWins = played.Count(m => m.Result == "2");
        if (awayWins > 0)
            _homeAdv = Math.Clamp((double)homeWins / awayWins - 0.8, 0.1, 0.6);

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var sHome = _strengths.GetValueOrDefault(input.Match.HomeTeamId, 1.0) * (1.0 + _homeAdv);
        var sAway = _strengths.GetValueOrDefault(input.Match.AwayTeamId, 1.0);

        var sqrtProduct = Math.Sqrt(sHome * sAway);
        var denominator = sHome + sAway + _theta * sqrtProduct;

        var pHome = sHome / denominator;
        var pDraw = _theta * sqrtProduct / denominator;
        var pAway = sAway / denominator;

        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Expected goals from strengths
        var homeXg = Math.Clamp(sHome / (sHome + sAway) * 2.5, 0.2, 4.0);
        var awayXg = Math.Clamp(sAway / (sHome + sAway) * 2.5, 0.2, 4.0);

        var matrix = MathUtils.BuildScoreMatrix(homeXg, awayXg);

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

        return Task.FromResult(new PredictionResult
        {
            ProbHome = Math.Round(pHome, 4),
            ProbDraw = Math.Round(pDraw, 4),
            ProbAway = Math.Round(pAway, 4),
            HomeExpectedGoals = Math.Round(homeXg, 3),
            AwayExpectedGoals = Math.Round(awayXg, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["theta"] = Math.Round(_theta, 3),
                ["home_strength"] = Math.Round(sHome, 3),
                ["away_strength"] = Math.Round(sAway, 3),
                ["strength_ratio"] = Math.Round(sHome / Math.Max(0.01, sAway), 2),
                ["home_advantage"] = Math.Round(_homeAdv, 3),
            }
        });
    }
}
