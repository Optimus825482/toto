using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Core.Services;

/// <summary>
/// Backtest service — orchestrates backtesting and persists results.
/// </summary>
public class BacktestService
{
    private readonly IBacktestRunRepository _runRepo;
    private readonly IPredictionRepository _predRepo;
    private readonly BacktestEngine _engine = new();

    public BacktestService(IBacktestRunRepository runRepo, IPredictionRepository predRepo)
    {
        _runRepo = runRepo;
        _predRepo = predRepo;
    }

    /// <summary>
    /// Run backtest for a single model and persist results.
    /// </summary>
    public async Task<BacktestRun> RunAsync(
        IPredictionModel model,
        string modelId,
        int startWeek,
        int endWeek,
        IReadOnlyList<Match> trainingData,
        IReadOnlyList<Match> testMatches,
        Dictionary<string, object>? parameters = null)
    {
        var result = await _engine.RunAsync(model, modelId, trainingData, testMatches, parameters);

        // Persist to DB
        var dbEntity = new Core.Models.BacktestRun
        {
            ModelId = 0, // will be resolved from PredictionModel table
            Season = result.Season,
            StartWeek = startWeek,
            EndWeek = endWeek,
            TotalMatches = result.TotalMatches,
            Accuracy = (decimal)result.Accuracy,
            RpsScore = (decimal)result.RpsScore,
            BrierScore = (decimal)result.BrierScore,
            LogLoss = (decimal?)null,
            RoiPercent = (decimal?)null,
            CalibrationError = (decimal?)null,
            DurationSeconds = null,
        };

        try { await _runRepo.AddAsync(dbEntity); }
        catch { /* DB unavailable — non-critical */ }

        return result;
    }

    /// <summary>
    /// Compare multiple models on the same dataset.
    /// </summary>
    public async Task<IReadOnlyList<ModelComparisonResult>> CompareModelsAsync(
        IReadOnlyList<IPredictionModel> models,
        IReadOnlyList<Match> trainingData,
        IReadOnlyList<Match> testMatches)
    {
        return await _engine.CompareModelsAsync(models, trainingData, testMatches);
    }
}
