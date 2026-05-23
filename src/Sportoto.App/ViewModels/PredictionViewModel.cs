using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;
using Sportoto.Prediction;
using Sportoto.App.Services;

namespace Sportoto.App.ViewModels;

public partial class PredictionViewModel : ObservableObject
{
    private readonly IPredictionEngine _engine;
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRepository _teamRepo;
    private readonly IScraperService _scraper;
    private readonly Sportoto.App.Services.PredictionPipeline _pipeline;

    [ObservableProperty] private string _statusText = "Yükleniyor...";
    [ObservableProperty] private bool _isLoading, _isAnalyzing;
    [ObservableProperty] private ObservableCollection<PredictionMatchItem> _matchList = new();
    [ObservableProperty] private ObservableCollection<PredictionCard> _predictionCards = new();
    [ObservableProperty] private PredictionCard? _ensembleCard;

    public PredictionViewModel(IPredictionEngine e, IMatchRepository m, ITeamRepository t, IScraperService s, Sportoto.App.Services.PredictionPipeline pipeline)
    { _engine = e; _matchRepo = m; _teamRepo = t; _scraper = s; _pipeline = pipeline; }

    [RelayCommand] public async Task LoadAsync()
    {
        try
        {
            IsLoading = true; MatchList.Clear();
            var all = await _matchRepo.GetAllAsync();
            var teams = (await _teamRepo.GetAllAsync()).ToDictionary(t => t.Id);

            if (all.Count == 0) { StatusText = "⚠️ Veritabanı boş"; return; }

            var w = all.Max(m => m.Week);
            var matches = all.Where(m => m.Week == w)
                             .OrderBy(m => m.MatchDate).ThenBy(m => m.MatchOrder).ToList();

            foreach (var m in matches)
            {
                teams.TryGetValue(m.HomeTeamId, out var ht);
                teams.TryGetValue(m.AwayTeamId, out var at);
                MatchList.Add(new PredictionMatchItem
                {
                    Id = m.Id,
                    HomeTeam = ht?.Name ?? "?",
                    AwayTeam = at?.Name ?? "?",
                    HomeTeamFull = ht?.Name ?? "?",
                    AwayTeamFull = at?.Name ?? "?",
                    HomeTeamId = m.HomeTeamId,
                    AwayTeamId = m.AwayTeamId,
                    Time = m.MatchDate?.ToString("HH:mm") ?? "- -",
                    DayShort = FormatDayShort(m.MatchDate),
                    DateStr = m.MatchDate?.ToString("dd.MM") ?? "",
                    Score = m.HasResult ? $"{m.HomeScore}-{m.AwayScore}" : "",
                    ResultTag = m.HasResult ? (m.Result == "1" ? "MS1" : m.Result == "0" ? "MS0" : "MS2") : "",
                    IsPlayed = m.HasResult
                });
            }

            var played = matches.Count(m => m.HasResult);
            var total = matches.Count;
            StatusText = played > 0 ? $"H{w} · {played}/{total} oynandı" : $"H{w} · {total} maç";
        }
        catch (Exception ex) { StatusText = $"❌ {ex.Message}"; }
        finally { IsLoading = false; }
    }

    [RelayCommand] private async Task UpdateFromApiAsync()
    {
        try
        {
            IsLoading = true;

            // ADIM 1: Mevcut haftanın maç listesini çek
            StatusText = "📥 Maçlar çekiliyor...";
            var list = await _scraper.FetchSportotoListAsync(0);
            if (list.Count == 0) { StatusText = "⚠️ API'den 0 maç geldi"; return; }
            var currentWeek = list.First().WeekNumber;

            // ADIM 2: Mevcut haftayı kaydet
            StatusText = $"💾 Hafta {currentWeek} kaydediliyor...";
            await SaveMatchListAsync(list, currentWeek);

            // ADIM 3: ÖNCEKİ HAFTALARI DA ÇEK VE KAYDET (skorlu maçlar için)
            int totalUpdated = 0;
            int savedWeeks = 0;
            for (int w = currentWeek - 1; w >= currentWeek - 3 && w > 0; w--)
            {
                StatusText = $"📥 Hafta {w} çekiliyor...";
                var prevList = await _scraper.FetchSportotoListAsync(w);
                if (prevList.Count > 0)
                {
                    await SaveMatchListAsync(prevList, w);
                    savedWeeks++;
                }
            }

            // ADIM 4: TÜM HAFTALARIN SKORLARINI GÜNCELLE
            StatusText = "📊 Skorlar güncelleniyor...";
            for (int w = currentWeek; w >= currentWeek - 4 && w > 0; w--)
            {
                totalUpdated += await UpdateWeekScoresAsync(w, "2025-2026");
            }

            StatusText = $"✅ H{currentWeek} +{savedWeeks} hafta · {totalUpdated} skor güncellendi";

            // ADIM 5: TAHMİN PIPELINE — tüm modelleri çalıştır, DB'ye kaydet
            StatusText = "🔮 Tahmin modelleri çalıştırılıyor...";
            try
            {
                int predCount = await _pipeline.ComputeAndSaveAsync(currentWeek, "2025-2026",
                    msg => StatusText = msg);
                StatusText = $"✅ H{currentWeek} · {totalUpdated} skor · {predCount} tahmin kaydedildi";
            }
            catch (Exception ex)
            {
                StatusText = $"✅ H{currentWeek} · tahmin hatası: {ex.Message}";
            }

            await LoadAsync();
        }
        catch (Exception ex) { StatusText = $"❌ {ex.Message}"; }
        finally { IsLoading = false; }
    }

