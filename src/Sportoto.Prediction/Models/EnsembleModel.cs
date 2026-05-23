using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Ensemble Model — combines multiple prediction models with
/// configurable weights to produce a single aggregated prediction.
/// </summary>
public class EnsembleModel : IPredictionModel
{
    public string ModelType => "Ensemble";
    public string DisplayName => "Ensemble (Toplu Tahmin)";

    private readonly List<(IPredictionModel Model, double Weight)> _models = new();

    public EnsembleModel(IEnumerable<IPredictionModel> models)
    {
        var modelList = models.ToList();
        if (modelList.Count == 0)
            throw new ArgumentException("Ensemble requires at least one model.");

        var equalWeight = 1.0 / modelList.Count;
        _models = modelList.Select(m => (m, equalWeight)).ToList();
    }

    /// <summary>Set custom weights for each model. Must match model count.</summary>
    public void SetWeights(IReadOnlyList<double> weights)
    {
        if (weights.Count != _models.Count)
            throw new ArgumentException($"Expected {_models.Count} weights, got {weights.Count}.");

        var sum = weights.Sum();
        if (sum <= 0) throw new ArgumentException("Weights must sum to > 0.");

        for (int i = 0; i < _models.Count; i++)
            _models[i] = (_models[i].Model, weights[i] / sum);
    }

    /// <summary>Calculate weights dynamically based on each model's prior RPS.</summary>
    public void SetWeightsByPerformance(IReadOnlyDictionary<string, double> modelRpsScores)
    {
        if (modelRpsScores.Count == 0) return;

        // Lower RPS → better → higher weight (inverse weighting)
        var weights = new List<double>();
        foreach (var (model, _) in _models)
        {
            var rps = modelRpsScores.GetValueOrDefault(model.ModelType, 0.5);
            weights.Add(Math.Max(0.01, 1.0 - rps)); // Better RPS (lower) → higher weight
        }

        SetWeights(weights);
    }

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {

        // Train all sub-models
        var tasks = _models.Select(m => m.Model.TrainAsync(historicalMatches));
        Task.WhenAll(tasks).Wait();

        return Task.CompletedTask;
    }

    public async Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var results = new List<(PredictionResult Result, double Weight)>();
        var failedCount = 0;

        foreach (var (model, weight) in _models)
        {
            try
            {
                var result = await model.PredictAsync(input);
                results.Add((result, weight));
            }
            catch
            {
                failedCount++;
            }
        }

        if (results.Count == 0)
            throw new InvalidOperationException("All sub-models failed to produce a prediction.");

        // Re-normalize weights for successful models
        var totalWeight = results.Sum(r => r.Weight);
        if (totalWeight <= 0) totalWeight = 1;

        // Weighted average
        var pHome = results.Sum(r => r.Result.ProbHome * r.Weight) / totalWeight;
        var pDraw = results.Sum(r => r.Result.ProbDraw * r.Weight) / totalWeight;
        var pAway = results.Sum(r => r.Result.ProbAway * r.Weight) / totalWeight;
        var homeXg = results.Sum(r => r.Result.HomeExpectedGoals * r.Weight) / totalWeight;
        var awayXg = results.Sum(r => r.Result.AwayExpectedGoals * r.Weight) / totalWeight;

        // Normalize probabilities
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Aggregate Over/Under, BTTS
        var probOver25 = results.Sum(r => (r.Result.ProbOver25 ?? 0) * r.Weight) / totalWeight;
        var probUnder25 = results.Sum(r => (r.Result.ProbUnder25 ?? 0) * r.Weight) / totalWeight;
        var probBtts = results.Sum(r => (r.Result.ProbBtts ?? 0) * r.Weight) / totalWeight;

        var predictedResult = pHome >= pDraw && pHome >= pAway ? "1"
                            : pAway >= pDraw && pAway >= pHome ? "2" : "0";

        // Build ensemble-specific metrics
        var modelContributions = new Dictionary<string, double>();
        foreach (var (r, w) in results)
            modelContributions[r.ModelType] = Math.Round(w / totalWeight * 100, 1);

        return new PredictionResult
        {
            ProbHome = Math.Round(pHome, 4),
            ProbDraw = Math.Round(pDraw, 4),
            ProbAway = Math.Round(pAway, 4),
            HomeExpectedGoals = Math.Round(homeXg, 3),
            AwayExpectedGoals = Math.Round(awayXg, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["models_contributing"] = results.Count,
                ["models_failed"] = failedCount,
                ["ensemble_stddev"] = CalculateStdDev(results.Select(r => r.Result.ProbHome).ToList()),
            }
        };
    }

    private static double CalculateStdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2) return 0;
        var avg = values.Average();
        var sumSq = values.Sum(v => (v - avg) * (v - avg));
        return Math.Sqrt(sumSq / (values.Count - 1));
    }
}