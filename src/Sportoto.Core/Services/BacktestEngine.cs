using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Core.Services;

/// <summary>
/// Backtest engine — evaluates prediction models against historical match data.
/// Simulates the model as if the matches hadn't been played yet.
/// </summary>
public class BacktestEngine
{
    public BacktestEngine()
    {
    }

    /// <summary>
    /// Run a full backtest for a single model across a week range.
    /// </summary>
    public async Task<BacktestRun> RunAsync(
        IPredictionModel model,
        string modelId,
        IReadOnlyList<Match> trainingData,
        IReadOnlyList<Match> testMatches,
        Dictionary<string, object>? parameters = null)
    {
        // Train the model on historical data (matches before test period)
        await model.TrainAsync(trainingData);

        var weeklyResults = new List<WeeklyBacktestResult>();
        var matchResults = new List<(Match Match, PredictionResult Prediction)>();
        int totalCorrect = 0;

        // Predict each test match
        foreach (var match in testMatches)
        {
            var input = new MatchPredictionInput { Match = match };
            var prediction = await model.PredictAsync(input);
            matchResults.Add((match, prediction));

            if (prediction.PredictedResult == match.Result)
                totalCorrect++;
        }

        // Calculate aggregate metrics
        var totalMatches = testMatches.Count;
        var accuracy = totalMatches > 0 ? (double)totalCorrect / totalMatches : 0;

        var rpsList = matchResults
            .Where(m => m.Match.Result != null)
            .Select(m => ComputeRps(
                m.Prediction.ProbHome, m.Prediction.ProbDraw, m.Prediction.ProbAway, m.Match.Result!))
            .ToList();

        var avgRps = rpsList.Count > 0 ? rpsList.Average() : 1.0;

        var brierList = matchResults
            .Where(m => m.Match.Result != null)
            .Select(m => ComputeBrier(
                m.Prediction.ProbHome, m.Prediction.ProbDraw, m.Prediction.ProbAway, m.Match.Result!))
            .ToList();

        var avgBrier = brierList.Count > 0 ? brierList.Average() : 1.0;

        // Group by week
        foreach (var weekGroup in testMatches.GroupBy(m => m.Week).OrderBy(g => g.Key))
        {
            var weekMatches = weekGroup.ToList();
            var weekCorrect = weekMatches.Count(m =>
                matchResults.First(r => r.Match.Id == m.Id).Prediction.PredictedResult == m.Result);

            var weekRps = weekMatches
                .Where(m => m.Result != null)
                .Select(m => ComputeRps(
                    matchResults.First(r => r.Match.Id == m.Id).Prediction.ProbHome,
                    matchResults.First(r => r.Match.Id == m.Id).Prediction.ProbDraw,
                    matchResults.First(r => r.Match.Id == m.Id).Prediction.ProbAway,
                    m.Result!))
                .DefaultIfEmpty(0).Average();

            weeklyResults.Add(new WeeklyBacktestResult
            {
                Week = weekGroup.Key,
                TotalMatches = weekMatches.Count,
                CorrectPredictions = weekCorrect,
                WeeklyAccuracy = weekMatches.Count > 0 ? (double)weekCorrect / weekMatches.Count : 0,
                WeeklyRps = weekRps,
            });
        }

        return new BacktestRun
        {
            ModelName = model.DisplayName,
            Season = testMatches.FirstOrDefault()?.Season ?? "unknown",
            TotalMatches = totalMatches,
            Accuracy = Math.Round(accuracy, 4),
            RpsScore = Math.Round(avgRps, 5),
            BrierScore = Math.Round(avgBrier, 5),
            CorrectCount = totalCorrect,
            WeeklyResults = weeklyResults,
            MatchResults = matchResults
                .Where(m => m.Match.Result != null)
                .Select(m => new BacktestMatchResult
                {
                    MatchId = m.Match.Id,
                    Week = m.Match.Week,
                    HomeTeamId = m.Match.HomeTeamId,
                    AwayTeamId = m.Match.AwayTeamId,
                    HomeScore = m.Match.HomeScore ?? 0,
                    AwayScore = m.Match.AwayScore ?? 0,
                    ActualResult = m.Match.Result ?? "",
                    PredictedResult = m.Prediction.PredictedResult,
                    ProbHome = m.Prediction.ProbHome,
                    ProbDraw = m.Prediction.ProbDraw,
                    ProbAway = m.Prediction.ProbAway,
                    Confidence = m.Prediction.Confidence,
                    Correct = m.Prediction.PredictedResult == m.Match.Result,
                }).ToList(),
        };
    }

