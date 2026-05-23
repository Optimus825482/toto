using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;
using Sportoto.Core.Services;
using Sportoto.App.Services;

namespace Sportoto.App.ViewModels;

public partial class CouponViewModel : ObservableObject
{
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRepository _teamRepo;
    private readonly Sportoto.App.Services.PredictionPipeline _pipeline;

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private string _couponLabel = "";
    [ObservableProperty] private string _costInfo = "";
    [ObservableProperty] private int _misli = 1;
    [ObservableProperty] private int _bankoCount = 5;
    [ObservableProperty] private int _strategyIndex;

    public CouponMatchItem[] Matches { get; private set; } = Array.Empty<CouponMatchItem>();

    [ObservableProperty]
    private ObservableCollection<CouponMatchResultItem> _couponMatches = new();

    [ObservableProperty]
    private ObservableCollection<ColumnResultItem> _columnResults = new();

    private List<Match> _rawMatches = new();

    public CouponViewModel(IMatchRepository matchRepo, ITeamRepository teamRepo, Sportoto.App.Services.PredictionPipeline pipeline)
    {
        _matchRepo = matchRepo;
        _teamRepo = teamRepo;
        _pipeline = pipeline;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            StatusText = "Maçlar yükleniyor...";

            var allMatches = await _matchRepo.GetAllAsync();
            var teams = (await _teamRepo.GetAllAsync()).ToDictionary(t => t.Id);
            var latestWeek = allMatches.Any() ? allMatches.Max(m => m.Week) : 0;
            _rawMatches = allMatches
                .Where(m => m.Week == latestWeek)
                .OrderBy(m => m.MatchDate ?? DateTime.MaxValue)
                .ThenBy(m => m.MatchOrder)
                .ToList();

            if (_rawMatches.Count == 0)
            {
                StatusText = "⚠️ Bu hafta maç yok";
                Matches = Array.Empty<CouponMatchItem>();
                return;
            }

            // DB'den önbelleklenmiş tahminleri oku
            StatusText = "📊 Tahminler DB'den okunuyor...";
            IReadOnlyList<CachedPrediction> cachedPreds;
            try
            {
                cachedPreds = await _pipeline.GetEnsemblePredictionsAsync(latestWeek, "2025-2026");
            }
            catch
            {
                cachedPreds = Array.Empty<CachedPrediction>();
            }

            var predDict = cachedPreds.ToDictionary(p => p.MatchId);

            var matchItems = new List<CouponMatchItem>();
            foreach (var m in _rawMatches)
            {
                var hName = teams.GetValueOrDefault(m.HomeTeamId)?.Name ?? "?";
                var aName = teams.GetValueOrDefault(m.AwayTeamId)?.Name ?? "?";

                var item = new CouponMatchItem
                {
                    Display = $"{m.MatchOrder}. {hName} - {aName}",
                    MatchOrder = m.MatchOrder,
                    HomeTeamName = hName,
                    AwayTeamName = aName,
                    HomeTeamId = m.HomeTeamId,
                    AwayTeamId = m.AwayTeamId,
                };

                if (predDict.TryGetValue(m.Id, out var cached))
                {
                    // DB'den gelen gerçek tahmin
                    item.ProbHome = cached.ProbHome;
                    item.ProbDraw = cached.ProbDraw;
                    item.ProbAway = cached.ProbAway;
                    item.PredictedResult = cached.PredictedResult;
                    item.Confidence = cached.Confidence;
                    item.HasPredictions = true;
                    item.SelectedOutcomes = new List<string> { cached.PredictedResult };
                }

                matchItems.Add(item);
            }

            Matches = matchItems.ToArray();

            int predCount = Matches.Count(m => m.HasPredictions);
            StatusText = predCount > 0
                ? $"H{latestWeek} · {Matches.Length} maç · {predCount} tahminli (DB)"
                : $"H{latestWeek} · {Matches.Length} maç · önce '📥 Güncelle' yapın";
        }
        catch (Exception ex)
        {
            StatusText = $"Hata: {ex.Message}";
            Matches = Array.Empty<CouponMatchItem>();
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task GenerateCouponAsync()
    {
        if (Matches.Length == 0) return Task.CompletedTask;
        IsLoading = true;

        try
        {
            var predictions = Matches.Select(m => new MatchPrediction
            {
                MatchOrder = m.MatchOrder,
                HomeTeamName = m.HomeTeamName,
                AwayTeamName = m.AwayTeamName,
                ProbHome = m.ProbHome,
                ProbDraw = m.ProbDraw,
                ProbAway = m.ProbAway,
                PredictedResult = m.PredictedResult,
                Confidence = m.Confidence,
                HomeTeamId = m.HomeTeamId,
                AwayTeamId = m.AwayTeamId,
            }).ToList();

            SportotoCoupon coupon = StrategyIndex switch
            {
                1 => CouponGenerator.GenerateSystemCoupon(predictions, BankoCount, Misli),
                2 => BuildManualCoupon(predictions),
                _ => CouponGenerator.AutoGenerate(predictions, Misli),
            };

            DisplayCoupon(coupon);
            StatusText = "✅ Kupon oluşturuldu";
        }
        catch (Exception ex)
        {
            StatusText = $"❌ Hata: {ex.Message}";
        }
        finally { IsLoading = false; }
        return Task.CompletedTask;
    }

    private SportotoCoupon BuildManualCoupon(List<MatchPrediction> predictions)
    {
        var selections = new Dictionary<string, List<string>>();
        foreach (var m in Matches)
        {
            if (m.SelectedOutcomes.Count > 0)
                selections[m.MatchOrder.ToString()] = m.SelectedOutcomes.ToList();
        }
        return selections.Count > 0
            ? CouponGenerator.FromColumnSelections(predictions, selections, "A", Misli)
            : CouponGenerator.AutoGenerate(predictions, Misli);
    }

    [RelayCommand]
    private Task GenerateSystemCouponAsync()
    {
        StrategyIndex = 1;
        return GenerateCouponAsync();
    }

    [RelayCommand]
    private Task GenerateAutoCouponAsync()
    {
        StrategyIndex = 0;
        return GenerateCouponAsync();
    }

    [RelayCommand]
    private void ToggleOutcome1(CouponMatchItem? item)
    {
        if (item == null) return;
        ToggleOutcomeItem(item, "1");
    }

    [RelayCommand]
    private void ToggleOutcome0(CouponMatchItem? item)
    {
        if (item == null) return;
        ToggleOutcomeItem(item, "0");
    }

    [RelayCommand]
    private void ToggleOutcome2(CouponMatchItem? item)
    {
        if (item == null) return;
        ToggleOutcomeItem(item, "2");
    }

    private void ToggleOutcomeItem(CouponMatchItem item, string outcome)
    {
        if (item.SelectedOutcomes.Contains(outcome))
        {
            if (item.SelectedOutcomes.Count > 1)
                item.SelectedOutcomes.Remove(outcome);
        }
        else
        {
            item.SelectedOutcomes.Add(outcome);
            item.SelectedOutcomes.Sort();
        }

        item.Select1 = item.SelectedOutcomes.Contains("1");
        item.Select0 = item.SelectedOutcomes.Contains("0");
        item.Select2 = item.SelectedOutcomes.Contains("2");
        item.RefreshSelection();
    }

    private void DisplayCoupon(SportotoCoupon coupon)
    {
        CouponLabel = coupon.Label;

        ColumnResults.Clear();
        foreach (var col in coupon.Columns)
        {
            ColumnResults.Add(new ColumnResultItem
            {
                Label = col.Label,
                Info = col.Info,
                IsCancelled = col.IsCancelled,
                Cost = col.Cost,
                ColumnCount = col.ColumnCount,
            });
        }

        var activeCols = coupon.Columns.Where(c => !c.IsCancelled).ToList();
        CostInfo = activeCols.Count > 0
            ? $"Toplam: {activeCols.Sum(c => c.ColumnCount)} kolon × {coupon.Misli} misli = {coupon.TotalCouponCost:C0}"
            : "Tüm kolonlar iptal!";

        CouponMatches.Clear();
        foreach (var m in coupon.MatchDetails)
        {
            CouponMatches.Add(new CouponMatchResultItem
            {
                Display = $"{m.MatchOrder:D2}. {m.HomeTeamName} - {m.AwayTeamName}",
                SelectionA = m.SelectionA,
                SelectionB = m.SelectionB,
                SelectionC = m.SelectionC,
                SelectionD = m.SelectionD,
                Confidence = m.Confidence,
                ConfidenceLabel = m.ConfidenceLabel,
                IsBanko = m.IsBanko,
                League = m.League,
            });
        }

        HasResult = true;
    }
}

#region View Model Classes

public partial class CouponMatchItem : ObservableObject
{
    [ObservableProperty] private string _display = "";
    public string HomeTeamName { get; set; } = "";
    public string AwayTeamName { get; set; } = "";
    public int MatchOrder { get; set; }
    public int HomeTeamId { get; set; }
    public int AwayTeamId { get; set; }

    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    [ObservableProperty] private string _predictedResult = "1";
    [ObservableProperty] private double _confidence;
    public bool HasPredictions { get; set; }

