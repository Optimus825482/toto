using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Zero-Inflated Poisson (ZIP) Model.
/// P(X=0) = π + (1-π)·Poisson(0|λ)
/// P(X=k) = (1-π)·Poisson(k|λ)  for k > 0
/// Handles defensive/low-scoring matches better than standard Poisson.
/// </summary>
public class ZeroInflatedPoissonModel : IPredictionModel
{
    public string ModelType => "ZIP";
    public string DisplayName => "Sıfır Şişirilmiş Poisson";

    private readonly Dictionary<int, TeamStrength> _strengths = new();
    private double _leagueAvgGoals = 2.5;
    private double _pi = 0.08; // zero-inflation parameter

    public record TeamStrength(double Attack, double Defense, double HomeAdvantage = 1.1);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // League average
        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        // Zero-inflation: proportion of 0-score halves
        var zeroHalves = 0;
        var totalHalves = played.Count * 2;
        foreach (var m in played)
        {
            if ((m.HomeScore ?? 0) == 0) zeroHalves++;
            if ((m.AwayScore ?? 0) == 0) zeroHalves++;
        }
        _pi = Math.Clamp((double)zeroHalves / totalHalves - Math.Exp(-_leagueAvgGoals), 0.01, 0.25);

        // Team strengths (same as Poisson)
        var teamStats = new Dictionary<int, (int Matches, int GoalsFor, int GoalsAgainst)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId))
                teamStats[m.HomeTeamId] = (0, 0, 0);
            var ht = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (ht.Matches + 1, ht.GoalsFor + (m.HomeScore ?? 0), ht.GoalsAgainst + (m.AwayScore ?? 0));

            if (!teamStats.ContainsKey(m.AwayTeamId))
                teamStats[m.AwayTeamId] = (0, 0, 0);
            var at = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (at.Matches + 1, at.GoalsFor + (m.AwayScore ?? 0), at.GoalsAgainst + (m.HomeScore ?? 0));
        }

        foreach (var (tid, stats) in teamStats)
        {
            if (stats.Matches == 0) continue;
            _strengths[tid] = new TeamStrength(
                Attack: _leagueAvgGoals > 0 ? (double)stats.GoalsFor / stats.Matches / _leagueAvgGoals : 1.0,
                Defense: _leagueAvgGoals > 0 ? (double)stats.GoalsAgainst / stats.Matches / _leagueAvgGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = GetStrength(input.Match.HomeTeamId);
        var away = GetStrength(input.Match.AwayTeamId);

        var lambdaHome = _leagueAvgGoals * home.Attack * away.Defense * home.HomeAdvantage;
        var lambdaAway = _leagueAvgGoals * away.Attack * home.Defense;

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        var matrix = BuildZipMatrix(lambdaHome, lambdaAway, _pi);
        var (pHome, pDraw, pAway) = MathUtils.OutcomeProbsFromMatrix(matrix);
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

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
            HomeExpectedGoals = Math.Round(lambdaHome, 3),
            AwayExpectedGoals = Math.Round(lambdaAway, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["pi"] = Math.Round(_pi, 4),
                ["lambda_home"] = Math.Round(lambdaHome, 3),
                ["lambda_away"] = Math.Round(lambdaAway, 3),
                ["home_attack"] = Math.Round(home.Attack, 3),
                ["away_defense"] = Math.Round(away.Defense, 3),
            }
        });
    }

    /// <summary>Build score matrix using ZIP for each team independently.</summary>
    private static Dictionary<string, double> BuildZipMatrix(double lambdaHome, double lambdaAway, double pi, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();
        for (int h = 0; h <= maxGoals; h++)
        {
            for (int a = 0; a <= maxGoals; a++)
            {
                var prob = ZipPmf(h, lambdaHome, pi) * ZipPmf(a, lambdaAway, pi);
                if (prob > 0.0001)
                    matrix[$"{h}-{a}"] = prob;
            }
        }
        // Renormalize
        var total = matrix.Values.Sum();
        if (total > 0)
        {
            var keys = matrix.Keys.ToList();
            foreach (var k in keys) matrix[k] /= total;
        }
        return matrix;
    }

    /// <summary>ZIP probability mass function.</summary>
    private static double ZipPmf(int k, double lambda, double pi)
    {
        if (k == 0)
            return pi + (1 - pi) * MathUtils.PoissonPmf(0, lambda);
        return (1 - pi) * MathUtils.PoissonPmf(k, lambda);
    }

    private TeamStrength GetStrength(int teamId) =>
        _strengths.TryGetValue(teamId, out var s) ? s : new TeamStrength(1.0, 1.0);
}
