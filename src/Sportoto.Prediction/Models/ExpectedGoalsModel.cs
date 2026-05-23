using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Expected Goals (xG) Model — shot-based scoring probability.
/// 
/// Core xG formula (simple version, no event data):
///   xG = sigmoid(β₀ + β₁·distance + β₂·angle + β₃·header + β₄·pressure)
/// 
/// When StatsBomb event data is available, trains a richer model.
/// Falls back to a calibrated distance-angle model otherwise.
/// 
/// References:
/// - StatsBomb Open Data (github.com/statsbomb/open-data)
/// - Rathke (2017), "An examination of expected goals"
/// </summary>
public class ExpectedGoalsModel : IPredictionModel
{
    public string ModelType => "ExpectedGoals";
    public string DisplayName => "Beklenen Gol (xG)";

    // xG model coefficients (logistic regression)
    private double _b0 = 0.5;      // intercept
    private double _bDist = -0.12; // distance (negative = further = harder)
    private double _bAngle = 0.06; // angle (wider = harder)
    private double _bHeader = -0.5; // header penalty
    private double _bPressure = -0.3; // defensive pressure

    private readonly Dictionary<int, TeamStrength> _strengths = new();
    private double _leagueAvgGoals = 2.5;

    // Shot data from StatsBomb (optional)
    private readonly List<ShotRecord> _shotData = new();

    public record TeamStrength(double Attack, double Defense);
    public record ShotRecord(double Distance, double Angle, bool IsHeader, bool UnderPressure, bool IsGoal);

    /// <summary>Load StatsBomb event data for model training.</summary>
    public void LoadShotData(IReadOnlyList<ShotRecord> shots)
    {
        _shotData.AddRange(shots);
        if (_shotData.Count > 10)
            TrainXgModel();
    }

    private void TrainXgModel()
    {
        // Simple logistic regression on shot data
        double lr = 0.001;
        for (int epoch = 0; epoch < 100; epoch++)
        {
            double gradB0 = 0, gradBd = 0, gradBa = 0, gradBh = 0, gradBp = 0;
            foreach (var s in _shotData)
            {
                var xg = PredictXg(s.Distance, s.Angle, s.IsHeader, s.UnderPressure);
                var error = xg - (s.IsGoal ? 1.0 : 0.0);
                gradB0 += error;
                gradBd += error * s.Distance;
                gradBa += error * s.Angle;
                gradBh += error * (s.IsHeader ? 1.0 : 0.0);
                gradBp += error * (s.UnderPressure ? 1.0 : 0.0);
            }
            var n = _shotData.Count;
            _b0 -= lr * gradB0 / n;
            _bDist -= lr * gradBd / n;
            _bAngle -= lr * gradBa / n;
            _bHeader -= lr * gradBh / n;
            _bPressure -= lr * gradBp / n;
        }
    }

    /// <summary>Calculate xG for a single shot.</summary>
    public double PredictXg(double distance, double angle, bool isHeader, bool underPressure)
    {
        var z = _b0 + _bDist * distance + _bAngle * angle
                + (isHeader ? _bHeader : 0) + (underPressure ? _bPressure : 0);
        return Sigmoid(z);
    }

    /// <summary>Estimate total xG for a team based on strength.</summary>
    public double EstimateTeamXg(double attackStrength, double opponentDefense, double homeBonus = 1.0)
    {
        // Baseline xG per shot × expected shots
        var avgShots = 12.0 * attackStrength / Math.Max(0.5, opponentDefense);
        var avgXgPerShot = 0.12 * attackStrength * homeBonus;
        return avgShots * avgXgPerShot;
    }

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAvgGoals = (double)totalGoals / played.Count / 2.0;

        // Calibrate base xG from goal data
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

        // If we have shot data, train xG model
        if (_shotData.Count > 10)
            TrainXgModel();

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _strengths.GetValueOrDefault(input.Match.HomeTeamId, new TeamStrength(1, 1));
        var away = _strengths.GetValueOrDefault(input.Match.AwayTeamId, new TeamStrength(1, 1));

        // Estimate xG for each team
        var homeXg = EstimateTeamXg(home.Attack, away.Defense, 1.1);
        var awayXg = EstimateTeamXg(away.Attack, home.Defense, 1.0);

        // Map xG to expected goals (with variance)
        var lambdaHome = Math.Clamp(homeXg, 0.2, 5.0);
        var lambdaAway = Math.Clamp(awayXg, 0.2, 5.0);

        var matrix = MathUtils.BuildScoreMatrix(lambdaHome, lambdaAway);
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

        // xG-based match quality metrics
        var shotDataUsed = _shotData.Count > 10;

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
                ["xg_home"] = Math.Round(homeXg, 3),
                ["xg_away"] = Math.Round(awayXg, 3),
                ["xg_per_shot_home"] = Math.Round(PredictXg(15, 60, false, false), 3),
                ["shot_data_trained"] = shotDataUsed ? 1 : 0,
                ["b_distance"] = Math.Round(_bDist, 4),
                ["b_angle"] = Math.Round(_bAngle, 4),
            }
        });
    }

    private static double Sigmoid(double x) => 1.0 / (1.0 + Math.Exp(-x));
}
