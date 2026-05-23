using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Negative Binomial Model — handles overdispersion (variance > mean).
/// P(X=k) = C(k+r-1, k) · p^r · (1-p)^k
/// where r = dispersion, p = success probability.
/// </summary>
public class NegativeBinomialModel : IPredictionModel
{
    public string ModelType => "NegBinom";
    public string DisplayName => "Negatif Binom";

    private readonly Dictionary<int, NbParams> _teamParams = new();
    private double _leagueAvgGoals = 2.5;

    public record NbParams(double Attack, double Defense, double R, double P);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        // Method of moments: for each team, estimate r and p
        var teamStats = new Dictionary<int, (int Count, List<int> HomeGoals, List<int> AwayGoals)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId))
                teamStats[m.HomeTeamId] = (0, new List<int>(), new List<int>());
            if (!teamStats.ContainsKey(m.AwayTeamId))
                teamStats[m.AwayTeamId] = (0, new List<int>(), new List<int>());

            var ht = teamStats[m.HomeTeamId];
            ht.HomeGoals.Add(m.HomeScore ?? 0);
            ht.AwayGoals.Add(m.AwayScore ?? 0);
            teamStats[m.HomeTeamId] = (ht.Count + 1, ht.HomeGoals, ht.AwayGoals);

            var at = teamStats[m.AwayTeamId];
            at.AwayGoals.Add(m.AwayScore ?? 0);
            at.HomeGoals.Add(m.HomeScore ?? 0);
            teamStats[m.AwayTeamId] = (at.Count + 1, at.HomeGoals, at.AwayGoals);
        }

        foreach (var (tid, stats) in teamStats)
        {
            var allGoals = stats.HomeGoals.Concat(stats.AwayGoals).Select(x => (double)x).ToList();
            var mean = allGoals.Average();
            var variance = allGoals.Count > 1
                ? allGoals.Sum(x => (x - mean) * (x - mean)) / (allGoals.Count - 1)
                : mean;

            // Method of moments: r = mean² / (variance - mean), p = mean / variance
            var r = variance > mean ? mean * mean / (variance - mean) : 1.0;
            var p = variance > 0 ? mean / variance : 0.5;

            r = Math.Clamp(r, 0.5, 20.0);
            p = Math.Clamp(p, 0.1, 0.9);

            var attackStrength = _leagueAvgGoals > 0 ? mean / _leagueAvgGoals : 1.0;
            _teamParams[tid] = new NbParams(
                Math.Clamp(attackStrength, 0.3, 3.0),
                1.0, r, p
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = GetParams(input.Match.HomeTeamId);
        var away = GetParams(input.Match.AwayTeamId);

        // Mean goals = r*(1-p)/p for NB, scale by strength
        var homeMean = home.R * (1 - home.P) / home.P * home.Attack;
        var awayMean = away.R * (1 - away.P) / away.P * away.Attack;

        var lambdaHome = Math.Clamp(homeMean * 1.1, 0.1, 6.0); // home advantage
        var lambdaAway = Math.Clamp(awayMean, 0.1, 6.0);

        var matrix = BuildNbMatrix(lambdaHome, lambdaAway, home.R, away.R, home.P, away.P);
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
                ["home_r"] = Math.Round(home.R, 2),
                ["home_p"] = Math.Round(home.P, 3),
                ["away_r"] = Math.Round(away.R, 2),
                ["away_p"] = Math.Round(away.P, 3),
                ["dispersion_home"] = Math.Round(home.R * (1 - home.P) / (home.P * home.P), 2),
                ["dispersion_away"] = Math.Round(away.R * (1 - away.P) / (away.P * away.P), 2),
            }
        });
    }

    private static Dictionary<string, double> BuildNbMatrix(
        double lambdaH, double lambdaA, double rH, double rA, double pH, double pA, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();
        for (int h = 0; h <= maxGoals; h++)
        {
            for (int a = 0; a <= maxGoals; a++)
            {
                var prob = NbPmfApprox(h, lambdaH, rH, pH) * NbPmfApprox(a, lambdaA, rA, pA);
                if (prob > 0.0001)
                    matrix[$"{h}-{a}"] = prob;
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

    /// <summary>
    /// NB PMF via gamma-Poisson mixture: use Poisson with gamma-distributed lambda.
    /// Approximate for speed using the standard NB PMF.
    /// </summary>
    private static double NbPmfApprox(int k, double mean, double r, double p)
    {
        // Re-parameterize: mean = r*(1-p)/p
        // PMF = Gamma(r+k) / (k! * Gamma(r)) * p^r * (1-p)^k
        if (r <= 0 || p <= 0 || p >= 1) return MathUtils.PoissonPmf(k, mean);

        var logProb = LogGamma(r + k) - LogGamma(r) - LogFactorial(k)
                      + r * Math.Log(p) + k * Math.Log(1 - p);
        return Math.Exp(logProb);
    }

    private static double LogGamma(double x)
    {
        // Stirling's approximation for Gamma
        if (x <= 0) return 0;
        return (x - 0.5) * Math.Log(x) - x + 0.5 * Math.Log(2 * Math.PI);
    }

    private static double LogFactorial(int n)
    {
        if (n <= 1) return 0;
        double sum = 0;
        for (int i = 2; i <= n; i++) sum += Math.Log(i);
        return sum;
    }

    private NbParams GetParams(int teamId) =>
        _teamParams.GetValueOrDefault(teamId, new NbParams(1.0, 1.0, 2.0, 0.5));
}
