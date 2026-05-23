using System.Text.Json;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Data.Services;

/// <summary>
/// Sportoto.gov.tr REST API scraper — official JSON endpoints.
/// </summary>
public class ScraperService : IScraperService
{
    private readonly HttpClient _http;
    private readonly Dictionary<int, int> _weekIdCache = new();
    private int _cachedWeekNumber;

    public ScraperService()
    {
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Add("User-Agent", "Sportoto/1.0");
        _http.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task<int> GetCurrentWeekNumberAsync()
    {
        if (_cachedWeekNumber > 0) return _cachedWeekNumber;
        try
        {
            var json = await _http.GetStringAsync(
                "https://webapi.sportoto.gov.tr/api/GameRound?year=2025%2F2026&isPublished=true");
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("object", out var rounds)) return 0;
            int max = 0;
            foreach (var r in rounds.EnumerateArray())
            {
                var name = GetString(r, "name") ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(name, @"(\d+)\.");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var w)) max = Math.Max(max, w);
            }
            _cachedWeekNumber = max;
            return max;
        }
        catch { return 0; }
    }

    public async Task<IReadOnlyList<SportotoMatchItem>> FetchSportotoListAsync(int week)
    {
        var results = new List<SportotoMatchItem>();
        try
        {
            if (week <= 0) week = await GetCurrentWeekNumberAsync();
            if (week <= 0) return results;

            var gameRoundId = await FindGameRoundIdAsync(week);
            if (gameRoundId == null) return results;

            var json = await _http.GetStringAsync(
                $"https://webapi.sportoto.gov.tr/api/GameMatch/GetGameMatches/?gameRoundId={gameRoundId}");
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("object", out var matches)) return results;

            int order = 1;
            foreach (var item in matches.EnumerateArray())
            {
                if (!item.TryGetProperty("match", out var m)) continue;

                var home = GetNestedString(m, "homeTeam", "name");
                var away = GetNestedString(m, "awayTeam", "name");
                if (string.IsNullOrEmpty(home) || string.IsNullOrEmpty(away)) continue;

                var dateStr = GetString(m, "date");
                DateTime? matchDate = null;
                if (DateTime.TryParse(dateStr, out var dt)) matchDate = dt;

                var extId = m.TryGetProperty("externalMatchId", out var eid) && eid.TryGetInt32(out var idVal)
                    ? (int?)idVal : null;

                results.Add(new SportotoMatchItem
                {
                    HomeTeam = home.Trim(),
                    AwayTeam = away.Trim(),
                    MatchOrder = order++,
                    MatchDate = matchDate,
                    ExternalMatchId = extId,
                    WeekNumber = week,
                });
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"API error: {ex.Message}"); }
        return results;
    }

    public async Task<IReadOnlyList<HistoricResult>> FetchHistoricResultsAsync(int week, string season)
    {
        var results = new List<HistoricResult>();
        try
        {
            var gameRoundId = await FindGameRoundIdAsync(week);
            if (gameRoundId == null) return results;
            var json = await _http.GetStringAsync(
                $"https://webapi.sportoto.gov.tr/api/GameMatch/GetGameMatches/?gameRoundId={gameRoundId}");
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("object", out var matches)) return results;
            int order = 1;
            foreach (var item in matches.EnumerateArray())
            {
                if (!item.TryGetProperty("match", out var m)) continue;

                // Score can be null (not played), a string, or a JSON object {"homeRegular": N, "awayRegular": M, ...}
                int? homeScore = null, awayScore = null;
                string? result = null;

                if (m.TryGetProperty("score", out var se) && se.ValueKind != JsonValueKind.Null)
                {
                    if (se.ValueKind == JsonValueKind.Object)
                    {
                        // New API format: score is an object
                        if (se.TryGetProperty("homeRegular", out var hsEl) && hsEl.ValueKind == JsonValueKind.Number)
                            homeScore = hsEl.GetInt32();
                        if (se.TryGetProperty("awayRegular", out var asEl) && asEl.ValueKind == JsonValueKind.Number)
                            awayScore = asEl.GetInt32();
                    }
                    else if (se.ValueKind == JsonValueKind.String)
                    {
                        var scoreStr = se.GetString();
                        if (!string.IsNullOrEmpty(scoreStr))
                        {
                            var parts = scoreStr.Split('-');
                            if (parts.Length == 2
                                && int.TryParse(parts[0].Trim(), out var hs2)
                                && int.TryParse(parts[1].Trim(), out var as2))
                            {
                                homeScore = hs2;
                                awayScore = as2;
                            }
                        }
                    }
                }

                // Also check fullTimeWin for result determination
                if (m.TryGetProperty("fullTimeWin", out var ftwEl) && ftwEl.ValueKind == JsonValueKind.Number)
                {
                    var ftw = ftwEl.GetInt32();
                    result = ftw switch { 1 => "1", 0 => "0", 2 => "2", _ => null };
                }

                if (homeScore.HasValue && awayScore.HasValue)
                {
                    result ??= homeScore > awayScore ? "1" : homeScore == awayScore ? "0" : "2";
                    results.Add(new HistoricResult
                    {
                        Week = week, MatchOrder = order++,
                        HomeTeam = (GetNestedString(m, "homeTeam", "name") ?? "?").Trim(),
                        AwayTeam = (GetNestedString(m, "awayTeam", "name") ?? "?").Trim(),
                        HomeScore = homeScore.Value, AwayScore = awayScore.Value,
                        Result = result,
                        MatchDate = DateTime.TryParse(GetString(m, "date"), out var dt) ? dt : null,
                    });
                }
            }
        }
        catch { }
        return results;
    }

    public async Task<FotmobMatchData?> FetchFotmobMatchDataAsync(int fotmobMatchId)
    {
        try
        {
            var json = await _http.GetStringAsync($"https://www.fotmob.com/api/matchDetails?matchId={fotmobMatchId}");
            using var doc = JsonDocument.Parse(json);
            return new FotmobMatchData { FotmobMatchId = fotmobMatchId };
        }
        catch { return null; }
    }

    public Task<IReadOnlyList<FotmobMatchData>> FetchFotmobWeekAsync(int l, string s, int w)
        => Task.FromResult<IReadOnlyList<FotmobMatchData>>(new List<FotmobMatchData>());

    private async Task<int?> FindGameRoundIdAsync(int week)
    {
        if (_weekIdCache.TryGetValue(week, out var cachedId)) return cachedId;
        try
        {
            var json = await _http.GetStringAsync(
                "https://webapi.sportoto.gov.tr/api/GameRound?year=2025%2F2026&isPublished=true");
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("object", out var rounds)) return null;
            foreach (var r in rounds.EnumerateArray())
            {
                var name = GetString(r, "name") ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(name, @"(\d+)\.");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var w))
                {
                    if (r.TryGetProperty("id", out var id) && id.TryGetInt32(out var val))
                        _weekIdCache[w] = val;
                }
            }
            return _weekIdCache.TryGetValue(week, out var rid) ? rid : null;
        }
        catch { }
        return null;
    }

    private static string? GetString(JsonElement e, string p)
        => e.TryGetProperty(p, out var v) ? v.GetString() : null;
    private static string? GetNestedString(JsonElement e, params string[] props)
    {
        var cur = e;
        foreach (var p in props)
        { if (!cur.TryGetProperty(p, out var n)) return null; cur = n; }
        return cur.GetString();
    }
}