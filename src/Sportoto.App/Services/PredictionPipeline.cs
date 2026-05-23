using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.App.Services;

/// <summary>
/// Otomatik tahmin hesaplama pipeline'ı.
/// Maç listesi güncellendiğinde tüm modelleri çalıştırır, sonuçları DB'ye yazar.
/// </summary>
public class PredictionPipeline
{
    private readonly Sportoto.Prediction.IPredictionEngine _engine;
    private readonly IPredictionRepository _predRepo;
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRepository _teamRepo;

    public PredictionPipeline(
        Sportoto.Prediction.IPredictionEngine engine,
        IPredictionRepository predRepo,
        IMatchRepository matchRepo,
        ITeamRepository teamRepo)
    {
        _engine = engine;
        _predRepo = predRepo;
        _matchRepo = matchRepo;
        _teamRepo = teamRepo;
    }

    /// <summary>
    /// Belirli bir haftanın tüm maçları için tüm modellerin tahminlerini hesapla ve DB'ye kaydet.
    /// Oynanmış maçlar atlanır.
    /// </summary>
    /// <returns>Hesaplanan toplam tahmin sayısı.</returns>
    public async Task<int> ComputeAndSaveAsync(int week, string season, Action<string>? progress = null)
    {
        var matches = await _matchRepo.GetByWeekAsync(week, season);
        var unplayed = matches.Where(m => m.Status != "played").ToList();

        if (unplayed.Count == 0)
        {
            progress?.Invoke($"H{week}: oynanmamış maç yok");
            return 0;
        }

        var teams = (await _teamRepo.GetAllAsync()).ToDictionary(t => t.Id);
        var models = _engine.GetAllModels();
        int totalSaved = 0;

        progress?.Invoke($"🔮 H{week}: {unplayed.Count} maç × {models.Count} model hesaplanıyor...");

        foreach (var match in unplayed)
        {
            var homeTeam = teams.GetValueOrDefault(match.HomeTeamId);
            var awayTeam = teams.GetValueOrDefault(match.AwayTeamId);

            var input = new MatchPredictionInput
            {
                Match = match,
                HomeTeam = homeTeam ?? new Team { Name = "?" },
                AwayTeam = awayTeam ?? new Team { Name = "?" },
            };

            foreach (var model in models)
            {
                try
                {
                    var result = await model.PredictAsync(input);

                    await _predRepo.AddAsync(new Sportoto.Core.Models.Prediction
                    {
                        MatchId = match.Id,
                        ModelId = 0,
                        ProbHome = (decimal)result.ProbHome,
                        ProbDraw = (decimal)result.ProbDraw,
                        ProbAway = (decimal)result.ProbAway,
                        PredictedResult = result.PredictedResult,
                        Confidence = (decimal)result.Confidence,
                        HomeExpectedGoals = (decimal)result.HomeExpectedGoals,
                        AwayExpectedGoals = (decimal)result.AwayExpectedGoals,
                        ProbOver25 = result.ProbOver25.HasValue ? (decimal)result.ProbOver25.Value : null,
                        ProbUnder25 = result.ProbUnder25.HasValue ? (decimal)result.ProbUnder25.Value : null,
                        ProbBtts = result.ProbBtts.HasValue ? (decimal)result.ProbBtts.Value : null,
                        ScoreMatrix = result.ScoreMatrix != null
                            ? System.Text.Json.JsonSerializer.Serialize(result.ScoreMatrix)
                            : null,
                        CreatedAt = DateTime.UtcNow,
                    });

                    totalSaved++;
                }
                catch
                {
                    // Model hatası → bu modeli atla
                }
            }
        }

        progress?.Invoke($"✅ H{week}: {totalSaved} tahmin kaydedildi");
        return totalSaved;
    }

    /// <summary>
    /// Haftanın ensemble (toplu) tahminlerini DB'den okur.
    /// </summary>
    public async Task<IReadOnlyList<CachedPrediction>> GetEnsemblePredictionsAsync(int week, string season)
    {
        var allPredictions = await _predRepo.GetByWeekAsync(week, season);
        var matches = await _matchRepo.GetByWeekAsync(week, season);
        var teams = (await _teamRepo.GetAllAsync()).ToDictionary(t => t.Id);

        // Tüm modellerin ortalamasını al (ensemble)
        var groupedByMatch = allPredictions.GroupBy(p => p.MatchId);
        var results = new List<CachedPrediction>();

        foreach (var group in groupedByMatch)
        {
            var preds = group.ToList();
            if (preds.Count == 0) continue;

            var match = matches.FirstOrDefault(m => m.Id == group.Key);
            if (match == null) continue;

            var ht = teams.GetValueOrDefault(match.HomeTeamId);
            var at = teams.GetValueOrDefault(match.AwayTeamId);

            results.Add(new CachedPrediction
            {
                MatchId = match.Id,
                MatchOrder = match.MatchOrder,
                HomeTeamName = ht?.Name ?? "?",
                AwayTeamName = at?.Name ?? "?",
                ProbHome = (double)preds.Average(p => p.ProbHome),
                ProbDraw = (double)preds.Average(p => p.ProbDraw),
                ProbAway = (double)preds.Average(p => p.ProbAway),
                PredictedResult = GetMajorityResult(preds),
                Confidence = (double)preds.Average(p => p.Confidence),
                HomeExpectedGoals = (double)preds.Average(p => p.HomeExpectedGoals),
                AwayExpectedGoals = (double)preds.Average(p => p.AwayExpectedGoals),
            });
        }

        return results.OrderBy(r => r.MatchOrder).ToList();
    }

    private static string GetMajorityResult(List<Sportoto.Core.Models.Prediction> predictions)
    {
        return predictions
            .GroupBy(p => p.PredictedResult)
            .OrderByDescending(g => g.Count())
            .First().Key;
    }
}

/// <summary>DB'den okunan önbelleklenmiş tahmin sonucu.</summary>
public class CachedPrediction
{
    public int MatchId { get; set; }
    public int MatchOrder { get; set; }
    public string HomeTeamName { get; set; } = "";
    public string AwayTeamName { get; set; } = "";
    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    public string PredictedResult { get; set; } = "1";
    public double Confidence { get; set; }
    public double HomeExpectedGoals { get; set; }
    public double AwayExpectedGoals { get; set; }
}
