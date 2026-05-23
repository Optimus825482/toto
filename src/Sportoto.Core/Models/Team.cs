using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// Represents a football team participating in the league.
/// </summary>
public class Team
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(10)]
    public string ShortName { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Country { get; set; } = string.Empty;

    [MaxLength(50)]
    public string League { get; set; } = string.Empty;

    /// <summary>Fotmob internal team ID for scraping.</summary>
    public int? FotmobTeamId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