    /// <summary>API'den gelen maç listesini DB'ye kaydeder (varsa günceller).</summary>
    private async Task SaveMatchListAsync(IReadOnlyList<SportotoMatchItem> list, int week)
    {
        var existing = await _matchRepo.GetByWeekAsync(week, "2025-2026");

        // Takım isimlerini eşle
        var teams = await _teamRepo.GetAllAsync();
        var nameToId = teams.ToDictionary(t => t.Name, t => t.Id);

        // Yeni takımları ekle
        foreach (var item in list)
            foreach (var tn in new[] { item.HomeTeam, item.AwayTeam })
                if (!nameToId.ContainsKey(tn))
                {
                    await _teamRepo.AddAsync(new Team { Name = tn, ShortName = tn[..Math.Min(4, tn.Length)].ToUpper() });
                    nameToId[tn] = (await _teamRepo.GetAllAsync()).First(t => t.Name == tn).Id;
                }

        // Mevcut maçları ID bazlı eşle
        foreach (var item in list)
        {
            if (!nameToId.TryGetValue(item.HomeTeam, out var hid) ||
                !nameToId.TryGetValue(item.AwayTeam, out var aid)) continue;

            var existingMatch = existing.FirstOrDefault(m =>
                m.HomeTeamId == hid && m.AwayTeamId == aid);

            if (existingMatch != null)
            {
                // Maç zaten var — sadece eksik alanları güncelle (skoru koru)
                if (existingMatch.MatchDate == null && item.MatchDate != null)
                {
                    existingMatch.MatchDate = item.MatchDate;
                    if (item.ExternalMatchId.HasValue)
                        existingMatch.FotmobMatchId = item.ExternalMatchId;
                    await _matchRepo.UpdateAsync(existingMatch);
                }
            }
            else
            {
                // Yeni maç — ekle
                await _matchRepo.AddAsync(new Match
                {
                    Week = week, Season = "2025-2026", MatchOrder = item.MatchOrder,
                    HomeTeamId = hid, AwayTeamId = aid, MatchDate = item.MatchDate,
                    FotmobMatchId = item.ExternalMatchId, Status = "scheduled", ListNumber = 1
                });
            }
        }
    }

    /// <summary>Belirli bir haftanın oynanmış maç skorlarını API'den çekip DB'de günceller.</summary>
    private async Task<int> UpdateWeekScoresAsync(int week, string season)
    {
        int updated = 0;
        try
        {
            var historicResults = await _scraper.FetchHistoricResultsAsync(week, season);
            if (historicResults.Count == 0) return 0;

            var currentMatches = await _matchRepo.GetByWeekAsync(week, season);
            var teams = await _teamRepo.GetAllAsync();
            var nameToId = teams.ToDictionary(t => t.Name, t => t.Id);

            foreach (var hr in historicResults)
            {
                if (!nameToId.TryGetValue(hr.HomeTeam, out var hid) ||
                    !nameToId.TryGetValue(hr.AwayTeam, out var aid)) continue;

                var match = currentMatches.FirstOrDefault(m =>
                    m.HomeTeamId == hid && m.AwayTeamId == aid &&
                    m.MatchOrder == hr.MatchOrder)
                    ?? currentMatches.FirstOrDefault(m =>
                    m.HomeTeamId == hid && m.AwayTeamId == aid);

                if (match != null && !match.HasResult)
                {
                    match.HomeScore = hr.HomeScore;
                    match.AwayScore = hr.AwayScore;
                    match.Result = hr.Result;
                    match.Status = "played";
                    await _matchRepo.UpdateAsync(match);
                    updated++;
                }
                else if (match == null)
                {
                    await _matchRepo.AddAsync(new Match
                    {
                        Week = week, Season = season, MatchOrder = hr.MatchOrder,
                        HomeTeamId = hid, AwayTeamId = aid,
                        MatchDate = hr.MatchDate,
                        HomeScore = hr.HomeScore, AwayScore = hr.AwayScore,
                        Result = hr.Result, Status = "played", ListNumber = 1
                    });
                    updated++;
                }
            }
        }
        catch { }
        return updated;
    }

