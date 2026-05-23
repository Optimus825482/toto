using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// GAP (Generalized Attacking Performance) Rating Model.
/// Extends Pi-Ratings by using non-rare events (shots, corners, passes)
/// instead of just goals for more stable rating estimates.
/// 
/// 4 rating channels: Ha (home attack), Hd (home defense), Aa (away attack), Ad (away defense).
/// When stat data is unavailable, falls back to goal-based estimation.
/// </summary>
public class GapRatingModel : IPredictionModel
{
    public string ModelType => "GapRating";
    public string DisplayName => "GAP Rating";

    private const double InitialRating = 0.0;
    private const double LearningRate = 0.025;
    private const double HomeAdvLambda = 0.25;

    private readonly Dictionary<int, GapRating> _ratings = new();
    private double _avgShots = 12.0;
    private double _avgCorners = 5.0;
    private bool _hasStatData;

    public record GapRating(double Ha, double Hd, double Aa, double Ad);

    /// <summary>Extended match stats (from scraper).</summary>
    public record MatchStats(
        int HomeShots, int AwayShots,
        int HomeShotsOnTarget, int AwayShotsOnTarget,
        int HomeCorners, int AwayCorners,
        double HomePossession, double AwayPossession
    );

    /// <summary>Optional stat data for enhanced training.</summary>
    private readonly Dictionary<int, MatchStats> _matchStats = new();

    /// <summary>Feed match statistics for enhanced GAP training.</summary>
    public void AddMatchStats(int matchId, MatchStats stats)
    {
        _matchStats[matchId] = stats;
        _hasStatData = true;
    }

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches
            .Where(m => m.HasResult)
            .OrderBy(m => m.MatchDate ?? DateTime.MinValue)
            .ToList();

        if (played.Count == 0) return Task.CompletedTask;

        // Estimate average stats if available
        var statsAvailable = played.Where(m => _matchStats.ContainsKey(m.Id)).ToList();
        if (statsAvailable.Count > 0)
        {
            _avgShots = statsAvailable.Average(m => (_matchStats[m.Id].HomeShots + _matchStats[m.Id].AwayShots) / 2.0);
            _avgCorners = statsAvailable.Average(m => (_matchStats[m.Id].HomeCorners + _matchStats[m.Id].AwayCorners) / 2.0);
            _hasStatData = true;
        }

        // Train ratings
        foreach (var m in played)
        {
            if (!_ratings.ContainsKey(m.HomeTeamId))
                _ratings[m.HomeTeamId] = new GapRating(0, 0, 0, 0);
            if (!_ratings.ContainsKey(m.AwayTeamId))
                _ratings[m.AwayTeamId] = new GapRating(0, 0, 0, 0);

            UpdateFromMatch(m);
        }

        return Task.CompletedTask;
    }

    private void UpdateFromMatch(Match m)
    {
        var home = _ratings[m.HomeTeamId];
        var away = _ratings[m.AwayTeamId];

        var hasStats = _matchStats.TryGetValue(m.Id, out var stats);

        // Primary update: use stats if available, otherwise goals
        double homeOffError, homeDefError, awayOffError, awayDefError;

        if (hasStats)
        {
            // Use non-rare events for more stable estimation
            var expectedHomeShots = _avgShots * Math.Exp(home.Ha - away.Ad + HomeAdvLambda);
            var expectedAwayShots = _avgShots * Math.Exp(away.Aa - home.Hd);
            var expectedHomeCorners = _avgCorners * Math.Exp(home.Ha - away.Ad);

            homeOffError = ((stats?.HomeShots ?? 0) - expectedHomeShots) / _avgShots
                         + ((stats?.HomeShotsOnTarget ?? 0) - expectedHomeShots * 0.35) / (_avgShots * 0.35);
            awayDefError = homeOffError; // mirror
            awayOffError = ((stats?.AwayShots ?? 0) - expectedAwayShots) / _avgShots;
            homeDefError = awayOffError;
            // expectedHomeCorners can be used for additional validation
            _ = expectedHomeCorners;
        }
        else
        {
            // Fallback: use goals (more noisy but always available)
            var homeGoals = m.HomeScore ?? 0;
            var awayGoals = m.AwayScore ?? 0;

            var expectedHome = Math.Exp(home.Ha - away.Ad + HomeAdvLambda);
            var expectedAway = Math.Exp(away.Aa - home.Hd);

            homeOffError = (homeGoals - expectedHome) / 3.0;
            awayDefError = homeOffError;
            awayOffError = (awayGoals - expectedAway) / 3.0;
            homeDefError = awayOffError;
        }

        // Update ratings
        var newHa = home.Ha + LearningRate * homeOffError;
        var newAdAway = away.Ad - LearningRate * awayDefError;
        var newAa = away.Aa + LearningRate * awayOffError;
        var newHd = home.Hd - LearningRate * homeDefError;

        _ratings[m.HomeTeamId] = new GapRating(newHa, newHd, home.Aa, home.Ad);
        _ratings[m.AwayTeamId] = new GapRating(away.Ha, away.Hd, newAa, newAdAway);
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = _ratings.GetValueOrDefault(input.Match.HomeTeamId, new GapRating(0, 0, 0, 0));
        var away = _ratings.GetValueOrDefault(input.Match.AwayTeamId, new GapRating(0, 0, 0, 0));

        // Expected goals from GAP ratings
        var lambdaHome = Math.Clamp(Math.Exp(home.Ha - away.Ad + HomeAdvLambda), 0.2, 5.0);
        var lambdaAway = Math.Clamp(Math.Exp(away.Aa - home.Hd), 0.2, 5.0);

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

        // GAP-specific: expected shots, corners
        var expectedHomeShots = _avgShots * Math.Exp(home.Ha - away.Ad + HomeAdvLambda);
        var expectedAwayShots = _avgShots * Math.Exp(away.Aa - home.Hd);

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
                ["gap_home_attack"] = Math.Round(home.Ha, 3),
                ["gap_home_defense"] = Math.Round(home.Hd, 3),
                ["gap_away_attack"] = Math.Round(away.Aa, 3),
                ["gap_away_defense"] = Math.Round(away.Ad, 3),
                ["expected_home_shots"] = Math.Round(expectedHomeShots, 1),
                ["expected_away_shots"] = Math.Round(expectedAwayShots, 1),
                ["has_stat_data"] = _hasStatData ? 1 : 0,
            }
        });
    }
}