    /// <summary>
    /// Compare multiple models on the same dataset.
    /// </summary>
    public async Task<IReadOnlyList<ModelComparisonResult>> CompareModelsAsync(
        IReadOnlyList<IPredictionModel> models,
        IReadOnlyList<Match> trainingData,
        IReadOnlyList<Match> testMatches)
    {
        var results = new List<ModelComparisonResult>();

        foreach (var model in models)
        {
            var run = await RunAsync(model, model.ModelType, trainingData, testMatches);
            results.Add(new ModelComparisonResult
            {
                ModelName = model.DisplayName,
                ModelType = model.ModelType,
                Accuracy = run.Accuracy,
                RpsScore = run.RpsScore,
                BrierScore = run.BrierScore,
                CorrectCount = run.CorrectCount,
                TotalCount = run.TotalMatches,
            });
        }

        // Sort by RPS (lower is better)
        return results.OrderBy(r => r.RpsScore).ToList();
    }

    #region Inline Metrics

    /// <summary>Compute RPS (Ranked Probability Score). 0=perfect, 1=worst.</summary>
    internal static double ComputeRps(double pHome, double pDraw, double pAway, string actualResult)
    {
        double[] obs;
        switch (actualResult)
        {
            case "1": obs = new double[] { 1.0, 0.0, 0.0 }; break;
            case "0": obs = new double[] { 0.0, 1.0, 0.0 }; break;
            case "2": obs = new double[] { 0.0, 0.0, 1.0 }; break;
            default: obs = new double[] { 1.0 / 3, 1.0 / 3, 1.0 / 3 }; break;
        }

        double[] predCum = new double[] { pHome, pHome + pDraw, 1.0 };
        double[] obsCum = new double[] { obs[0], obs[0] + obs[1], 1.0 };

        double sumSq = 0;
        for (int i = 0; i < 3; i++)
        {
            var d = predCum[i] - obsCum[i];
            sumSq += d * d;
        }
        return sumSq / 2.0;
    }

    /// <summary>Compute Brier Score. 0=perfect, 2=worst.</summary>
    internal static double ComputeBrier(double pHome, double pDraw, double pAway, string actualResult)
    {
        double[] obs;
        switch (actualResult)
        {
            case "1": obs = new double[] { 1.0, 0.0, 0.0 }; break;
            case "0": obs = new double[] { 0.0, 1.0, 0.0 }; break;
            case "2": obs = new double[] { 0.0, 0.0, 1.0 }; break;
            default: obs = new double[] { 1.0 / 3, 1.0 / 3, 1.0 / 3 }; break;
        }

        var pred = new double[] { pHome, pDraw, pAway };
        double sum = 0;
        for (int i = 0; i < 3; i++)
            sum += (pred[i] - obs[i]) * (pred[i] - obs[i]);

        return sum / 3.0;
    }

    #endregion
}

/// <summary>Extended backtest run result with weekly breakdowns.</summary>
public class BacktestRun
{
    public string ModelName { get; set; } = string.Empty;
    public string Season { get; set; } = string.Empty;
    public int TotalMatches { get; set; }
    public double Accuracy { get; set; }
    public double RpsScore { get; set; }
    public double BrierScore { get; set; }
    public int CorrectCount { get; set; }
    public List<WeeklyBacktestResult> WeeklyResults { get; set; } = new();
    public List<BacktestMatchResult> MatchResults { get; set; } = new();
}

/// <summary>Per-match backtest result.</summary>
public class BacktestMatchResult
{
    public int MatchId { get; set; }
    public int Week { get; set; }
    public int HomeTeamId { get; set; }
    public int AwayTeamId { get; set; }
    public int HomeScore { get; set; }
    public int AwayScore { get; set; }
    public string ActualResult { get; set; } = string.Empty;
    public string PredictedResult { get; set; } = string.Empty;
    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    public double Confidence { get; set; }
    public bool Correct { get; set; }
}

/// <summary>Model comparison result, sorted by RPS.</summary>
public class ModelComparisonResult
{
    public string ModelName { get; set; } = string.Empty;
    public string ModelType { get; set; } = string.Empty;
    public double Accuracy { get; set; }
    public double RpsScore { get; set; }
    public double BrierScore { get; set; }
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }

    public string Summary =>
        $"{ModelName,-20} Doğruluk: {Accuracy:P2}  RPS: {RpsScore:F4}  Brier: {BrierScore:F4}  ({CorrectCount}/{TotalCount})";
}
