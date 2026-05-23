using Sportoto.Core.Models;

namespace Sportoto.Core.Interfaces;

/// <summary>
/// Scraping service interface — fetches match data from external sources.
/// </summary>
public interface IScraperService
{
    /// <summary>Fetch the Sportoto match list for a given week (0 = latest).</summary>
    Task<IReadOnlyList<SportotoMatchItem>> FetchSportotoListAsync(int week);

    /// <summary>Get current/latest week number from Sportoto.</summary>
    Task<int> GetCurrentWeekNumberAsync();

    /// <summary>Fetch match details and statistics from Fotmob.</summary>
    Task<FotmobMatchData?> FetchFotmobMatchDataAsync(int fotmobMatchId);

    /// <summary>Fetch all matches for a given league/season/week from Fotmob.</summary>
    Task<IReadOnlyList<FotmobMatchData>> FetchFotmobWeekAsync(int leagueId, string season, int week);

    /// <summary>Fetch historical match results from Sportoto.</summary>
    Task<IReadOnlyList<HistoricResult>> FetchHistoricResultsAsync(int week, string season);
}

/// <summary>A single match item from Sportoto's list.</summary>
public class SportotoMatchItem
{
    public string HomeTeam { get; set; } = string.Empty;
    public string AwayTeam { get; set; } = string.Empty;
    public int MatchOrder { get; set; }
    public DateTime? MatchDate { get; set; }
    public int? ExternalMatchId { get; set; }
    public int WeekNumber { get; set; }
}

/// <summary>Raw match data from Fotmob scraping.</summary>
public class FotmobMatchData
{
    public int FotmobMatchId { get; set; }
    public string HomeTeam { get; set; } = string.Empty;
    public string AwayTeam { get; set; } = string.Empty;
    public int? HomeScore { get; set; }
    public int? AwayScore { get; set; }
    public DateTime? MatchDate { get; set; }
    public string? LeagueName { get; set; }
    public int? LeagueId { get; set; }
    public string? Status { get; set; }
}

/// <summary>Historic result from Sportoto website.</summary>
public class HistoricResult
{
    public int Week { get; set; }
    public int MatchOrder { get; set; }
    public string HomeTeam { get; set; } = string.Empty;
    public string AwayTeam { get; set; } = string.Empty;
    public int HomeScore { get; set; }
    public int AwayScore { get; set; }
    public string Result { get; set; } = string.Empty; // 1, 2, or 0
    public DateTime? MatchDate { get; set; }
}
