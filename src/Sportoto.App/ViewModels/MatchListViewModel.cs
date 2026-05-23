using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sportoto.Core.Interfaces;

namespace Sportoto.App.ViewModels;

public partial class MatchListViewModel : ObservableObject
{
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRepository _teamRepo;
    private readonly IScraperService _scraper;

    [ObservableProperty] private string _weekInfo = "Yükleniyor...";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _updateButtonText = "📥 Listeyi Güncelle";
    [ObservableProperty] private ObservableCollection<MatchItem> _matches = new();

    public MatchListViewModel(IMatchRepository m, ITeamRepository t, IScraperService s)
    { _matchRepo = m; _teamRepo = t; _scraper = s; }

    [RelayCommand] private async Task LoadMatchesAsync()
    {
        try
        {
            IsLoading = true; Matches.Clear();
            var all = await _matchRepo.GetAllAsync();
            var teams = await _teamRepo.GetAllAsync();
            var d = teams.ToDictionary(t => t.Id);
            if (all.Count == 0) { WeekInfo = "Maç yok."; return; }
            var w = all.Max(m => m.Week);
            var wm = all.Where(m => m.Week == w).OrderBy(m => m.MatchDate ?? DateTime.MaxValue).ThenBy(m => m.MatchOrder).ToList();
            WeekInfo = $"🏆 H{w} — {wm.Count} maç"; UpdateButtonText = "✅ Liste Güncel";
            foreach (var m in wm)
            {
                d.TryGetValue(m.HomeTeamId, out var ht);
                d.TryGetValue(m.AwayTeamId, out var at);
                Matches.Add(new MatchItem
                {
                    Display = $"{m.MatchOrder}",
                    HomeTeam = ht?.Name ?? "?", AwayTeam = at?.Name ?? "?",
                    Score = m.HasResult ? $"{m.HomeScore}-{m.AwayScore}" : "vs",
                    Result = m.HasResult ? (m.Result == "1" ? "MS1" : m.Result == "0" ? "MS0" : "MS2") : "",
                    Date = FormatDate(m.MatchDate),
                });
            }
        }
        catch (Exception ex) { WeekInfo = $"❌ {ex.Message}"; }
        finally { IsLoading = false; }
    }

    private static string FormatDate(DateTime? dt)
    {
        if (dt == null) return "";
        var gun = dt.Value.DayOfWeek switch
        {
            DayOfWeek.Monday => "Pazartesi", DayOfWeek.Tuesday => "Salı",
            DayOfWeek.Wednesday => "Çarşamba", DayOfWeek.Thursday => "Perşembe",
            DayOfWeek.Friday => "Cuma", DayOfWeek.Saturday => "Cumartesi",
            _ => "Pazar"
        };
        return $"{gun} {dt:dd.MM.yyyy} {dt:HH:mm}";
    }

    [RelayCommand] private async Task RefreshAsync() => await LoadMatchesAsync();

    [RelayCommand] private async Task UpdateListAsync()
    {
        try
        {
            IsLoading = true;
            WeekInfo = "1/3 API...";
            var list = await _scraper.FetchSportotoListAsync(0);
            if (list.Count == 0) { WeekInfo = "⚠️ 0 maç"; return; }
            var sw = list.First().WeekNumber;

            // Delete existing matches for this week (prevents duplicates)
            var existing = await _matchRepo.GetByWeekAsync(sw, "2025-2026");
            foreach (var em in existing) await _matchRepo.DeleteAsync(em.Id);

            WeekInfo = $"2/3 {list.Count} maç...";

            var teams = await _teamRepo.GetAllAsync();
            var nameToId = teams.ToDictionary(t => t.Name, t => t.Id);
            var needInsert = new List<string>();
            foreach (var item in list)
                foreach (var tn in new[] { item.HomeTeam, item.AwayTeam })
                    if (!nameToId.ContainsKey(tn)) needInsert.Add(tn);

            foreach (var tn in needInsert.Distinct())
                await _teamRepo.AddAsync(new Sportoto.Core.Models.Team { Name = tn, ShortName = tn[..Math.Min(4, tn.Length)].ToUpper() });

            if (needInsert.Count > 0)
            {
                teams = await _teamRepo.GetAllAsync();
                nameToId = teams.ToDictionary(t => t.Name, t => t.Id);
            }

            int saved = 0;
            foreach (var item in list)
            {
                if (!nameToId.TryGetValue(item.HomeTeam, out var hid) || !nameToId.TryGetValue(item.AwayTeam, out var aid)) continue;
                await _matchRepo.AddAsync(new Sportoto.Core.Models.Match { Week = sw, Season = "2025-2026", MatchOrder = item.MatchOrder, HomeTeamId = hid, AwayTeamId = aid, MatchDate = item.MatchDate, FotmobMatchId = item.ExternalMatchId, Status = "scheduled", ListNumber = 1 });
                saved++;
            }

            WeekInfo = $"✅ {saved} maç H{sw}";
            UpdateButtonText = "✅ Liste Güncel";
            await LoadMatchesAsync();
        }
        catch (Exception ex) { WeekInfo = $"❌ {ex.Message}"; }
        finally { IsLoading = false; }
    }
}

public partial class MatchItem : ObservableObject
{
    [ObservableProperty] private string _display = "";
    [ObservableProperty] private string _homeTeam = "";
    [ObservableProperty] private string _awayTeam = "";
    [ObservableProperty] private string _score = "vs";
    [ObservableProperty] private string _result = "";
    [ObservableProperty] private string _date = "";
}
