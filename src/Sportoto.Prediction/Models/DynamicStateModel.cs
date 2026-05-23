using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Dynamic State Model — Kalman-filtered team strength tracking.
/// Each team has a hidden state [attack, defense] that evolves via random walk.
/// Kalman filter provides optimal Bayesian state estimation after each match.
/// 
/// Process model:  x_t = x_{t-1} + w_t    (random walk, w ~ N(0, Q))
/// Observation:    y_t = goals_from_match  (comes from Poisson with rate = f(x_t))
/// </summary>
public class DynamicStateModel : IPredictionModel
{
    public string ModelType => "DynamicState";
    public string DisplayName => "Dinamik Durum";

    // Kalman filter parameters
    private const double ProcessNoise = 0.03;   // Q — how much teams change week-to-week
    private const double ObservationNoise = 0.5; // R — goal variability
    private const double InitialUncertainty = 0.5;

    // Team states: (attack, defense, attack_variance, defense_variance)
    private readonly Dictionary<int, (double Atk, double Def, double PAtk, double PDef)> _states = new();
    private double _leagueAvgGoals = 2.5;

    // Last update week for each team (process noise accumulates over time)
    private readonly Dictionary<int, int> _lastWeek = new();

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches
            .Where(m => m.HasResult)
            .OrderBy(m => m.MatchDate ?? DateTime.MinValue)
            .ToList();

        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        // Initialize states from first few matches
        var initStats = new Dictionary<int, (int C, int Gf, int Ga)>();
        foreach (var m in played.Take(Math.Min(50, played.Count)))
        {
            InitTeam(m.HomeTeamId, initStats);
            InitTeam(m.AwayTeamId, initStats);
            var ht = initStats[m.HomeTeamId];
            initStats[m.HomeTeamId] = (ht.C + 1, ht.Gf + (m.HomeScore ?? 0), ht.Ga + (m.AwayScore ?? 0));
            var at = initStats[m.AwayTeamId];
            initStats[m.AwayTeamId] = (at.C + 1, at.Gf + (m.AwayScore ?? 0), at.Ga + (m.HomeScore ?? 0));
        }

        foreach (var (tid, (c, gf, ga)) in initStats)
        {
            if (c == 0) continue;
            _states[tid] = (
                (double)gf / c / Math.Max(0.5, _leagueAvgGoals),
                (double)ga / c / Math.Max(0.5, _leagueAvgGoals),
                InitialUncertainty / Math.Sqrt(c + 1),
                InitialUncertainty / Math.Sqrt(c + 1)
            );
        }

        // Process all matches with Kalman updates
        foreach (var m in played)
        {
            if (!_states.ContainsKey(m.HomeTeamId))
                _states[m.HomeTeamId] = (1.0, 1.0, InitialUncertainty, InitialUncertainty);
            if (!_states.ContainsKey(m.AwayTeamId))
                _states[m.AwayTeamId] = (1.0, 1.0, InitialUncertainty, InitialUncertainty);

            // Apply process noise for elapsed time
            ApplyProcessNoise(m.HomeTeamId, m.Week);
            ApplyProcessNoise(m.AwayTeamId, m.Week);

            // Kalman update
            KalmanUpdate(m);

            _lastWeek[m.HomeTeamId] = m.Week;
            _lastWeek[m.AwayTeamId] = m.Week;
        }

