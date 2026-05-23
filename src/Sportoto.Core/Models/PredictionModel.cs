using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sportoto.Core.Models;

/// <summary>
/// A registered prediction model with its configuration.
/// </summary>
public class PredictionModel
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(20)]
    public string Version { get; set; } = "1.0";

    /// <summary>Model parameters stored as JSON (e.g. ρ, ξ, γ values).</summary>
    [Column(TypeName = "jsonb")]
    public string? Parameters { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    /// <summary>Model type discriminator: Poisson, DixonColes, Elo, Glicko, Bivariate, Ensemble.</summary>
    [Required, MaxLength(30)]
    public string ModelType { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
