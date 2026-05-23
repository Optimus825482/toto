using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Dixon-Coles Model (1997) — extends Poisson with:
/// 1. ρ (rho) correction for low-score matches (0-0, 1-0, 0-1, 1-1)
/// 2. ξ (xi) time decay weighting — recent matches matter more
/// </summary>
public class DixonColesModel : IPredictionModel
{
    public string ModelType => "DixonColes";
    public string DisplayName => "Dixon-Coles";

    // Model parameters
    private double _rho = -0.13;      // low-score correction factor
    private double _xi = 0.002;        // time decay factor
    private double _gamma = 0.15;      // Rue-Salvesen underestimation damping
    private double _leagueAvgGoals = 2.5;
    private readonly Dictionary<int, TeamParams> _teamParams = new();
    private List<(int HomeTeamId, int AwayTeamId, DateTime? Date, int HomeGoals, int AwayGoals)> _trainingData = new();

    public record TeamParams(double Attack, double Defense);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Store for parameter estimation
        _trainingData = played.Select(m => (
            m.HomeTeamId, m.AwayTeamId, m.MatchDate,
            m.HomeScore ?? 0, m.AwayScore ?? 0)).ToList();

        // League average
        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count;

        // Estimate attack/defense parameters via iterative method
        EstimateTeamParameters(played);

        // Estimate ρ from low-score match frequency
        EstimateRho(played);

