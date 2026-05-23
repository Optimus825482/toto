using Sportoto.Core.Models;

namespace Sportoto.Core.Interfaces;

/// <summary>
/// Core prediction engine interface.
/// All models implement this to provide match outcome probabilities.
/// </summary>
public interface IPredictionModel
{
    /// <summary>Unique model type identifier.</summary>
    string ModelType { get; }

    /// <summary>Human-readable model name.</summary>
    string DisplayName { get; }

    /// <summary>Predict match outcome probabilities.</summary>
    Task<PredictionResult> PredictAsync(MatchPredictionInput input);

    /// <summary>Train or update the model with new data.</summary>
    Task TrainAsync(IReadOnlyList<Match> historicalMatches);
}

/// <summary>Input data for a single match prediction.</summary>
public class MatchPredictionInput
{
    public Match Match { get; set; } = null!;
    public Team HomeTeam { get; set; } = null!;
    public Team AwayTeam { get; set; } = null!;
    public double? HomeEloRating { get; set; }
    public double? AwayEloRating { get; set; }
    public double? HomeGlickoRating { get; set; }
    public double? AwayGlickoRating { get; set; }
    public double? HomeGlickoRd { get; set; }
    public double? AwayGlickoRd { get; set; }
    /// <summary>Historical average goals scored/conceded per match.</summary>
    public double HomeAttackStrength { get; set; } = 1.0;
    public double HomeDefenseStrength { get; set; } = 1.0;
    public double AwayAttackStrength { get; set; } = 1.0;
    public double AwayDefenseStrength { get; set; } = 1.0;
    /// <summary>League average goals per match.</summary>
    public double LeagueAverageGoals { get; set; } = 2.5;
}

/// <summary>Result from a single prediction.</summary>
public class PredictionResult
{
    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    public double HomeExpectedGoals { get; set; }
    public double AwayExpectedGoals { get; set; }
    public double Confidence { get; set; }
    public double? ProbOver25 { get; set; }
    public double? ProbUnder25 { get; set; }
    public double? ProbBtts { get; set; }
    public Dictionary<string, double>? ScoreMatrix { get; set; }
    public string PredictedResult { get; set; } = string.Empty;
    public string ModelType { get; set; } = string.Empty;
    public Dictionary<string, double>? AdditionalMetrics { get; set; }
}
