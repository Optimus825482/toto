using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Hybrid Bayesian Network Model — combines statistical data with expert knowledge.
/// 
/// Structure:
///   TeamStrength[home] ──┐
///   TeamStrength[away] ──┤
///   HomeAdvantage ───────┤
///   Form/Momentum ───────┼──→ MatchOutcome (1,0,2)
///   HeadToHead ──────────┤
///   Fatigue/Rest ────────┘
/// 
/// Uses Naive Bayes-like structure with weighted log-probabilities.
/// Expert knowledge is injected as prior weights on each factor.
/// </summary>
public class HybridBayesianModel : IPredictionModel
{
    public string ModelType => "HybridBayes";
    public string DisplayName => "Hibrit Bayes Ağı";

    // Base team ratings (statistical)
    private readonly Dictionary<int, (double Attack, double Defense)> _teamRatings = new();

    // Head-to-head history
    private readonly Dictionary<(int, int), (int HomeWins, int Draws, int AwayWins)> _h2h = new();

    // Expert priors (configurable)
    public double FormWeight { get; set; } = 0.15;       // recent form importance
    public double H2HWeight { get; set; } = 0.10;        // head-to-head importance
    public double FatigueWeight { get; set; } = 0.05;     // rest/fatigue importance
    public double StrengthWeight { get; set; } = 0.55;    // base strength importance
    public double HomeAdvWeight { get; set; } = 0.15;     // home advantage importance

    // Form tracking: team → last N results
    private readonly Dictionary<int, List<string>> _recentForm = new();

    private readonly Dictionary<int, int> _lastMatchWeek = new();

    private double _leagueAvgGoals = 2.5;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Team ratings from goal stats
        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        var teamStats = new Dictionary<int, (int C, int Gf, int Ga)>();
        foreach (var m in played.OrderBy(m => m.MatchDate ?? DateTime.MinValue))
        {
            // Track form (last 10 results)
            if (!_recentForm.ContainsKey(m.HomeTeamId))
                _recentForm[m.HomeTeamId] = new List<string>();
            if (!_recentForm.ContainsKey(m.AwayTeamId))
                _recentForm[m.AwayTeamId] = new List<string>();

            if (m.Result != null)
            {
                _recentForm[m.HomeTeamId].Add(m.Result);
                _recentForm[m.AwayTeamId].Add(m.Result);
                // Reverse home result for away team perspective
                _recentForm[m.AwayTeamId][_recentForm[m.AwayTeamId].Count - 1] =
                    m.Result == "1" ? "2" : m.Result == "2" ? "1" : "0";
            }
            if (_recentForm[m.HomeTeamId].Count > 10)
                _recentForm[m.HomeTeamId].RemoveAt(0);
            if (_recentForm[m.AwayTeamId].Count > 10)
                _recentForm[m.AwayTeamId].RemoveAt(0);

            // H2H tracking
            var key = (Math.Min(m.HomeTeamId, m.AwayTeamId), Math.Max(m.HomeTeamId, m.AwayTeamId));
            if (!_h2h.ContainsKey(key))
                _h2h[key] = (0, 0, 0);
            var h2h = _h2h[key];
            if (m.HomeTeamId == key.Item1)
            {
                if (m.Result == "1") _h2h[key] = (h2h.HomeWins + 1, h2h.Draws, h2h.AwayWins);
                else if (m.Result == "0") _h2h[key] = (h2h.HomeWins, h2h.Draws + 1, h2h.AwayWins);
                else _h2h[key] = (h2h.HomeWins, h2h.Draws, h2h.AwayWins + 1);
            }
            else
            {
                if (m.Result == "2") _h2h[key] = (h2h.HomeWins + 1, h2h.Draws, h2h.AwayWins);
                else if (m.Result == "0") _h2h[key] = (h2h.HomeWins, h2h.Draws + 1, h2h.AwayWins);
                else _h2h[key] = (h2h.HomeWins, h2h.Draws, h2h.AwayWins + 1);
            }

            // Goals stats
            if (!teamStats.ContainsKey(m.HomeTeamId)) teamStats[m.HomeTeamId] = (0, 0, 0);
            if (!teamStats.ContainsKey(m.AwayTeamId)) teamStats[m.AwayTeamId] = (0, 0, 0);
            var ht = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (ht.C + 1, ht.Gf + (m.HomeScore ?? 0), ht.Ga + (m.AwayScore ?? 0));
            var at = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (at.C + 1, at.Gf + (m.AwayScore ?? 0), at.Ga + (m.HomeScore ?? 0));

            _lastMatchWeek[m.HomeTeamId] = m.Week;
            _lastMatchWeek[m.AwayTeamId] = m.Week;
        }

