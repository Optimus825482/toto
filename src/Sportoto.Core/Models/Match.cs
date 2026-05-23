using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// A Sportoto match between two teams for a given week.
/// </summary>
public class Match
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    /// <summary>Sportoto week number (1–52).</summary>
    public int Week { get; set; }

    /// <summary>Season string, e.g. "2025-2026".</summary>
    [Required, MaxLength(20)]
    public string Season { get; set; } = string.Empty;

    /// <summary>Sportoto list number (each week has one list).</summary>
    public int ListNumber { get; set; }

    /// <summary>Position in the list (1–15).</summary>
    public int MatchOrder { get; set; }

    public int HomeTeamId { get; set; }

    [ForeignKey(nameof(HomeTeamId))]
    public Team? HomeTeam { get; set; }

    public int AwayTeamId { get; set; }

    [ForeignKey(nameof(AwayTeamId))]
    public Team? AwayTeam { get; set; }

    public DateTime? MatchDate { get; set; }

    /// <summary>Actual home goals (null if not played).</summary>
    public int? HomeScore { get; set; }

    /// <summary>Actual away goals (null if not played).</summary>
    public int? AwayScore { get; set; }

    /// <summary>Result: '1' = home win, '2' = away win, '0' = draw, null = not played.</summary>
    [MaxLength(1)]
    public string? Result { get; set; }

    /// <summary>Fotmob match ID for scraping details.</summary>
    public int? FotmobMatchId { get; set; }

    /// <summary>Match status: scheduled, played, postponed, cancelled.</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "scheduled";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Derived league identifier from Fotmob.</summary>
    public int? FotmobLeagueId { get; set; }

    /// <summary>Whether this match can be used in backtesting.</summary>
    public bool HasResult => !string.IsNullOrEmpty(Result) && HomeScore.HasValue && AwayScore.HasValue;
}
