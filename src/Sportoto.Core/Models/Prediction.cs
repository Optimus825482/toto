using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// The predicted probabilities and expected goals for a single match by a specific model.
/// </summary>
public class Prediction
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int MatchId { get; set; }

    [ForeignKey(nameof(MatchId))]
    public Match? Match { get; set; }

    public int ModelId { get; set; }

    [ForeignKey(nameof(ModelId))]
    public PredictionModel? Model { get; set; }

    /// <summary>Probability of home win (P1).</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal ProbHome { get; set; }

    /// <summary>Probability of draw (P0).</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal ProbDraw { get; set; }

    /// <summary>Probability of away win (P2).</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal ProbAway { get; set; }

    /// <summary>Predicted result with highest probability.</summary>
    [MaxLength(1)]
    public string PredictedResult { get; set; } = string.Empty;

    /// <summary>Confidence score for the prediction.</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal Confidence { get; set; }

    /// <summary>Expected goals for home team.</summary>
    [Column(TypeName = "decimal(5,3)")]
    public decimal HomeExpectedGoals { get; set; }

    /// <summary>Expected goals for away team.</summary>
    [Column(TypeName = "decimal(5,3)")]
    public decimal AwayExpectedGoals { get; set; }

    /// <summary>Whether this prediction was correct.</summary>
    public bool? WasCorrect { get; set; }

    /// <summary>Home expected goals under 2.5 / over 2.5 split.</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal? ProbOver25 { get; set; }

    [Column(TypeName = "decimal(5,4)")]
    public decimal? ProbUnder25 { get; set; }

    /// <summary>Both teams to score probability.</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal? ProbBtts { get; set; }

    /// <summary>Exact score probabilities as JSON.</summary>
    [Column(TypeName = "jsonb")]
    public string? ScoreMatrix { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
