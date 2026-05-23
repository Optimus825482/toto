using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;
using Sportoto.Prediction;

namespace Sportoto.App.ViewModels;

public partial class BacktestViewModel : ObservableObject
{
    private readonly IPredictionEngine _predictionEngine;
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRepository _teamRepo;
    private readonly IScraperService _scraper;

    [ObservableProperty] private string _statusText = "Geçmiş bir hafta seçip backtest başlatın";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasResults;

    // Hafta seçimi
    [ObservableProperty] private ObservableCollection<WeekOption> _availableWeeks = new();
    [ObservableProperty] private WeekOption? _selectedWeek;

    // Maç listesi
    [ObservableProperty] private ObservableCollection<BacktestMatchItem> _weekMatches = new();

    // Sonuçlar
    [ObservableProperty] private string _accuracy = "-";
    [ObservableProperty] private string _rpsScore = "-";
    [ObservableProperty] private string _brierScore = "-";
    [ObservableProperty] private string _totalMatches = "-";
    [ObservableProperty] private string _weeklyDetail = "";

    // Model karşılaştırma
    [ObservableProperty] private ObservableCollection<ModelResultItem> _modelResults = new();
    [ObservableProperty] private ObservableCollection<BacktestMatchItem> _matchResults = new();

    public BacktestViewModel(IPredictionEngine engine, IMatchRepository matchRepo, 
        ITeamRepository teamRepo, IScraperService scraper)
    {
        _predictionEngine = engine; _matchRepo = matchRepo;
        _teamRepo = teamRepo; _scraper = scraper;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            AvailableWeeks.Clear();

            var allMatches = await _matchRepo.GetAllAsync();
            var weeks = allMatches.Where(m => m.HasResult).Select(m => m.Week).Distinct().OrderByDescending(w => w);

            foreach (var w in weeks)
            {
                var count = allMatches.Count(m => m.Week == w && m.HasResult);
                AvailableWeeks.Add(new WeekOption { WeekNumber = w, Label = $"Hafta {w} ({count} maç)" });
            }

            StatusText = AvailableWeeks.Count > 0 
                ? $"{AvailableWeeks.Count} hafta veri var. Backtest için bir hafta seçin."
                : "Backtest için önce geçmiş maç verisi gerekli.";
        }
        catch (Exception ex) { StatusText = $"Hata: {ex.Message}"; }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task FetchAndBacktestAsync()
    {
        if (SelectedWeek == null) return;
        var week = SelectedWeek.WeekNumber;

        IsLoading = true;
        HasResults = false;
        WeekMatches.Clear();
        ModelResults.Clear();
        MatchResults.Clear();
        StatusText = $"Hafta {week} için backtest çalışıyor...";

        try
        {
            // Önce DB'de bu haftanın maçları var mı kontrol et
            var dbMatches = (await _matchRepo.GetByWeekAsync(week, "2025-2026")).ToList();
            var playedMatches = dbMatches.Where(m => m.HasResult).OrderBy(m => m.MatchOrder).ToList();

            // DB'de yoksa API'den çek
            if (playedMatches.Count == 0)
            {
                StatusText = $"Hafta {week} API'den çekiliyor...";
                var historicResults = await _scraper.FetchHistoricResultsAsync(week, "2025-2026");
                
                if (historicResults.Count == 0)
                {
                    StatusText = $"⚠️ Hafta {week} için sonuç bulunamadı.";
                    return;
                }

                // Sonuçları DB'ye ve listeye ekle
                var teams = (await _teamRepo.GetAllAsync()).ToDictionary(t => t.Name, t => t.Id);
                var teamNameToId = new Dictionary<string, int>(teams);

                foreach (var hr in historicResults)
                {
                    if (!teamNameToId.ContainsKey(hr.HomeTeam))
                    {
                        var t = new Sportoto.Core.Models.Team { Name = hr.HomeTeam, ShortName = hr.HomeTeam[..Math.Min(4, hr.HomeTeam.Length)].ToUpper() };
                        teamNameToId[hr.HomeTeam] = await _teamRepo.AddAsync(t);
                    }
                    if (!teamNameToId.ContainsKey(hr.AwayTeam))
                    {
                        var t = new Sportoto.Core.Models.Team { Name = hr.AwayTeam, ShortName = hr.AwayTeam[..Math.Min(4, hr.AwayTeam.Length)].ToUpper() };
                        teamNameToId[hr.AwayTeam] = await _teamRepo.AddAsync(t);
                    }

                    if (!dbMatches.Any(m => m.MatchOrder == hr.MatchOrder))
                    {
                        var m = new Sportoto.Core.Models.Match
                        {
                            Week = week, Season = "2025-2026", MatchOrder = hr.MatchOrder,
                            HomeTeamId = teamNameToId[hr.HomeTeam], AwayTeamId = teamNameToId[hr.AwayTeam],
                            HomeScore = hr.HomeScore, AwayScore = hr.AwayScore,
                            Result = hr.Result, Status = "played", MatchDate = hr.MatchDate, ListNumber = 1,
                        };
                        await _matchRepo.AddAsync(m);
                        dbMatches.Add(m);
                    }
                }
                playedMatches = dbMatches.Where(m => m.HasResult).OrderBy(m => m.MatchOrder).ToList();
            }

            if (playedMatches.Count == 0) { StatusText = "Bu hafta oynanmış maç yok."; return; }

            // Maç listesini göster
            foreach (var m in playedMatches)
            {
                WeekMatches.Add(new BacktestMatchItem
                {
                    Display = $"{m.MatchOrder}. {m.HomeScore}-{m.AwayScore}",
                    ActualResult = m.Result switch { "1" => "MS1", "0" => "MS0", _ => "MS2" },
                    HomeTeamId = m.HomeTeamId, AwayTeamId = m.AwayTeamId,
                });
            }

            // Walk-forward backtest: her model için
            var modelNames = _predictionEngine.GetAllModels()
                .Where(m => m.ModelType != "Kelly" && m.ModelType != "Markowitz" && m.ModelType != "Ensemble");
            
            int modelIdx = 0;
            foreach (var baseModel in modelNames)
            {
                int correct = 0;
                var preds = new List<(double, double, double, string)>();
                var matchResults = new List<string>();

                for (int i = 0; i < playedMatches.Count; i++)
                {
                    var match = playedMatches[i];
                    var historicalOnly = playedMatches.Take(i).ToList();

                    var model = CreateFreshModel(baseModel.ModelType);
                    if (model == null) continue;

                    await model.TrainAsync(historicalOnly);
                    var result = await model.PredictAsync(new MatchPredictionInput { Match = match });

                    var isCorrect = result.PredictedResult == match.Result;
                    if (isCorrect) correct++;
                    preds.Add((result.ProbHome, result.ProbDraw, result.ProbAway, match.Result ?? "0"));

                    if (modelIdx == 0) // her model için değil, sadece ilk modelin sonuçlarını göster
                        matchResults.Add(isCorrect ? "✅" : "❌");
                }

                var rps = Sportoto.Prediction.Validation.ValidationMetrics.AverageRps(preds);
                ModelResults.Add(new ModelResultItem
                {
                    ModelName = baseModel.DisplayName,
                    Accuracy = $"%{(double)correct / playedMatches.Count * 100:F0}",
                    Rps = $"{rps:F4}",
                    Correct = $"{correct}/{playedMatches.Count}",
                });

                modelIdx++;
                StatusText = $"Karşılaştırılıyor: {modelIdx} model...";
            }

            // Update match results with predictions from first model
            for (int i = 0; i < playedMatches.Count && i < MatchResults.Count; i++)
            {
                MatchResults.Add(new BacktestMatchItem
                {
                    Display = $"{playedMatches[i].MatchOrder}. {playedMatches[i].HomeScore}-{playedMatches[i].AwayScore}",
                    ActualResult = playedMatches[i].Result switch { "1" => "MS1", "0" => "MS0", _ => "MS2" },
                });
            }

            HasResults = true;
            StatusText = $"✅ Hafta {week} — {playedMatches.Count} maç, {ModelResults.Count} model karşılaştırıldı";
        }
        catch (Exception ex) { StatusText = $"Hata: {ex.Message}"; }
        finally { IsLoading = false; }
    }

