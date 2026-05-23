using MathNet.Numerics.Distributions;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Weibull + Frank's Copula Model — advanced goal process model.
/// 
/// Weibull: models inter-goal times (replaces Poisson assumption)
/// Frank's Copula: couples home and away goal processes via κ (kappa) parameter.
/// C(u,v) = -1/κ · ln(1 + (e^(-κu)-1)(e^(-κv)-1)/(e^(-κ)-1))
/// 
/// Excellent for leagues with high variance / overdispersion.
/// </summary>
public class WeibullCopulaModel : IPredictionModel
{
    public string ModelType => "WeibullCopula";
    public string DisplayName => "Weibull + Copula";

    private readonly Dictionary<int, TeamStrength> _strengths = new();
    private double _leagueAvgGoals = 2.5;
    private double _kappa = 1.5;        // Frank's Copula dependence parameter
    private double _weibullShape = 1.5; // Weibull shape (β)

    public record TeamStrength(double Attack, double Defense);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        // Estimate Weibull shape from goal distribution
        var allGoals = played.SelectMany(m => new[] {
            (double)(m.HomeScore ?? 0), (double)(m.AwayScore ?? 0)
        }).ToList();
        var mean = allGoals.Average();
        var variance = allGoals.Sum(x => (x - mean) * (x - mean)) / (allGoals.Count - 1);

        // Weibull shape: if shape < 1 → decreasing hazard (goals cluster)
        // if shape > 1 → increasing hazard (goals spread out)
        var cv = Math.Sqrt(variance) / mean; // coefficient of variation
        _weibullShape = Math.Clamp(1.0 / (cv + 0.5), 0.5, 3.0);

        // Estimate Frank's Copula κ from home-away correlation
        var homeGoals = played.Select(m => (double)(m.HomeScore ?? 0)).ToList();
        var awayGoals = played.Select(m => (double)(m.AwayScore ?? 0)).ToList();
        var avgH = homeGoals.Average();
        var avgA = awayGoals.Average();

        // Kendall's tau → κ mapping
        var tau = KendallTau(homeGoals, awayGoals);
        _kappa = KendallToKappa(tau);
        _kappa = Math.Clamp(_kappa, -5, 10);