        foreach (var (tid, (c, gf, ga)) in teamStats)
        {
            if (c == 0) continue;
            _teamRatings[tid] = (
                _leagueAvgGoals > 0 ? (double)gf / c / _leagueAvgGoals : 1.0,
                _leagueAvgGoals > 0 ? (double)ga / c / _leagueAvgGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var (atkH, defH) = _teamRatings.GetValueOrDefault(input.Match.HomeTeamId, (1.0, 1.0));
        var (atkA, defA) = _teamRatings.GetValueOrDefault(input.Match.AwayTeamId, (1.0, 1.0));

        // === Factor 1: Base Strength (statistical) ===
        var strengthHome = atkH * (1.0 / Math.Max(0.3, defA));
        var strengthAway = atkA * (1.0 / Math.Max(0.3, defH));
        var strengthHomeProbs = LogSoftmax(strengthHome, 1.0, strengthAway);

        // === Factor 2: Home Advantage ===
        var homeAdvProbs = LogSoftmax(1.35, 0.9, 0.75);

        // === Factor 3: Recent Form ===
        var formHome = GetFormScore(input.Match.HomeTeamId);
        var formAway = GetFormScore(input.Match.AwayTeamId);
        var formProbs = LogSoftmax(1.0 + formHome * 0.3, 0.8, 1.0 + formAway * 0.3);

        // === Factor 4: Head-to-Head ===
        var h2hProbs = GetH2HProbs(input.Match.HomeTeamId, input.Match.AwayTeamId);

        // === Factor 5: Fatigue/Rest ===
        var restHome = GetRestDays(input.Match.HomeTeamId, input.Match.Week);
        var restAway = GetRestDays(input.Match.AwayTeamId, input.Match.Week);
        var fatigueProbs = LogSoftmax(
            1.0 + (restHome > 5 ? 0.1 : -0.05),
            1.0,
            1.0 + (restAway > 5 ? 0.1 : -0.05));

        // === Bayesian Combination: weighted sum of log-probabilities ===
        var logHome = StrengthWeight * Math.Log(strengthHomeProbs[0] + 1e-10)
                     + HomeAdvWeight * Math.Log(homeAdvProbs[0] + 1e-10)
                     + FormWeight * Math.Log(formProbs[0] + 1e-10)
                     + H2HWeight * Math.Log(h2hProbs[0] + 1e-10)
                     + FatigueWeight * Math.Log(fatigueProbs[0] + 1e-10);

        var logDraw = StrengthWeight * Math.Log(strengthHomeProbs[1] + 1e-10)
                     + HomeAdvWeight * Math.Log(homeAdvProbs[1] + 1e-10)
                     + FormWeight * Math.Log(formProbs[1] + 1e-10)
                     + H2HWeight * Math.Log(h2hProbs[1] + 1e-10)
                     + FatigueWeight * Math.Log(fatigueProbs[1] + 1e-10);

        var logAway = StrengthWeight * Math.Log(strengthHomeProbs[2] + 1e-10)
                     + HomeAdvWeight * Math.Log(homeAdvProbs[2] + 1e-10)
                     + FormWeight * Math.Log(formProbs[2] + 1e-10)
                     + H2HWeight * Math.Log(h2hProbs[2] + 1e-10)
                     + FatigueWeight * Math.Log(fatigueProbs[2] + 1e-10);

        // Softmax back to probabilities
        var maxLog = Math.Max(logHome, Math.Max(logDraw, logAway));
        var expH = Math.Exp(logHome - maxLog);
        var expD = Math.Exp(logDraw - maxLog);
        var expA = Math.Exp(logAway - maxLog);
        var sum = expH + expD + expA;

        var pHome = expH / sum;
        var pDraw = expD / sum;
        var pAway = expA / sum;

        // Expected goals
        var homeLambda = Math.Clamp(_leagueAvgGoals * atkH * defA * 1.1, 0.2, 5.0);
        var awayLambda = Math.Clamp(_leagueAvgGoals * atkA * defH, 0.2, 4.5);

        var matrix = MathUtils.BuildScoreMatrix(homeLambda, awayLambda);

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
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["form_home"] = Math.Round(formHome, 2),
                ["form_away"] = Math.Round(formAway, 2),
                ["rest_home"] = restHome,
                ["rest_away"] = restAway,
                ["strength_weight"] = StrengthWeight,
                ["form_weight"] = FormWeight,
                ["h2h_weight"] = H2HWeight,
            }
        });
    }

    /// <summary>Compute team form score from recent results.</summary>
    private double GetFormScore(int teamId)
    {
        if (!_recentForm.TryGetValue(teamId, out var form) || form.Count == 0)
            return 0.0;

        double score = 0;
        // More recent = more weight (exponential decay)
        for (int i = 0; i < form.Count; i++)
        {
            var weight = Math.Exp(-0.2 * (form.Count - 1 - i)); // newer = higher weight
            score += weight * (form[i] == "1" ? 1.0 : form[i] == "0" ? 0.3 : -0.2);
        }

        var totalWeight = form.Sum(i => Math.Exp(-0.2 * (form.Count - 1 - form.IndexOf(i))));
        return totalWeight > 0 ? score / form.Count : 0;
    }

    /// <summary>Get head-to-head probabilities.</summary>
    private double[] GetH2HProbs(int homeId, int awayId)
    {
        var key = (Math.Min(homeId, awayId), Math.Max(homeId, awayId));
        if (!_h2h.TryGetValue(key, out var h2h) || (h2h.HomeWins + h2h.Draws + h2h.AwayWins) == 0)
            return new[] { 0.45, 0.25, 0.30 }; // default prior

        var total = h2h.HomeWins + h2h.Draws + h2h.AwayWins + 3; // +3 for Laplace smoothing

        if (homeId == key.Item1)
            return new[] {
                (double)(h2h.HomeWins + 1) / total,
                (double)(h2h.Draws + 1) / total,
                (double)(h2h.AwayWins + 1) / total
            };
        else
            return new[] {
                (double)(h2h.AwayWins + 1) / total,
                (double)(h2h.Draws + 1) / total,
                (double)(h2h.HomeWins + 1) / total
            };
    }

    /// <summary>Calculate approximate rest days for a team.</summary>
    private int GetRestDays(int teamId, int currentWeek)
    {
        var lastWeek = _lastMatchWeek.GetValueOrDefault(teamId, currentWeek);
        return Math.Max(1, (currentWeek - lastWeek) * 7);
    }

    /// <summary>Softmax normalized probability vector.</summary>
    private static double[] LogSoftmax(double a, double b, double c)
    {
        var maxVal = Math.Max(a, Math.Max(b, c));
        var expA = Math.Exp(a - maxVal);
        var expB = Math.Exp(b - maxVal);
        var expC = Math.Exp(c - maxVal);
        var sum = expA + expB + expC;
        return new[] { expA / sum, expB / sum, expC / sum };
    }
}
