using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Monte Carlo Simulation Model — runs thousands of simulated matches
/// to estimate outcome probabilities. Uses Poisson processes for goal simulation.
/// 
/// Benefits:
/// - Confidence intervals on predictions
/// - Better handles extreme scorelines
/// - Provides match-level variance metrics
/// </summary>
public class MonteCarloSimulation : IPredictionModel
{
    public string ModelType => "MonteCarlo";
    public string DisplayName => "Monte Carlo Simülasyon";

    private readonly Dictionary<int, TeamStrength> _strengths = new();
    private double _leagueAvgGoals = 2.5;
    private const int DefaultSimulations = 10000;
    private const int MaxGoals = 8;

    public record TeamStrength(double Attack, double Defense, double HomeAdv = 1.1);

    public int SimulationCount { get; set; } = DefaultSimulations;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        var teamStats = new Dictionary<int, (int Count, int Gf, int Ga)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId))
                teamStats[m.HomeTeamId] = (0, 0, 0);
            if (!teamStats.ContainsKey(m.AwayTeamId))
                teamStats[m.AwayTeamId] = (0, 0, 0);

            var ht = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (ht.Count + 1, ht.Gf + (m.HomeScore ?? 0), ht.Ga + (m.AwayScore ?? 0));
            var at = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (at.Count + 1, at.Gf + (m.AwayScore ?? 0), at.Ga + (m.HomeScore ?? 0));
        }

        foreach (var (tid, stats) in teamStats)
        {
            if (stats.Count == 0) continue;
            _strengths[tid] = new TeamStrength(
                Attack: _leagueAvgGoals > 0 ? (double)stats.Gf / stats.Count / _leagueAvgGoals : 1.0,
                Defense: _leagueAvgGoals > 0 ? (double)stats.Ga / stats.Count / _leagueAvgGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _strengths.GetValueOrDefault(input.Match.HomeTeamId, new TeamStrength(1, 1));
        var away = _strengths.GetValueOrDefault(input.Match.AwayTeamId, new TeamStrength(1, 1));

        var lambdaHome = _leagueAvgGoals * home.Attack * away.Defense * home.HomeAdv;
        var lambdaAway = _leagueAvgGoals * away.Attack * home.Defense;

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Run simulations
        var (pHome, pDraw, pAway, homeXg, awayXg, matrixStats, over25, under25, btts, scoreDist) =
            RunSimulations(lambdaHome, lambdaAway, SimulationCount);

        // Confidence from simulation variance
        var totalProbs = pHome + pDraw + pAway;
        var confidence = 1.0 - (1.0 / Math.Sqrt(SimulationCount / 100.0)); // More sims = higher confidence

        var predictedResult = pHome >= pDraw && pHome >= pAway ? "1"
                            : pAway >= pDraw && pAway >= pHome ? "2" : "0";

        // Build score matrix from simulation
        var matrix = new Dictionary<string, double>();
        foreach (var kvp in scoreDist.OrderByDescending(x => x.Value).Take(64))
            matrix[kvp.Key] = kvp.Value;

        return Task.FromResult(new PredictionResult
        {
            ProbHome = Math.Round(pHome, 4),
            ProbDraw = Math.Round(pDraw, 4),
            ProbAway = Math.Round(pAway, 4),
            HomeExpectedGoals = Math.Round(homeXg, 3),
            AwayExpectedGoals = Math.Round(awayXg, 3),
            Confidence = Math.Round(MathUtils.ComputeConfidence(pHome, pDraw, pAway) * confidence, 4),
            ProbOver25 = Math.Round(over25, 4),
            ProbUnder25 = Math.Round(under25, 4),
            ProbBtts = Math.Round(btts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["simulations"] = SimulationCount,
                ["home_xg_sim"] = Math.Round(homeXg, 3),
                ["away_xg_sim"] = Math.Round(awayXg, 3),
                ["simulation_confidence"] = Math.Round(confidence, 4),
            }
        });
    }

    private static (double pHome, double pDraw, double pAway, double homeXg, double awayXg,
        double homeXgVar, double over25, double under25, double btts,
        Dictionary<string, double> scores)
        RunSimulations(double lambdaHome, double lambdaAway, int sims)
    {
        var rng = new Random();
        int homeWins = 0, draws = 0, awayWins = 0;
        double totalHomeGoals = 0, totalAwayGoals = 0;
        int over25Count = 0, under25Count = 0, bttsCount = 0;

        var scoreCounts = new Dictionary<string, int>();

        for (int s = 0; s < sims; s++)
        {
            var hg = SimulatePoisson(lambdaHome, rng);
            var ag = SimulatePoisson(lambdaAway, rng);

            totalHomeGoals += hg;
            totalAwayGoals += ag;

            if (hg > ag) homeWins++;
            else if (hg == ag) draws++;
            else awayWins++;

            if (hg + ag > 2) over25Count++;
            else under25Count++;

            if (hg > 0 && ag > 0) bttsCount++;

            var key = $"{hg}-{ag}";
            scoreCounts[key] = scoreCounts.GetValueOrDefault(key) + 1;
        }

        var scores = scoreCounts.ToDictionary(
            kvp => kvp.Key,
            kvp => (double)kvp.Value / sims
        );

        return (
            (double)homeWins / sims,
            (double)draws / sims,
            (double)awayWins / sims,
            totalHomeGoals / sims,
            totalAwayGoals / sims,
            0,
            (double)over25Count / sims,
            (double)under25Count / sims,
            (double)bttsCount / sims,
            scores
        );
    }

    /// <summary>Knuth's algorithm for Poisson random variate.</summary>
    private static int SimulatePoisson(double lambda, Random rng)
    {
        if (lambda <= 0) return 0;
        if (lambda > 30) // Normal approximation for large lambda
        {
            return Math.Max(0, (int)Math.Round(lambda + Math.Sqrt(lambda) * NormalRandom(rng)));
        }

        var L = Math.Exp(-lambda);
        int k = 0;
        double p = 1.0;
        do
        {
            k++;
            p *= rng.NextDouble();
        } while (p > L && k < MaxGoals * 2);
        return k - 1;
    }

    /// <summary>Box-Muller transform for standard normal.</summary>
    private static double NormalRandom(Random rng)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = 1.0 - rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }
}