        return Task.CompletedTask;
    }

    private void EstimateTeamParameters(List<Match> playedMatches)
    {
        // Simple MLE-like estimation:
        // attack_i = sum(goals_scored_by_i) / sum(league_avg * defense_opponent)
        // defense_i = sum(goals_conceded_by_i) / sum(league_avg * attack_opponent)

        var teamAttack = new Dictionary<int, double>();
        var teamDefense = new Dictionary<int, double>();
        var teamMatchCount = new Dictionary<int, int>();

        foreach (var m in playedMatches)
        {
            if (!teamAttack.ContainsKey(m.HomeTeamId)) { teamAttack[m.HomeTeamId] = 0; teamDefense[m.HomeTeamId] = 0; teamMatchCount[m.HomeTeamId] = 0; }
            if (!teamAttack.ContainsKey(m.AwayTeamId)) { teamAttack[m.AwayTeamId] = 0; teamDefense[m.AwayTeamId] = 0; teamMatchCount[m.AwayTeamId] = 0; }
            teamMatchCount[m.HomeTeamId]++;
            teamMatchCount[m.AwayTeamId]++;
        }

        // Iterative estimation (2-3 passes)
        for (int iter = 0; iter < 5; iter++)
        {
            foreach (var m in playedMatches)
            {
                var homeStrength = teamAttack.GetValueOrDefault(m.HomeTeamId, 1.0);
                var awayStrength = teamAttack.GetValueOrDefault(m.AwayTeamId, 1.0);
                var homeDef = teamDefense.GetValueOrDefault(m.HomeTeamId, 1.0);
                var awayDef = teamDefense.GetValueOrDefault(m.AwayTeamId, 1.0);

                // Home attack contribution
                var expectedHomeGoals = _leagueAvgGoals * homeStrength * awayDef * 1.1;
                var expectedAwayGoals = _leagueAvgGoals * awayStrength * homeDef;

                if (expectedHomeGoals > 0)
                {
                    var weight = GetTimeWeight(m.MatchDate);
                    teamAttack[m.HomeTeamId] += weight * (m.HomeScore ?? 0) / expectedHomeGoals;
                    teamDefense[m.AwayTeamId] += weight * (m.HomeScore ?? 0) / (expectedHomeGoals > 0 ? expectedHomeGoals : 1);
                }
                if (expectedAwayGoals > 0)
                {
                    var weightAway = GetTimeWeight(m.MatchDate);
                    teamAttack[m.AwayTeamId] += weightAway * (m.AwayScore ?? 0) / expectedAwayGoals;
                    teamDefense[m.HomeTeamId] += weightAway * (m.AwayScore ?? 0) / (expectedAwayGoals > 0 ? expectedAwayGoals : 1);
                }
            }
        }

        // Normalize and store
        var avgAttack = teamAttack.Values.Where(v => v > 0).DefaultIfEmpty(1).Average();
        var avgDefense = teamDefense.Values.Where(v => v > 0).DefaultIfEmpty(1).Average();

        foreach (var tid in teamAttack.Keys)
        {
            var atk = avgAttack > 0 ? teamAttack[tid] / avgAttack : 1.0;
            var df = avgDefense > 0 ? teamDefense[tid] / avgDefense : 1.0;
            _teamParams[tid] = new TeamParams(
                Math.Clamp(atk, 0.1, 3.0),
                Math.Clamp(df, 0.1, 3.0)
            );
        }
    }

    private void EstimateRho(List<Match> playedMatches)
    {
        // Count observed low-score matches
        var lowScoreCount = playedMatches.Count(m =>
            (m.HomeScore ?? 0) <= 1 && (m.AwayScore ?? 0) <= 1);
        var totalCount = playedMatches.Count;

        if (totalCount == 0) return;

        var observedLowScoreRatio = (double)lowScoreCount / totalCount;

        // Expected low-score ratio from independent Poisson
        var expectedLowScoreRatio = 0.0;
        foreach (var m in playedMatches.Take(200)) // sample for performance
        {
            var p = _teamParams.GetValueOrDefault(m.HomeTeamId, new TeamParams(1, 1));
            var q = _teamParams.GetValueOrDefault(m.AwayTeamId, new TeamParams(1, 1));
            var lh = _leagueAvgGoals * p.Attack * q.Defense * 1.1;
            var la = _leagueAvgGoals * q.Attack * p.Defense;

            double matchProb = 0;
            for (int h = 0; h <= 1; h++)
                for (int a = 0; a <= 1; a++)
                    matchProb += MathUtils.PoissonPmf(h, lh) * MathUtils.PoissonPmf(a, la);

            expectedLowScoreRatio += matchProb;
        }
        expectedLowScoreRatio /= Math.Min(200, playedMatches.Count);

        // ρ adjusts independent Poisson to match observed
        var diff = observedLowScoreRatio - expectedLowScoreRatio;
        _rho = Math.Clamp(diff * 2 - 0.1, -0.35, 0.0);
    }

    /// <summary>Exponential time-decay weight for historical matches.</summary>
    private double GetTimeWeight(DateTime? matchDate)
    {
        if (matchDate == null || _xi <= 0) return 1.0;
        var daysOld = (DateTime.UtcNow - matchDate.Value).TotalDays;
        return Math.Exp(-_xi * daysOld);
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeParams = _teamParams.GetValueOrDefault(input.Match.HomeTeamId, new TeamParams(1.0, 1.0));
        var awayParams = _teamParams.GetValueOrDefault(input.Match.AwayTeamId, new TeamParams(1.0, 1.0));

        // Expected goals
        var lambdaHome = _leagueAvgGoals * homeParams.Attack * awayParams.Defense * 1.1;
        var lambdaAway = _leagueAvgGoals * awayParams.Attack * homeParams.Defense;

        // Apply Rue-Salvesen γ damping for large rating differences
        var delta = (homeParams.Attack + homeParams.Defense - awayParams.Attack - awayParams.Defense) / 2;
        var gammaFactor = 1.0 - _gamma * Math.Abs(delta);
        gammaFactor = Math.Clamp(gammaFactor, 0.7, 1.0);

        if (delta > 0)
            lambdaAway *= gammaFactor; // dampen away team when home is stronger
        else
            lambdaHome *= gammaFactor;  // dampen home team when away is stronger

        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Build score matrix with Dixon-Coles ρ correction
        var matrix = BuildDixonColesMatrix(lambdaHome, lambdaAway);

        var (pHome, pDraw, pAway) = MathUtils.OutcomeProbsFromMatrix(matrix);
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Over/Under 2.5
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
                            : pAway >= pDraw && pAway >= pHome ? "2"
                            : "0";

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
                ["rho"] = _rho,
                ["xi"] = _xi,
                ["gamma"] = _gamma,
                ["league_avg_goals"] = _leagueAvgGoals,
            }
        });
    }

    /// <summary>Build score matrix with Dixon-Coles ρ low-score correction.</summary>
    private Dictionary<string, double> BuildDixonColesMatrix(double lambdaHome, double lambdaAway, int maxGoals = 8)
    {
        var matrix = new Dictionary<string, double>();

        for (int h = 0; h <= maxGoals; h++)
        {
            for (int a = 0; a <= maxGoals; a++)
            {
                var prob = MathUtils.PoissonPmf(h, lambdaHome) * MathUtils.PoissonPmf(a, lambdaAway);

                // Dixon-Coles ρ correction for low scores (0-0, 1-0, 0-1, 1-1)
                if (h <= 1 && a <= 1)
                {
                    // τ(i,j) = 1 + (i - λ₁)(j - λ₂)ρ / √(λ₁λ₂)
                    // Simplified: τ ≈ 1 - ρ for diagonal, τ ≈ 1 + ρ for off-diagonal
                    var tau = h == a
                        ? 1.0 + _rho  // increase draw probabilities
                        : 1.0 - _rho; // decrease non-draw low scores
                    prob *= Math.Max(0.01, tau);
                }

                if (prob > 0.0001)
                    matrix[$"{h}-{a}"] = prob;
            }
        }

        // Renormalize
        var total = matrix.Values.Sum();
        if (total > 0)
        {
            var keys = matrix.Keys.ToList();
            foreach (var key in keys)
                matrix[key] /= total;
        }

        return matrix;
    }
}