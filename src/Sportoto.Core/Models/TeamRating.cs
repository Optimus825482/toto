using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// Time-series team ratings (Elo / Glicko / BT) for each week.
/// </summary>
public class TeamRating
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int TeamId { get; set; }

    [ForeignKey(nameof(TeamId))]
    public Team? Team { get; set; }

    /// <summary>Rating system identifier: elo, glicko, bt, bradley_terry.</summary>
    [Required, MaxLength(20)]
    public string RatingSystem { get; set; } = string.Empty;

    [Column(TypeName = "decimal(10,3)")]
    public decimal Rating { get; set; }

    /// <summary>Rating Deviation (Glicko).</summary>
    [Column(TypeName = "decimal(10,3)")]
    public decimal? Rd { get; set; }

    /// <summary>Volatility (Glicko-2).</summary>
    [Column(TypeName = "decimal(10,6)")]
    public decimal? Volatility { get; set; }

    public int Week { get; set; }

    [Required, MaxLength(20)]
    public string Season { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
