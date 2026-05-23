using Microsoft.Extensions.DependencyInjection;
using Sportoto.Core.Interfaces;
using Sportoto.Prediction.Models;

namespace Sportoto.Prediction;

/// <summary>
/// Extension methods for registering Sportoto.Prediction services in DI.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddSportotoPrediction(this IServiceCollection services)
    {
        // Register individual models as singletons
        services.AddSingleton<IPredictionModel, PoissonModel>();
        services.AddSingleton<IPredictionModel, DixonColesModel>();
        services.AddSingleton<IPredictionModel, EloModel>();
        services.AddSingleton<IPredictionModel, Glicko2Model>();
        services.AddSingleton<IPredictionModel, BivariatePoissonModel>();
        services.AddSingleton<IPredictionModel, ZeroInflatedPoissonModel>();
        services.AddSingleton<IPredictionModel, NegativeBinomialModel>();
        services.AddSingleton<IPredictionModel, SkellamModel>();
        services.AddSingleton<IPredictionModel, BradleyTerryDavidsonModel>();
        services.AddSingleton<IPredictionModel, VetoModel>();
        services.AddSingleton<IPredictionModel, PageRankModel>();
        services.AddSingleton<IPredictionModel, DiagonalInflatedBivariatePoissonModel>();
        services.AddSingleton<IPredictionModel, ZeroInflatedSkellamModel>();
        services.AddSingleton<IPredictionModel, TrueSkillModel>();
        services.AddSingleton<IPredictionModel, PiRatingsModel>();
        services.AddSingleton<IPredictionModel, BerrarRatingModel>();
        services.AddSingleton<IPredictionModel, MonteCarloSimulation>();
        services.AddSingleton<IPredictionModel, LogisticRegressionModel>();
        services.AddSingleton<IPredictionModel, DynamicStateModel>();
        services.AddSingleton<IPredictionModel, HybridBayesianModel>();
        services.AddSingleton<IPredictionModel, WeibullCopulaModel>();
        services.AddSingleton<IPredictionModel, GapRatingModel>();
        services.AddSingleton<IPredictionModel, ExpectedGoalsModel>();

        // Register ensemble model (wraps all registered models)
        services.AddSingleton<EnsembleModel>(sp =>
        {
            var models = sp.GetServices<IPredictionModel>().ToList();
            return new EnsembleModel(models);
        });

        // Register prediction engine
        services.AddSingleton<IPredictionEngine, PredictionEngine>();

        return services;
    }
}

/// <summary>
/// Prediction engine interface — orchestrates all prediction models.
/// </summary>
public interface IPredictionEngine
{
    /// <summary>Get all registered models.</summary>
    IReadOnlyList<IPredictionModel> GetAllModels();

    /// <summary>Get a specific model by type.</summary>
    IPredictionModel? GetModel(string modelType);

    /// <summary>Predict using all models and return results.</summary>
    Task<IReadOnlyList<PredictionResult>> PredictAllAsync(MatchPredictionInput input);

    /// <summary>Predict using a specific model.</summary>
    Task<PredictionResult> PredictAsync(string modelType, MatchPredictionInput input);

    /// <summary>Train all models with historical data.</summary>
    Task TrainAllAsync(IReadOnlyList<Core.Models.Match> historicalMatches);
}

/// <summary>
/// Central prediction engine that orchestrates all models.
/// </summary>
public class PredictionEngine : IPredictionEngine
{
    private readonly List<IPredictionModel> _models;
    private readonly EnsembleModel _ensemble;

    public PredictionEngine(
        IEnumerable<IPredictionModel> models,
        EnsembleModel ensemble)
    {
        _models = models.ToList();
        _ensemble = ensemble;
    }

    public IReadOnlyList<IPredictionModel> GetAllModels() => _models.AsReadOnly();

    public IPredictionModel? GetModel(string modelType) =>
        _models.FirstOrDefault(m =>
            m.ModelType.Equals(modelType, StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<PredictionResult>> PredictAllAsync(MatchPredictionInput input)
    {
        var results = new List<PredictionResult>();

        foreach (var model in _models)
        {
            try
            {
                results.Add(await model.PredictAsync(input));
            }
            catch
            {
                // Log but continue
            }
        }

        // Always add ensemble
        try
        {
            results.Add(await _ensemble.PredictAsync(input));
        }
        catch { }

        return results;
    }

    public async Task<PredictionResult> PredictAsync(string modelType, MatchPredictionInput input)
    {
        if (modelType.Equals("Ensemble", StringComparison.OrdinalIgnoreCase))
            return await _ensemble.PredictAsync(input);

        var model = GetModel(modelType)
            ?? throw new ArgumentException($"Unknown model type: {modelType}");

        return await model.PredictAsync(input);
    }

    public async Task TrainAllAsync(IReadOnlyList<Core.Models.Match> historicalMatches)
    {
        var tasks = _models.Select(m => m.TrainAsync(historicalMatches));
        await Task.WhenAll(tasks);
        await _ensemble.TrainAsync(historicalMatches);
    }
}