    [ObservableProperty] private bool _select1 = true;
    [ObservableProperty] private bool _select0;
    [ObservableProperty] private bool _select2;
    public List<string> SelectedOutcomes { get; set; } = new();

    public string ConfidenceDisplay => HasPredictions
        ? Confidence switch { >= 0.70 => "🔥 Yüksek", >= 0.50 => "⚡ Orta", _ => "⚠️ Düşük" }
        : "📊 Tahmin yok";

    public string ProbInfo => HasPredictions
        ? $"MS1:{ProbHome*100:F0}% | MS0:{ProbDraw*100:F0}% | MS2:{ProbAway*100:F0}%"
        : "Varsayılan";

    public string DisplaySelection => string.Join("", SelectedOutcomes.OrderBy(x => x));

    public void RefreshSelection()
    {
        OnPropertyChanged(nameof(DisplaySelection));
        OnPropertyChanged(nameof(ConfidenceDisplay));
        OnPropertyChanged(nameof(ProbInfo));
    }
}

public partial class CouponMatchResultItem : ObservableObject
{
    [ObservableProperty] private string _display = "";
    public string SelectionA { get; set; } = "-";
    public string SelectionB { get; set; } = "-";
    public string SelectionC { get; set; } = "-";
    public string SelectionD { get; set; } = "-";
    public double Confidence { get; set; }
    public string ConfidenceLabel { get; set; } = "";
    public bool IsBanko { get; set; }
    public string League { get; set; } = "";

    public string Tag => IsBanko ? "🔒 B" : "🎲 S";
    public string TagColor => IsBanko ? "#3fb950" : "#d29922";
}

public partial class ColumnResultItem : ObservableObject
{
    [ObservableProperty] private string _label = "A";
    [ObservableProperty] private string _info = "";
    public bool IsCancelled { get; set; }
    public decimal Cost { get; set; }
    public long ColumnCount { get; set; }

    public string DisplayLabel => IsCancelled ? $"{Label} ❌ İPTAL" : $"{Label} ✅ AKTİF";
    public string LabelColor => IsCancelled ? "#f85149" : "#3fb950";
}

#endregion
