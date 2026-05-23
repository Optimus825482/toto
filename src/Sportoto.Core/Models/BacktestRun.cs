using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// A backtest run — evaluates model performance on historical data.
/// </summary>
public class BacktestRun
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int ModelId { get; set; }

    [ForeignKey(nameof(ModelId))]
    public PredictionModel? Model { get; set; }

    [Required, MaxLength(20)]
    public string Season { get; set; } = string.Empty;

    public int StartWeek { get; set; }
    public int EndWeek { get; set; }

    /// <summary>Run parameters as JSON.</summary>
    [Column(TypeName = "jsonb")]
    public string? Parameters { get; set; }

    public int TotalMatches { get; set; }

    /// <summary>Overall prediction accuracy.</summary>
    [Column(TypeName = "decimal(5,4)")]
    public decimal Accuracy { get; set; }

    /// <summary>Ranked Probability Score (lower is better).</summary>
    [Column(TypeName = "decimal(6,5)")]
    public decimal RpsScore { get; set; }

    /// <summary>Brier Score (lower is better).</summary>
    [Column(TypeName = "decimal(6,5)")]
    public decimal? BrierScore { get; set; }

    /// <summary>Return on investment percentage.</summary>
    [Column(TypeName = "decimal(7,4)")]
    public decimal? RoiPercent { get; set; }

    /// <summary>Log-loss score.</summary>
    [Column(TypeName = "decimal(8,5)")]
    public decimal? LogLoss { get; set; }

    /// <summary>Calibration error.</summary>
    [Column(TypeName = "decimal(6,5)")]
    public decimal? CalibrationError { get; set; }

    /// <summary>Duration in seconds.</summary>
    public double? DurationSeconds { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
