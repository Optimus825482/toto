using Sportoto.Core.Models;

namespace Sportoto.Core.Interfaces;

/// <summary>
/// Backtesting service — evaluates prediction models on historical data.
/// </summary>
public interface IBacktestService
{
    /// <summary>Run a full backtest for a given model, season, and week range.</summary>
    Task<BacktestRun> RunAsync(
        int modelId, string season, int startWeek, int endWeek,
        Dictionary<string, object>? parameters = null);

    /// <summary>Compare multiple models on the same dataset.</summary>
    Task<IReadOnlyList<BacktestComparison>> CompareModelsAsync(
        IReadOnlyList<int> modelIds, string season, int startWeek, int endWeek);

    /// <summary>Get weekly breakdown of a backtest run.</summary>
    Task<IReadOnlyList<WeeklyBacktestResult>> GetWeeklyBreakdownAsync(int backtestRunId);
}

/// <summary>Comparison result for multiple models.</summary>
public class BacktestComparison
{
    public int ModelId { get; set; }
    public string ModelName { get; set; } = string.Empty;
    public double Accuracy { get; set; }
    public double RpsScore { get; set; }
    public double BrierScore { get; set; }
    public double LogLoss { get; set; }
    public double? RoiPercent { get; set; }
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }
}

/// <summary>Weekly breakdown of backtest results.</summary>
public class WeeklyBacktestResult
{
    public int Week { get; set; }
    public int TotalMatches { get; set; }
    public int CorrectPredictions { get; set; }
    public double WeeklyAccuracy { get; set; }
    public double WeeklyRps { get; set; }
}
