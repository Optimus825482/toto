using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Elo Rating System adapted for football.
/// Each team has a rating that updates after every match.
/// Expected score based on rating difference, K-factor controls volatility.
/// </summary>
public class EloModel : IPredictionModel
{
    public string ModelType => "Elo";
    public string DisplayName => "Elo Rating";

    // Default parameters
    private const double DefaultK = 32.0;       // K-factor for rating updates
    private const double InitialRating = 1500.0;
    private const double HomeAdvantage = 100.0;  // Elo points for home advantage

    private readonly Dictionary<int, double> _ratings = new();

    /// <summary>Cached training data for dynamic K tuning.</summary>
    private int _totalMatches;
    private double _avgGoalDiff;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {

        // Initialize ratings
        var teamIds = historicalMatches
            .SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId })
            .Distinct();

        foreach (var id in teamIds)
        {
            if (!_ratings.ContainsKey(id))
                _ratings[id] = InitialRating;
        }

        // Process matches chronologically
        var played = historicalMatches
            .Where(m => m.HasResult && m.MatchDate.HasValue)
            .OrderBy(m => m.MatchDate)
            .ToList();

        foreach (var match in played)
        {
            UpdateRatings(match, match.HomeScore ?? 0, match.AwayScore ?? 0);
        }

        _totalMatches = played.Count;
        if (played.Count > 0)
        {
            _avgGoalDiff = played.Average(m => Math.Abs((m.HomeScore ?? 0) - (m.AwayScore ?? 0)));
        }

        return Task.CompletedTask;
    }

    private void UpdateRatings(Match match, int homeGoals, int awayGoals)
    {
        double homeRating = _ratings.GetValueOrDefault(match.HomeTeamId, InitialRating);
        double awayRating = _ratings.GetValueOrDefault(match.AwayTeamId, InitialRating);

        // Expected scores
        double expectedHome = ExpectedScore(homeRating + HomeAdvantage, awayRating);
        double expectedAway = 1.0 - expectedHome;

        // Actual scores (1 for win, 0.5 for draw, 0 for loss)
        double actualHome = homeGoals > awayGoals ? 1.0 : homeGoals == awayGoals ? 0.5 : 0.0;
        double actualAway = awayGoals > homeGoals ? 1.0 : awayGoals == homeGoals ? 0.5 : 0.0;

        // Goal difference weighting for K-factor
        var goalDiff = Math.Abs(homeGoals - awayGoals);
        var goalWeight = 1.0 + Math.Log(goalDiff + 1) / Math.Log(2.5); // MoV multiplier

        // Apply margin-of-victory multiplier
        var k = DefaultK * goalWeight;

        // Update ratings
        _ratings[match.HomeTeamId] = homeRating + k * (actualHome - expectedHome);
        _ratings[match.AwayTeamId] = awayRating + k * (actualAway - expectedAway);

        // Mean-reversion to prevent rating drift
        _ratings[match.HomeTeamId] = (_ratings[match.HomeTeamId] + InitialRating) / 2 * 0.01 + _ratings[match.HomeTeamId] * 0.99;
        _ratings[match.AwayTeamId] = (_ratings[match.AwayTeamId] + InitialRating) / 2 * 0.01 + _ratings[match.AwayTeamId] * 0.99;
    }

    /// <summary>Expected score given two ratings (logistic distribution).</summary>
    private static double ExpectedScore(double ratingA, double ratingB)
    {
        return 1.0 / (1.0 + Math.Pow(10, (ratingB - ratingA) / 400.0));
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeRating = _ratings.GetValueOrDefault(input.Match.HomeTeamId, InitialRating) + HomeAdvantage;
        var awayRating = _ratings.GetValueOrDefault(input.Match.AwayTeamId, InitialRating);

        // Expected goals based on Elo difference
        var eloDiff = homeRating - awayRating;

        // Map Elo difference to expected goals
        // Elo diff of 0 → ~1.25 expected goals each (league avg/2)
        // Elo diff of 200 → ~1.75 vs 0.75 expected goals
        var expectedHomeGoals = Math.Clamp(1.25 + eloDiff / 200.0, 0.2, 4.0);
        var expectedAwayGoals = Math.Clamp(1.25 - eloDiff / 200.0, 0.2, 4.0);

        // Build score matrix from Poisson with these lambdas
        var matrix = MathUtils.BuildScoreMatrix(expectedHomeGoals, expectedAwayGoals);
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
            HomeExpectedGoals = Math.Round(expectedHomeGoals, 3),
            AwayExpectedGoals = Math.Round(expectedAwayGoals, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["home_elo"] = Math.Round(homeRating - HomeAdvantage, 1),
                ["away_elo"] = Math.Round(awayRating, 1),
                ["elo_diff"] = Math.Round(eloDiff, 1),
            }
        });
    }

    public double GetRating(int teamId) =>
        _ratings.GetValueOrDefault(teamId, InitialRating);
}