        return Task.CompletedTask;
    }

    private void ApplyProcessNoise(int teamId, int currentWeek)
    {
        if (!_states.TryGetValue(teamId, out var s)) return;
        var lastW = _lastWeek.GetValueOrDefault(teamId, currentWeek);
        var weeksPassed = Math.Max(0, currentWeek - lastW);

        // Process noise grows with time: P' = P + Q * time
        var q = ProcessNoise * (1.0 + weeksPassed * 0.5);
        _states[teamId] = (s.Atk, s.Def,
            Math.Sqrt(s.PAtk * s.PAtk + q),
            Math.Sqrt(s.PDef * s.PDef + q));
    }

    private void KalmanUpdate(Match m)
    {
        var (atkH, defH, pAtkH, pDefH) = _states[m.HomeTeamId];
        var (atkA, defA, pAtkA, pDefA) = _states[m.AwayTeamId];

        var homeGoals = m.HomeScore ?? 0;
        var awayGoals = m.AwayScore ?? 0;

        // Expected goals: E[home] = league_avg * attack_h * defense_a * home_adv
        var expectedHome = _leagueAvgGoals * atkH * defA * 1.1;
        var expectedAway = _leagueAvgGoals * atkA * defH;

        // Observation: both teams' actual goals
        // Innovation (prediction error)
        var innovHome = homeGoals - expectedHome;
        var innovAway = awayGoals - expectedAway;

        // Kalman gain: K = P * H^T / (H * P * H^T + R)
        // Simplified: each parameter updated independently
        var R = ObservationNoise;

        // Home attack gain: how much we trust the observation vs prior
        var kHomeAtk = pAtkH * pAtkH / (pAtkH * pAtkH + R);
        var kHomeDef = pDefH * pDefH / (pDefH * pDefH + R);
        var kAwayAtk = pAtkA * pAtkA / (pAtkA * pAtkA + R);
        var kAwayDef = pDefA * pDefA / (pDefA * pDefA + R);

        // Update states
        _states[m.HomeTeamId] = (
            Math.Clamp(atkH + kHomeAtk * innovHome * 0.5, 0.3, 3.0),
            Math.Clamp(defH - kHomeDef * innovAway * 0.3, 0.3, 3.0),
            Math.Sqrt((1 - kHomeAtk) * pAtkH * pAtkH),
            Math.Sqrt((1 - kHomeDef) * pDefH * pDefH)
        );

        _states[m.AwayTeamId] = (
            Math.Clamp(atkA + kAwayAtk * innovAway * 0.5, 0.3, 3.0),
            Math.Clamp(defA - kAwayDef * innovHome * 0.3, 0.3, 3.0),
            Math.Sqrt((1 - kAwayAtk) * pAtkA * pAtkA),
            Math.Sqrt((1 - kAwayDef) * pDefA * pDefA)
        );
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var (atkH, defH, pAtkH, pDefH) = _states.GetValueOrDefault(
            input.Match.HomeTeamId, (1.0, 1.0, InitialUncertainty, InitialUncertainty));
        var (atkA, defA, pAtkA, pDefA) = _states.GetValueOrDefault(
            input.Match.AwayTeamId, (1.0, 1.0, InitialUncertainty, InitialUncertainty));

        // Apply process noise forward to match week
        var week = input.Match.Week;
        var lastWeekH = _lastWeek.GetValueOrDefault(input.Match.HomeTeamId, week);
        var lastWeekA = _lastWeek.GetValueOrDefault(input.Match.AwayTeamId, week);
        var weeksPassedH = Math.Max(0, week - lastWeekH);
        var weeksPassedA = Math.Max(0, week - lastWeekA);

        var extraUncertaintyH = ProcessNoise * (1.0 + weeksPassedH * 0.5);
        var extraUncertaintyA = ProcessNoise * (1.0 + weeksPassedA * 0.5);

        // Expected goals
        var homeLambda = _leagueAvgGoals * atkH * defA * 1.1;
        var awayLambda = _leagueAvgGoals * atkA * defH;

        homeLambda = Math.Clamp(homeLambda, 0.1, 6.0);
        awayLambda = Math.Clamp(awayLambda, 0.1, 6.0);

        // Uncertainty in predictions (higher variance → more uniform probs)
        var homeUncertainty = Math.Min(1.0, pAtkH + pDefA + extraUncertaintyH);
        var awayUncertainty = Math.Min(1.0, pAtkA + pDefH + extraUncertaintyA);

        var matrix = MathUtils.BuildScoreMatrix(homeLambda, awayLambda);
        var (pHome, pDraw, pAway) = MathUtils.OutcomeProbsFromMatrix(matrix);

        // Mix with uniform distribution based on uncertainty
        var mix = 0.5 * (homeUncertainty + awayUncertainty);
        pHome = pHome * (1 - mix) + (1.0 / 3) * mix;
        pDraw = pDraw * (1 - mix) + (1.0 / 3) * mix;
        pAway = pAway * (1 - mix) + (1.0 / 3) * mix;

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
            HomeExpectedGoals = Math.Round(homeLambda, 3),
            AwayExpectedGoals = Math.Round(awayLambda, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway) * (1 - mix),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["kalman_home_attack"] = Math.Round(atkH, 3),
                ["kalman_home_defense"] = Math.Round(defH, 3),
                ["kalman_away_attack"] = Math.Round(atkA, 3),
                ["kalman_away_defense"] = Math.Round(defA, 3),
                ["home_uncertainty"] = Math.Round(homeUncertainty, 3),
                ["away_uncertainty"] = Math.Round(awayUncertainty, 3),
                ["uncertainty_mix"] = Math.Round(mix, 3),
            }
        });
    }

    private static void InitTeam(int id, Dictionary<int, (int, int, int)> stats)
    {
        if (!stats.ContainsKey(id)) stats[id] = (0, 0, 0);
    }
}
