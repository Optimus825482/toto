using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Bivariate Poisson Model (Karlis & Ntzoufras, 2003).
/// Extends independent Poisson by modeling the covariance between
/// home and away goals through a shared latent component.
/// Better captures the interaction between two teams' performances.
/// </summary>
public class BivariatePoissonModel : IPredictionModel
{
    public string ModelType => "Bivariate";
    public string DisplayName => "Çift Değişkenli Poisson";

    private double _leagueAvgGoals = 2.5;
    private double _covariance = 0.15;          // λ₃ — shared covariance parameter
    private readonly Dictionary<int, TeamParams> _teamParams = new();

    public record TeamParams(double Attack, double Defense, double RecentForm = 1.0);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // League average
        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count;

        // Estimate covariance from data
        var homeGoals = played.Select(m => (double)(m.HomeScore ?? 0)).ToList();
        var awayGoals = played.Select(m => (double)(m.AwayScore ?? 0)).ToList();
        var avgHome = homeGoals.Average();
        var avgAway = awayGoals.Average();

        double covSum = 0;
        for (int i = 0; i < played.Count; i++)
            covSum += (homeGoals[i] - avgHome) * (awayGoals[i] - avgAway);
        _covariance = Math.Max(0.01, covSum / played.Count);

        // Estimate team parameters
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
            var attacked = stats.Count > 0
                ? ((double)stats.HomeGf + stats.AwayGf) / (2 * stats.Count)
                : _leagueAvgGoals;
            var def = stats.Count > 0
                ? ((double)stats.HomeGa + stats.AwayGa) / (2 * stats.Count)
                : _leagueAvgGoals;

            _teamParams[id] = new TeamParams(
                Attack: _leagueAvgGoals > 0 ? attacked / _leagueAvgGoals : 1.0,
                Defense: _leagueAvgGoals > 0 ? def / _leagueAvgGoals : 1.0,
                RecentForm: 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _teamParams.GetValueOrDefault(input.Match.HomeTeamId, new TeamParams(1, 1));
        var away = _teamParams.GetValueOrDefault(input.Match.AwayTeamId, new TeamParams(1, 1));

        // Bivariate Poisson marginal rates:
        // λ₁ = expected home goals (includes covariance)
        // λ₂ = expected away goals (includes covariance)
        // λ₃ = covariance between them
        var lambdaHome = _leagueAvgGoals * home.Attack * away.Defense * 1.1 + _covariance;
        var lambdaAway = _leagueAvgGoals * away.Attack * home.Defense + _covariance;

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Bivariate Poisson probability:
        // P(X=x, Y=y) = Poisson(x; λ₁-λ₃) × Poisson(y; λ₂-λ₃) × Σ min(x,y) ...
        // Simplified: P = e^-(λ₁+λ₂+λ₃) × (λ₁-λ₃)^x/x! × (λ₂-λ₃)^y/y! × Σ ...
        var matrix = BuildBivariateMatrix(lambdaHome, lambdaAway, _covariance);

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
                ["covariance"] = Math.Round(_covariance, 4),
                ["home_attack"] = Math.Round(home.Attack, 3),
                ["home_defense"] = Math.Round(home.Defense, 3),
                ["away_attack"] = Math.Round(away.Attack, 3),
                ["away_defense"] = Math.Round(away.Defense, 3),
            }
        });
    }

    private static Dictionary<string, double> BuildBivariateMatrix(
        double lambda1, double lambda2, double lambda3, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();

        // Bivariate Poisson formula:
        // P(X₁=x, X₂=y) = e^-(λ₁+λ₂) × (λ₁-λ₃)^x/x! × (λ₂-λ₃)^y/y! × Σₖ₌₀^min(x,y) C(x,k)C(y,k)k!(λ₃/((λ₁-λ₃)(λ₂-λ₃)))ᵏ
        var l1 = lambda1 - lambda3;
        var l2 = lambda2 - lambda3;

        for (int x = 0; x <= maxGoals; x++)
        {
            for (int y = 0; y <= maxGoals; y++)
            {
                var prob = BivariatePmf(x, y, l1, l2, lambda3);
                if (prob > 0.0001)
                    matrix[$"{x}-{y}"] = prob;
            }
        }

        // Normalize
        var total = matrix.Values.Sum();
        if (total > 0)
        {
            var keys = matrix.Keys.ToList();
            foreach (var key in keys)
                matrix[key] /= total;
        }

        return matrix;
    }

    private static double BivariatePmf(int x, int y, double l1, double l2, double l3)
    {
        if (l1 <= 0 || l2 <= 0) return MathUtils.PoissonPmf(x, l1 + l3) * MathUtils.PoissonPmf(y, l2 + l3);

        double sum = 0;
        int minXy = Math.Min(x, y);

        var poissonPart = MathUtils.PoissonPmf(x, l1) * MathUtils.PoissonPmf(y, l2);

        for (int k = 0; k <= minXy; k++)
        {
            var term = BinomialCoefficient(x, k) * BinomialCoefficient(y, k) * Factorial(k)
                       * Math.Pow(l3 / (l1 * l2), k);
            sum += term;
        }

        return poissonPart * sum * Math.Exp(-l3);
    }

    private static double BinomialCoefficient(int n, int k)
    {
        if (k < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        if (k > n - k) k = n - k;

        double result = 1;
        for (int i = 1; i <= k; i++)
            result = result * (n - k + i) / i;
        return result;
    }

    private static double Factorial(int n)
    {
        if (n <= 1) return 1;
        double result = 1;
        for (int i = 2; i <= n; i++)
            result *= i;
        return result;
    }
}