    private IPredictionModel? CreateFreshModel(string type) => type switch
    {
        "Poisson" => new Sportoto.Prediction.Models.PoissonModel(),
        "DixonColes" => new Sportoto.Prediction.Models.DixonColesModel(),
        "Elo" => new Sportoto.Prediction.Models.EloModel(),
        "Glicko" => new Sportoto.Prediction.Models.Glicko2Model(),
        "Bivariate" => new Sportoto.Prediction.Models.BivariatePoissonModel(),
        "ZIP" => new Sportoto.Prediction.Models.ZeroInflatedPoissonModel(),
        "NegBinom" => new Sportoto.Prediction.Models.NegativeBinomialModel(),
        "Skellam" => new Sportoto.Prediction.Models.SkellamModel(),
        "BradleyTerry" => new Sportoto.Prediction.Models.BradleyTerryDavidsonModel(),
        "Veto" => new Sportoto.Prediction.Models.VetoModel(),
        "PageRank" => new Sportoto.Prediction.Models.PageRankModel(),
        "DIBP" => new Sportoto.Prediction.Models.DiagonalInflatedBivariatePoissonModel(),
        "ZISM" => new Sportoto.Prediction.Models.ZeroInflatedSkellamModel(),
        "TrueSkill" => new Sportoto.Prediction.Models.TrueSkillModel(),
        "PiRatings" => new Sportoto.Prediction.Models.PiRatingsModel(),
        "Berrar" => new Sportoto.Prediction.Models.BerrarRatingModel(),
        "MonteCarlo" => new Sportoto.Prediction.Models.MonteCarloSimulation(),
        "LogisticRegression" => new Sportoto.Prediction.Models.LogisticRegressionModel(),
        "DynamicState" => new Sportoto.Prediction.Models.DynamicStateModel(),
        "HybridBayes" => new Sportoto.Prediction.Models.HybridBayesianModel(),
        "WeibullCopula" => new Sportoto.Prediction.Models.WeibullCopulaModel(),
        "GapRating" => new Sportoto.Prediction.Models.GapRatingModel(),
        "ExpectedGoals" => new Sportoto.Prediction.Models.ExpectedGoalsModel(),
        _ => null
    };
}

public partial class WeekOption : ObservableObject
{
    [ObservableProperty] private int _weekNumber;
    [ObservableProperty] private string _label = "";
    public override string ToString() => Label;
}

public partial class BacktestMatchItem : ObservableObject
{
    [ObservableProperty] private string _display = "";
    [ObservableProperty] private string _actualResult = "";
    public int HomeTeamId, AwayTeamId;
}

public partial class ModelResultItem : ObservableObject
{
    [ObservableProperty] private string _modelName = "";
    [ObservableProperty] private string _accuracy = "-";
    [ObservableProperty] private string _rps = "-";
    [ObservableProperty] private string _correct = "-";
}
