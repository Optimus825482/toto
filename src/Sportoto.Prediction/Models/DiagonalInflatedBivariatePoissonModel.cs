using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Diagonal-Inflated Bivariate Poisson (DIBP) Model.
/// Extends Bivariate Poisson by adding extra probability mass on the diagonal
/// (draw scores: 0-0, 1-1, 2-2, ...) to improve draw prediction.
/// P_ij = (1 - ω)·BP_ij + ω·D_ij  where D_ij is the diagonal inflation.
/// </summary>
public class DiagonalInflatedBivariatePoissonModel : IPredictionModel
{
    public string ModelType => "DIBP";
    public string DisplayName => "Köşegen Şişirilmiş BP";

    private readonly Dictionary<int, TeamParams> _teamParams = new();
    private double _leagueAvgGoals = 2.5;
    private double _covariance = 0.15;
    private double _omega = 0.12; // diagonal inflation weight

    public record TeamParams(double Attack, double Defense, double RecentForm = 1.0);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count;

        // Covariance estimation
        var homeGoals = played.Select(m => (double)(m.HomeScore ?? 0)).ToList();
        var awayGoals = played.Select(m => (double)(m.AwayScore ?? 0)).ToList();
        var avgH = homeGoals.Average();
        var avgA = awayGoals.Average();
        double covSum = 0;
        for (int i = 0; i < played.Count; i++)
            covSum += (homeGoals[i] - avgH) * (awayGoals[i] - avgA);
        _covariance = Math.Max(0.01, covSum / played.Count);

        // Omega: observed draw proportion - expected draw proportion from independent Poisson
        var drawCount = played.Count(m => (m.HomeScore ?? 0) == (m.AwayScore ?? 0));
        var drawRatio = (double)drawCount / played.Count;
        _omega = Math.Clamp(drawRatio - 0.2, 0.02, 0.30);

        // Team parameters (same as Bivariate)
        var teamStats = new Dictionary<int, (int Count, int HomeGf, int HomeGa, int AwayGf, int AwayGa)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId))
                teamStats[m.HomeTeamId] = (0, 0, 0, 0, 0);
            var h = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (h.Count + 1, h.HomeGf + (m.HomeScore ?? 0), h.HomeGa + (m.AwayScore ?? 0), h.AwayGf, h.AwayGa);

            if (!teamStats.ContainsKey(m.AwayTeamId))
                teamStats[m.AwayTeamId] = (0, 0, 0, 0, 0);
            var a = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (a.Count + 1, a.HomeGf, a.HomeGa, a.AwayGf + (m.AwayScore ?? 0), a.AwayGa + (m.HomeScore ?? 0));
        }

        foreach (var (id, stats) in teamStats)
        {
            var attack = stats.Count > 0
                ? ((double)stats.HomeGf + stats.AwayGf) / (2 * stats.Count)
                : _leagueAvgGoals;
            var defense = stats.Count > 0
                ? ((double)stats.HomeGa + stats.AwayGa) / (2 * stats.Count)
                : _leagueAvgGoals;

            _teamParams[id] = new TeamParams(
                Attack: _leagueAvgGoals > 0 ? attack / _leagueAvgGoals : 1.0,
                Defense: _leagueAvgGoals > 0 ? defense / _leagueAvgGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _teamParams.GetValueOrDefault(input.Match.HomeTeamId, new TeamParams(1, 1));
        var away = _teamParams.GetValueOrDefault(input.Match.AwayTeamId, new TeamParams(1, 1));

        var lambdaHome = _leagueAvgGoals * home.Attack * away.Defense * 1.1 + _covariance;
        var lambdaAway = _leagueAvgGoals * away.Attack * home.Defense + _covariance;

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Build Bivariate Poisson matrix first, then apply diagonal inflation
        var bpMatrix = BivariatePoissonModel_Matrix(lambdaHome, lambdaAway, _covariance);
        var matrix = ApplyDiagonalInflation(bpMatrix, _omega);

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
                ["omega"] = Math.Round(_omega, 4),
                ["covariance"] = Math.Round(_covariance, 4),
                ["diagonal_boost"] = Math.Round(_omega * 100, 1),
            }
        });
    }

    /// <summary>Build Bivariate Poisson matrix (same logic as BivariatePoissonModel).</summary>
    private static Dictionary<string, double> BivariatePoissonModel_Matrix(
        double lambda1, double lambda2, double lambda3, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();
        var l1 = lambda1 - lambda3;
        var l2 = lambda2 - lambda3;

        for (int x = 0; x <= maxGoals; x++)
        {
            for (int y = 0; y <= maxGoals; y++)
            {
                var prob = BivariatePmf_Simple(x, y, l1, l2, lambda3);
                if (prob > 0.0001)
                    matrix[$"{x}-{y}"] = prob;
            }
        }

        var total = matrix.Values.Sum();
        if (total > 0)
        {
            var keys = matrix.Keys.ToList();
            foreach (var k in keys) matrix[k] /= total;
        }
        return matrix;
    }

    private static double BivariatePmf_Simple(int x, int y, double l1, double l2, double l3)
    {
        if (l1 <= 0 || l2 <= 0)
            return MathUtils.PoissonPmf(x, l1 + l3) * MathUtils.PoissonPmf(y, l2 + l3);

        double sum = 0;
        int minXy = Math.Min(x, y);
        var poissonPart = MathUtils.PoissonPmf(x, l1) * MathUtils.PoissonPmf(y, l2);

        for (int k = 0; k <= minXy; k++)
        {
            var term = Binom(x, k) * Binom(y, k) * Fact(k)
                       * Math.Pow(l3 / (l1 * l2), k);
            sum += term;
        }

        return poissonPart * sum * Math.Exp(-l3);
    }

    /// <summary>Apply diagonal inflation: increase draw probabilities.</summary>
    private static Dictionary<string, double> ApplyDiagonalInflation(
        Dictionary<string, double> matrix, double omega)
    {
        // Weighted average: (1-ω)·original + ω·diagonal_boost
        var result = new Dictionary<string, double>();

        // Compute total diagonal mass to redistribute
        double diagTotal = 0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length == 2 && parts[0] == parts[1])
                diagTotal += prob;
        }

        // Inflate diagonal, deflate off-diagonal
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length == 2 && parts[0] == parts[1])
            {
                // Diagonal: boost proportional to omega
                result[key] = prob * (1 - omega) + omega * prob / Math.Max(0.01, diagTotal) * diagTotal * 2;
            }
            else
            {
                // Off-diagonal: slight reduction
                result[key] = prob * (1 - omega * 0.3);
            }
        }

        // Renormalize
        var total = result.Values.Sum();
        if (total > 0)
        {
            var keys = result.Keys.ToList();
            foreach (var k in keys) result[k] /= total;
        }

        return result;
    }

    private static double Binom(int n, int k)
    {
        if (k < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        if (k > n - k) k = n - k;
        double r = 1;
        for (int i = 1; i <= k; i++) r = r * (n - k + i) / i;
        return r;
    }

    private static double Fact(int n)
    {
        if (n <= 1) return 1;
        double r = 1;
        for (int i = 2; i <= n; i++) r *= i;
        return r;
    }
}
