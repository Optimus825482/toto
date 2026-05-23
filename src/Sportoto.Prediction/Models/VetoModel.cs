using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Veto Model — asymmetric heuristic where the stronger team's win probability
/// can be "vetoed" (suppressed) by the weaker opponent.
/// P(home) = s_h / (s_h + s_a · veto_factor)
/// When teams are mismatched, veto_factor amplifies the underdog's chance of a surprise.
/// </summary>
public class VetoModel : IPredictionModel
{
    public string ModelType => "Veto";
    public string DisplayName => "Veto Modeli";

    private readonly Dictionary<int, double> _ratings = new();
    private double _optimalVeto = 1.15;    // optimized veto factor
    private double _homeBonus = 0.15;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Simple Elo-like ratings from goal difference
        var teamRatings = new Dictionary<int, (double Sum, int Count)>();
        foreach (var m in played)
        {
            if (!teamRatings.ContainsKey(m.HomeTeamId))
                teamRatings[m.HomeTeamId] = (0, 0);
            if (!teamRatings.ContainsKey(m.AwayTeamId))
                teamRatings[m.AwayTeamId] = (0, 0);

            var diff = (m.HomeScore ?? 0) - (m.AwayScore ?? 0);
            var ht = teamRatings[m.HomeTeamId];
            teamRatings[m.HomeTeamId] = (ht.Sum + diff, ht.Count + 1);
            var at = teamRatings[m.AwayTeamId];
            teamRatings[m.AwayTeamId] = (at.Sum - diff, at.Count + 1);
        }

        foreach (var (tid, (sum, count)) in teamRatings)
        {
            _ratings[tid] = count > 0 ? sum / count + 1.5 : 1.5;
        }

        // Grid search for optimal veto factor
        double bestRps = double.MaxValue;
        double bestVeto = 1.15;
        for (double v = 0.5; v <= 2.0; v += 0.05)
        {
            double rpsSum = 0;
            int count = 0;
            foreach (var m in played.Take(100))
            {
                var sHome = _ratings.GetValueOrDefault(m.HomeTeamId, 1.5) + _homeBonus;
                var sAway = Math.Max(0.1, _ratings.GetValueOrDefault(m.AwayTeamId, 1.5));

                // Veto factor: stronger team gets "vetoed" proportional to difference
                var ratio = Math.Max(sHome, sAway) / Math.Max(0.01, Math.Min(sHome, sAway));
                var vetoFactor = 1.0 + (v - 1.0) * Math.Log(ratio + 1) / Math.Log(3);

                var pHome = sHome / (sHome + sAway * vetoFactor);
                var pAway = sAway / (sAway + (sHome + _homeBonus) * vetoFactor);
                var pDraw = 1.0 - pHome - pAway;

                if (pDraw < 0) { var total = pHome + pAway; pHome /= total; pAway /= total; pDraw = 0; }
                (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

                rpsSum += Sportoto.Prediction.Validation.ValidationMetrics.RpsScore(
                    pHome, pDraw, pAway, m.Result ?? "0");
                count++;
            }
            var avgRps = count > 0 ? rpsSum / count : 1.0;
            if (avgRps < bestRps) { bestRps = avgRps; bestVeto = v; }
        }
        _optimalVeto = bestVeto;

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var sHome = _ratings.GetValueOrDefault(input.Match.HomeTeamId, 1.5) + _homeBonus;
        var sAway = Math.Max(0.1, _ratings.GetValueOrDefault(input.Match.AwayTeamId, 1.5));

        // Veto factor scales with rating ratio
        var ratio = Math.Max(sHome, sAway) / Math.Max(0.01, Math.Min(sHome, sAway));
        var vetoFactor = 1.0 + (_optimalVeto - 1.0) * Math.Log(ratio + 1) / Math.Log(3);

        var pHome = sHome / (sHome + sAway * vetoFactor);
        var pAway = sAway / (sAway + sHome * vetoFactor);
        var pDraw = 1.0 - pHome - pAway;
        if (pDraw < 0) { var t = pHome + pAway; pHome /= t; pAway /= t; pDraw = 0; }

        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        var homeXg = Math.Clamp(sHome * 0.8, 0.2, 4.0);
        var awayXg = Math.Clamp(sAway * 0.7, 0.2, 3.5);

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
                ["veto_factor"] = Math.Round(vetoFactor, 3),
                ["optimal_veto"] = Math.Round(_optimalVeto, 3),
                ["strength_ratio"] = Math.Round(ratio, 2),
                ["home_rating"] = Math.Round(sHome, 3),
                ["away_rating"] = Math.Round(sAway, 3),
            }
        });
    }
}
