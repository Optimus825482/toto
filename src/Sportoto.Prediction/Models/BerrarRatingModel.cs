using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Berrar Rating Model — logistic function-based football rating.
/// Uses separate offensive/defensive strength channels with logistic transform.
/// P(home win) = logistic(α·Ha - β·Ad + γ·home_adv - α·Aa + β·Hd)
/// RPS: 0.2054 (with XGBoost augmentation).
/// </summary>
public class BerrarRatingModel : IPredictionModel
{
    public string ModelType => "Berrar";
    public string DisplayName => "Berrar Rating";

    // Logistic parameters
    private const double Alpha = 1.2;  // offensive weight
    private const double Beta = 1.0;   // defensive weight
    private const double Gamma = 0.4;  // home advantage
    private const double Omega = 0.08; // learning rate
    private const double InitialStrength = 0.0;

    private readonly Dictionary<int, (double Off, double Def)> _ratings = new();

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches
            .Where(m => m.HasResult)
            .OrderBy(m => m.MatchDate ?? DateTime.MinValue)
            .ToList();

        if (played.Count == 0) return Task.CompletedTask;

        foreach (var m in played)
        {
            if (!_ratings.ContainsKey(m.HomeTeamId))
                _ratings[m.HomeTeamId] = (InitialStrength, InitialStrength);
            if (!_ratings.ContainsKey(m.AwayTeamId))
                _ratings[m.AwayTeamId] = (InitialStrength, InitialStrength);

            UpdateFromMatch(m);
        }

        return Task.CompletedTask;
    }

    private void UpdateFromMatch(Match m)
    {
        var (homeOff, homeDef) = _ratings[m.HomeTeamId];
        var (awayOff, awayDef) = _ratings[m.AwayTeamId];

        var homeGoals = m.HomeScore ?? 0;
        var awayGoals = m.AwayScore ?? 0;

        // Logistic expected values for goals
        var expectedHomeGoals = Sigmoid(Alpha * homeOff - Beta * awayDef + Gamma);
        var expectedAwayGoals = Sigmoid(Alpha * awayOff - Beta * homeDef);

        // Goal differences (scale to -1 to 1 range)
        var maxGoals = 5.0;
        var homeError = (homeGoals - expectedHomeGoals) / maxGoals;
        var awayError = (awayGoals - expectedAwayGoals) / maxGoals;

        // Update: offensive strength increases when scoring above expected
        var newHomeOff = homeOff + Omega * homeError * Alpha;
        var newHomeDef = homeDef - Omega * awayError * Beta;
        var newAwayOff = awayOff + Omega * awayError * Alpha;
        var newAwayDef = awayDef - Omega * homeError * Beta;

        // Weighted update (conservative)
        _ratings[m.HomeTeamId] = (
            homeOff * 0.85 + newHomeOff * 0.15,
            homeDef * 0.85 + newHomeDef * 0.15
        );
        _ratings[m.AwayTeamId] = (
            awayOff * 0.85 + newAwayOff * 0.15,
            awayDef * 0.85 + newAwayDef * 0.15
        );
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var (homeOff, homeDef) = _ratings.GetValueOrDefault(input.Match.HomeTeamId, (InitialStrength, InitialStrength));
        var (awayOff, awayDef) = _ratings.GetValueOrDefault(input.Match.AwayTeamId, (InitialStrength, InitialStrength));

        // Logistic probabilities
        var homeScore = Alpha * homeOff - Beta * awayDef + Gamma;
        var awayScore = Alpha * awayOff - Beta * homeDef;

        var pHomeRaw = Sigmoid(homeScore - awayScore);
        var pAwayRaw = Sigmoid(awayScore - homeScore);
        var pDrawRaw = 1.0 - pHomeRaw - pAwayRaw;
        if (pDrawRaw < 0) { var t = pHomeRaw + pAwayRaw; pHomeRaw /= t; pAwayRaw /= t; pDrawRaw = 0; }

        var (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHomeRaw, pDrawRaw, pAwayRaw);

        // Expected goals via inverse sigmoid
        var lambdaHome = Math.Clamp(Sigmoid(homeScore) * 4.0, 0.2, 5.0);
        var lambdaAway = Math.Clamp(Sigmoid(awayScore) * 3.5, 0.2, 4.5);

        var matrix = MathUtils.BuildScoreMatrix(lambdaHome, lambdaAway);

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
                ["berrar_home_off"] = Math.Round(homeOff, 4),
                ["berrar_home_def"] = Math.Round(homeDef, 4),
                ["berrar_away_off"] = Math.Round(awayOff, 4),
                ["berrar_away_def"] = Math.Round(awayDef, 4),
                ["home_score_raw"] = Math.Round(homeScore, 3),
                ["away_score_raw"] = Math.Round(awayScore, 3),
            }
        });
    }

    private static double Sigmoid(double x) => 1.0 / (1.0 + Math.Exp(-x));
}
