using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Independent Double Poisson Model (Maher, 1982).
/// Models each team's goals as independent Poisson distributions based on
/// attack/defense strength parameters.
/// </summary>
public class PoissonModel : IPredictionModel
{
    public string ModelType => "Poisson";
    public string DisplayName => "Bağımsız Çift Poisson";

    private readonly Dictionary<string, TeamStrength> _strengths = new();
    private double _leagueAverageGoals = 2.5;

    /// <summary>Attack/defense strength parameters for a team.</summary>
    public record TeamStrength(
        double Attack,   // attacking strength relative to league average
        double Defense,  // defensive strength relative to league average
        double HomeAdvantage = 1.1  // home advantage multiplier
    );

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        if (historicalMatches.Count == 0) return Task.CompletedTask;

        // Calculate league average goals per match
        var playedMatches = historicalMatches.Where(m => m.HasResult).ToList();
        if (playedMatches.Count == 0) return Task.CompletedTask;

        var totalGoals = playedMatches.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        _leagueAverageGoals = (double)totalGoals / playedMatches.Count / 2; // per team per match

        // Calculate team strengths
        var teamStats = new Dictionary<int, (int Matches, int GoalsFor, int GoalsAgainst)>();
        foreach (var match in playedMatches)
        {
            // Home team
            if (!teamStats.ContainsKey(match.HomeTeamId))
                teamStats[match.HomeTeamId] = (0, 0, 0);
            var ht = teamStats[match.HomeTeamId];
            teamStats[match.HomeTeamId] = (ht.Matches + 1, ht.GoalsFor + (match.HomeScore ?? 0), ht.GoalsAgainst + (match.AwayScore ?? 0));

            // Away team
            if (!teamStats.ContainsKey(match.AwayTeamId))
                teamStats[match.AwayTeamId] = (0, 0, 0);
            var at = teamStats[match.AwayTeamId];
            teamStats[match.AwayTeamId] = (at.Matches + 1, at.GoalsFor + (match.AwayScore ?? 0), at.GoalsAgainst + (match.HomeScore ?? 0));
        }

        foreach (var (teamId, stats) in teamStats)
        {
            if (stats.Matches == 0) continue;
            var avgGoalsFor = (double)stats.GoalsFor / stats.Matches;
            var avgGoalsAgainst = (double)stats.GoalsAgainst / stats.Matches;

            _strengths[teamId.ToString()] = new TeamStrength(
                Attack: _leagueAverageGoals > 0 ? avgGoalsFor / _leagueAverageGoals : 1.0,
                Defense: _leagueAverageGoals > 0 ? avgGoalsAgainst / _leagueAverageGoals : 1.0
            );
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeStrength = GetStrength(input.Match.HomeTeamId);
        var awayStrength = GetStrength(input.Match.AwayTeamId);

        // Expected goals: λ = league_avg × attack × defense_opponent × home_advantage
        var lambdaHome = _leagueAverageGoals
                         * homeStrength.Attack
                         * awayStrength.Defense
                         * homeStrength.HomeAdvantage;
        
        var lambdaAway = _leagueAverageGoals
                         * awayStrength.Attack
                         * homeStrength.Defense;  // opponent's defense for away team

        // Clamp to reasonable values
        lambdaHome = Math.Clamp(lambdaHome, 0.1, 6.0);
        lambdaAway = Math.Clamp(lambdaAway, 0.1, 6.0);

        // Build score matrix
        var matrix = MathUtils.BuildScoreMatrix(lambdaHome, lambdaAway);
        var (pHome, pDraw, pAway) = MathUtils.OutcomeProbsFromMatrix(matrix);

        // Normalize
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Over/Under 2.5
        var probUnder25 = 0.0;
        var probOver25 = 0.0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var a))
            {
                if (h + a <= 2) probUnder25 += prob;
                else probOver25 += prob;
            }
        }

        // BTTS
        var probBtts = 0.0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var a))
            {
                if (h > 0 && a > 0) probBtts += prob;
            }
        }

        var predictedResult = pHome >= pDraw && pHome >= pAway ? "1"
                            : pAway >= pDraw && pAway >= pHome ? "2"
                            : "0";

        return Task.FromResult(new PredictionResult
        {
            ProbHome = pHome,
            ProbDraw = pDraw,
            ProbAway = pAway,
            HomeExpectedGoals = Math.Round(lambdaHome, 3),
            AwayExpectedGoals = Math.Round(lambdaAway, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
        });
    }

    private TeamStrength GetStrength(int teamId)
    {
        return _strengths.TryGetValue(teamId.ToString(), out var s)
            ? s
            : new TeamStrength(1.0, 1.0);
    }
}