        // Team strengths
        var teamStats = new Dictionary<int, (int C, int Gf, int Ga)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId)) teamStats[m.HomeTeamId] = (0, 0, 0);
            if (!teamStats.ContainsKey(m.AwayTeamId)) teamStats[m.AwayTeamId] = (0, 0, 0);
            var ht = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (ht.C + 1, ht.Gf + (m.HomeScore ?? 0), ht.Ga + (m.AwayScore ?? 0));
            var at = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (at.C + 1, at.Gf + (m.AwayScore ?? 0), at.Ga + (m.HomeScore ?? 0));
        }

        foreach (var (tid, (c, gf, ga)) in teamStats)
        {
            if (c == 0) continue;
            _strengths[tid] = new TeamStrength(
                _leagueAvgGoals > 0 ? (double)gf / c / _leagueAvgGoals : 1.0,
                _leagueAvgGoals > 0 ? (double)ga / c / _leagueAvgGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _strengths.GetValueOrDefault(input.Match.HomeTeamId, new TeamStrength(1, 1));
        var away = _strengths.GetValueOrDefault(input.Match.AwayTeamId, new TeamStrength(1, 1));

        var lambdaHome = _leagueAvgGoals * home.Attack * away.Defense * 1.1;
        var lambdaAway = _leagueAvgGoals * away.Attack * home.Defense;

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Build score matrix using Weibull + Copula
        var matrix = BuildWeibullCopulaMatrix(lambdaHome, lambdaAway, _kappa, _weibullShape);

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
                ["kappa"] = Math.Round(_kappa, 4),
                ["weibull_shape"] = Math.Round(_weibullShape, 3),
                ["weibull_scale_home"] = Math.Round(lambdaHome / Math.Exp(LogGamma(1 + 1 / _weibullShape)), 3),
                ["copula_type"] = 1, // Frank
            }
        });
    }

    /// <summary>
    /// Build score matrix using Weibull marginals + Frank's Copula coupling.
    /// P(X=x, Y=y) = c(u,v) · P(X=x) · P(Y=y)  where c is copula density.
    /// </summary>
    private static Dictionary<string, double> BuildWeibullCopulaMatrix(
        double lambdaH, double lambdaA, double kappa, double shape, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();

        // Convert lambda to Weibull scale: E[Poisson] = λ, E[Weibull] = scale · Γ(1+1/shape)
        var scaleH = lambdaH / Math.Exp(LogGamma(1.0 + 1.0 / shape));
        var scaleA = lambdaA / Math.Exp(LogGamma(1.0 + 1.0 / shape));

        var weibullH = new Weibull(shape, scaleH);
        var weibullA = new Weibull(shape, scaleA);

        // For each score combination, compute copula-adjusted probability
        for (int h = 0; h <= maxGoals; h++)
        {
            for (int a = 0; a <= maxGoals; a++)
            {
                // Weibull marginal probabilities (via CDF differencing)
                var pH = WeibullPmfApprox(h, weibullH, maxGoals);
                var pA = WeibullPmfApprox(a, weibullA, maxGoals);

                if (pH < 0.0001 || pA < 0.0001) continue;

                // Copula coupling factor
                var uH = WeibullCdf(h, weibullH);
                var uA = WeibullCdf(a, weibullA);

                var copulaDensity = FrankCopulaDensity(uH, uA, kappa);

                var prob = pH * pA * copulaDensity;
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

    /// <summary>Approximate Weibull PMF using CDF differencing.</summary>
    private static double WeibullPmfApprox(int k, Weibull weibull, int maxGoals)
    {
        if (k < 0) return 0;
        var cdfK = weibull.CumulativeDistribution(k + 0.5);
        var cdfKm1 = k > 0 ? weibull.CumulativeDistribution(k - 0.5) : 0;
        var prob = cdfK - cdfKm1;

        // Tail probability for maxGoals
        if (k == 0) prob += weibull.CumulativeDistribution(-0.5);
        if (k == maxGoals) prob += 1 - weibull.CumulativeDistribution(maxGoals + 0.5);

        return Math.Max(0, prob);
    }

    /// <summary>Weibull CDF at integer k (for copula coupling).</summary>
    private static double WeibullCdf(int k, Weibull weibull)
    {
        return weibull.CumulativeDistribution(k + 0.5);
    }

    /// <summary>
    /// Frank Copula density.
    /// c(u,v) = κ·(1-e^(-κ))·e^(-κ(u+v)) / [(1-e^(-κ)) - (1-e^(-κu))(1-e^(-κv))]²
    /// </summary>
    public static double FrankCopulaDensity(double u, double v, double kappa)
    {
        if (Math.Abs(kappa) < 1e-6) return 1.0; // Independence

        u = Math.Clamp(u, 0.001, 0.999);
        v = Math.Clamp(v, 0.001, 0.999);

        var expNegK = Math.Exp(-kappa);
        var expNegKu = Math.Exp(-kappa * u);
        var expNegKv = Math.Exp(-kappa * v);

        var numerator = kappa * (1 - expNegK) * Math.Exp(-kappa * (u + v));
        var base_ = (1 - expNegK) - (1 - expNegKu) * (1 - expNegKv);
        var denominator = base_ * base_;

        return Math.Max(0.5, Math.Min(3.0, numerator / Math.Max(1e-10, denominator)));
    }

    /// <summary>Kendall's tau from paired data.</summary>
    private static double KendallTau(List<double> x, List<double> y)
    {
        int concordant = 0, discordant = 0;
        for (int i = 0; i < x.Count; i++)
        {
            for (int j = i + 1; j < x.Count; j++)
            {
                var dx = x[i] - x[j];
                var dy = y[i] - y[j];
                if (dx * dy > 0) concordant++;
                else if (dx * dy < 0) discordant++;
            }
        }
        var total = concordant + discordant;
        return total > 0 ? (double)(concordant - discordant) / total : 0;
    }

    /// <summary>Convert Kendall's tau to Frank Copula κ via D1 function.</summary>
    private static double KendallToKappa(double tau)
    {
        if (Math.Abs(tau) < 0.001) return 0;
        // Approximation: tau ≈ 1 - 4/κ + 4·D1(κ)/κ where D1 is Debye function
        // For -0.5 < tau < 0.5: κ ≈ 9.2 * tau
        return 9.2 * tau;
    }

    private static double LogGamma(double x)
    {
        if (x <= 0) return 0;
        return (x - 0.5) * Math.Log(x) - x + 0.5 * Math.Log(2 * Math.PI);
    }
}