    [RelayCommand] private void SelectMatch(PredictionMatchItem? item) { if (item != null) _ = AnalyzeAsync(item); }
    [RelayCommand] private void GoBack() { IsAnalyzing = false; StatusText = $"✅ {MatchList.Count} maç hazır"; }

    private static string FormatDayShort(DateTime? dt)
    {
        if (dt == null) return "";
        return dt.Value.DayOfWeek switch
        {
            DayOfWeek.Monday => "Pzt", DayOfWeek.Tuesday => "Sal",
            DayOfWeek.Wednesday => "Çar", DayOfWeek.Thursday => "Per",
            DayOfWeek.Friday => "Cum", DayOfWeek.Saturday => "Cmt",
            _ => "Paz"
        };
    }

    private async Task AnalyzeAsync(PredictionMatchItem item)
    {
        IsAnalyzing = true; IsLoading = true; PredictionCards.Clear(); EnsembleCard = null;
        StatusText = $"🔮 {item.HomeTeamFull} vs {item.AwayTeamFull}...";
        try
        {
            var input = new MatchPredictionInput { Match = new Match { HomeTeamId = item.HomeTeamId, AwayTeamId = item.AwayTeamId } };
            var cards = new List<PredictionCard>();
            foreach (var model in _engine.GetAllModels().Where(m => m.ModelType != "Ensemble"))
            {
                try
                {
                    var r = await model.PredictAsync(input);
                    cards.Add(new PredictionCard
                    {
                        ModelName = model.DisplayName,
                        Home = $"{r.ProbHome * 100:F0}%", Draw = $"{r.ProbDraw * 100:F0}%", Away = $"{r.ProbAway * 100:F0}%",
                        HomeBar = r.ProbHome * 120, DrawBar = r.ProbDraw * 120, AwayBar = r.ProbAway * 120,
                        XgHome = r.HomeExpectedGoals, XgAway = r.AwayExpectedGoals,
                        Predicted = r.PredictedResult, Confidence = r.Confidence
                    });
                }
                catch { }
            }
            if (cards.Count > 0)
            {
                var ah = cards.Average(c => c.HomeVal); var ad = cards.Average(c => c.DrawVal); var aa = cards.Average(c => c.AwayVal);
                EnsembleCard = new PredictionCard
                {
                    ModelName = $"📊 Ensemble ({cards.Count})",
                    Home = $"{ah:F0}%", Draw = $"{ad:F0}%", Away = $"{aa:F0}%",
                    HomeBar = ah * 120, DrawBar = ad * 120, AwayBar = aa * 120,
                    XgHome = cards.Average(c => c.XgHome), XgAway = cards.Average(c => c.XgAway),
                    Predicted = cards.GroupBy(c => c.Predicted).OrderByDescending(g => g.Count()).First().Key,
                    Confidence = cards.Average(c => c.Confidence)
                };
            }
            foreach (var c in cards) PredictionCards.Add(c);
            StatusText = $"✅ {item.HomeTeamFull} vs {item.AwayTeamFull} — {cards.Count} model";
        }
        catch (Exception ex) { StatusText = $"❌ {ex.Message}"; }
        finally { IsLoading = false; }
    }
}

public partial class PredictionMatchItem : ObservableObject
{
    [ObservableProperty] private int _id;
    public string HomeTeam { get; set; } = "";
    public string AwayTeam { get; set; } = "";
    public string HomeTeamFull { get; set; } = "";
    public string AwayTeamFull { get; set; } = "";
    public string Time { get; set; } = "";
    public string DayShort { get; set; } = "";
    public string DateStr { get; set; } = "";
    public string Score { get; set; } = "";
    public string ResultTag { get; set; } = "";
    public string Display => $"{HomeTeam}  vs  {AwayTeam}";
    public int HomeTeamId, AwayTeamId;
    public bool IsPlayed { get; set; }
}

public partial class PredictionCard : ObservableObject
{
    [ObservableProperty] private string _modelName = "", _home = "-", _draw = "-", _away = "-";
    [ObservableProperty] private double _homeBar, _drawBar, _awayBar, _xgHome, _xgAway, _confidence;
    [ObservableProperty] private string _predicted = "-";
    public double HomeVal => double.TryParse(Home.Replace("%", ""), out var v) ? v : 0;
    public double DrawVal => double.TryParse(Draw.Replace("%", ""), out var v) ? v : 0;
    public double AwayVal => double.TryParse(Away.Replace("%", ""), out var v) ? v : 0;
}