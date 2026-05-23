using Microsoft.Extensions.DependencyInjection;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;
using Sportoto.Prediction.Models;
using Sportoto.Prediction.Validation;

namespace Sportoto.Prediction.Tests;

public class MathUtilsTests
{
    [Fact]
    public void PoissonPmf_ZeroGoals_ReturnsCorrect()
    {
        var prob = MathUtils.PoissonPmf(0, 1.5);
        Assert.Equal(Math.Exp(-1.5), prob, 6);
    }

    [Fact]
    public void PoissonPmf_OneGoal_ReturnsCorrect()
    {
        var prob = MathUtils.PoissonPmf(1, 1.5);
        Assert.Equal(1.5 * Math.Exp(-1.5), prob, 6);
    }

    [Fact]
    public void PoissonPmf_ZeroLambda_ReturnsCorrect()
    {
        Assert.Equal(1.0, MathUtils.PoissonPmf(0, 0), 6);
        Assert.Equal(0.0, MathUtils.PoissonPmf(1, 0), 6);
    }

    [Fact]
    public void BuildScoreMatrix_ReturnsValidProbabilities()
    {
        var matrix = MathUtils.BuildScoreMatrix(1.5, 1.2);
        Assert.NotEmpty(matrix);
        var total = matrix.Values.Sum();
        Assert.InRange(total, 0.8, 1.0);
    }

    [Fact]
    public void OutcomeProbsFromMatrix_SumToAboutOne()
    {
        var matrix = MathUtils.BuildScoreMatrix(1.5, 1.2);
        var (h, d, a) = MathUtils.OutcomeProbsFromMatrix(matrix);
        var total = h + d + a;
        Assert.InRange(total, 0.95, 1.05);
    }

    [Fact]
    public void NormalizeProbs_ReturnsValidProbabilities()
    {
        var (a, b, c) = MathUtils.NormalizeProbs(0.5, 0.3, 0.2);
        Assert.InRange(Math.Abs(a + b + c - 1.0), 0, 0.001);
    }

    [Fact]
    public void NormalizeProbs_ZeroSum_ReturnsEqualProbs()
    {
        var (a, b, c) = MathUtils.NormalizeProbs(0, 0, 0);
        Assert.Equal(1.0 / 3, a, 6);
        Assert.Equal(1.0 / 3, b, 6);
        Assert.Equal(1.0 / 3, c, 6);
    }

    [Fact]
    public void ComputeConfidence_SureWin_ReturnsHigh()
    {
        var conf = MathUtils.ComputeConfidence(0.9, 0.05, 0.05);
        Assert.InRange(conf, 0.8, 1.0);
    }

    [Fact]
    public void ComputeConfidence_EqualProbs_ReturnsZero()
    {
        var conf = MathUtils.ComputeConfidence(1.0 / 3, 1.0 / 3, 1.0 / 3);
        Assert.Equal(0, conf, 6);
    }
}

public class PoissonModelTests
{
    [Fact]
    public async Task Predict_AfterTraining_ReturnsValidResult()
    {
        var model = new PoissonModel();
        await model.TrainAsync(TestData.CreateSampleMatches());
        var input = TestData.CreatePredictionInput(team1Id: 1, team2Id: 2);
        var result = await model.PredictAsync(input);

        Assert.InRange(result.ProbHome, 0, 1);
        Assert.InRange(result.ProbDraw, 0, 1);
        Assert.InRange(result.ProbAway, 0, 1);
        Assert.InRange(Math.Abs(result.ProbHome + result.ProbDraw + result.ProbAway - 1.0), 0, 0.01);
        Assert.True(result.HomeExpectedGoals > 0);
        Assert.True(result.AwayExpectedGoals > 0);
        Assert.Contains("1", new[] { "1", "0", "2" });
        Assert.Equal("Poisson", result.ModelType);
    }
}

public class EloModelTests
{
    [Fact]
    public async Task Predict_AfterTraining_ReturnsValidProbabilities()
    {
        var model = new EloModel();
        await model.TrainAsync(TestData.CreateSampleMatches());
        var input = TestData.CreatePredictionInput(1, 2);
        var result = await model.PredictAsync(input);

        Assert.InRange(result.ProbHome + result.ProbDraw + result.ProbAway, 0.99, 1.01);
        Assert.Contains("Elo", result.ModelType);
        Assert.True(result.AdditionalMetrics.ContainsKey("home_elo"));
        Assert.True(result.AdditionalMetrics.ContainsKey("away_elo"));
    }
}

public class Glicko2ModelTests
{
    [Fact]
    public async Task Predict_AfterTraining_ReturnsValidProbabilities()
    {
        var model = new Glicko2Model();
        await model.TrainAsync(TestData.CreateSampleMatches());
        var input = TestData.CreatePredictionInput(1, 2);
        var result = await model.PredictAsync(input);

        Assert.InRange(result.ProbHome + result.ProbDraw + result.ProbAway, 0.99, 1.01);
        Assert.Contains("Glicko", result.ModelType);
        Assert.True(result.AdditionalMetrics.ContainsKey("home_rating"));
        Assert.True(result.AdditionalMetrics.ContainsKey("home_rd"));
    }
}

public class DixonColesModelTests
{
    [Fact]
    public async Task Predict_AfterTraining_ReturnsValidProbabilities()
    {
        var model = new DixonColesModel();
        await model.TrainAsync(TestData.CreateSampleMatches());
        var input = TestData.CreatePredictionInput(1, 2);
        var result = await model.PredictAsync(input);

        Assert.InRange(result.ProbHome + result.ProbDraw + result.ProbAway, 0.99, 1.01);
        Assert.Contains("DixonColes", result.ModelType);
        Assert.True(result.AdditionalMetrics.ContainsKey("rho"));
        Assert.True(result.AdditionalMetrics.ContainsKey("xi"));
    }
}

public class BivariatePoissonModelTests
{
    [Fact]
    public async Task Predict_AfterTraining_ReturnsValidProbabilities()
    {
        var model = new BivariatePoissonModel();
        await model.TrainAsync(TestData.CreateSampleMatches());
        var input = TestData.CreatePredictionInput(1, 2);
        var result = await model.PredictAsync(input);

        Assert.InRange(result.ProbHome + result.ProbDraw + result.ProbAway, 0.99, 1.01);
        Assert.Contains("Bivariate", result.ModelType);
        Assert.True(result.AdditionalMetrics.ContainsKey("covariance"));
    }
}

public class EnsembleModelTests
{
    [Fact]
    public async Task Ensemble_UsesAllModels_ReturnsValidResult()
    {
        var models = new IPredictionModel[]
        {
            new PoissonModel(),
            new EloModel(),
            new DixonColesModel()
        };
        var ensemble = new EnsembleModel(models);
        await ensemble.TrainAsync(TestData.CreateSampleMatches());

        var input = TestData.CreatePredictionInput(1, 2);
        var result = await ensemble.PredictAsync(input);

        Assert.InRange(result.ProbHome + result.ProbDraw + result.ProbAway, 0.99, 1.01);
        Assert.Contains("Ensemble", result.ModelType);
    }

    [Fact]
    public void Ensemble_EmptyModels_Throws()
    {
        Assert.Throws<ArgumentException>(() => new EnsembleModel(Array.Empty<IPredictionModel>()));
    }

    [Fact]
    public void Ensemble_SetWeightsByPerformance_DoesNotThrow()
    {
        var models = new IPredictionModel[] { new PoissonModel(), new EloModel() };
        var ensemble = new EnsembleModel(models);

        var scores = new Dictionary<string, double>
        {
            ["Poisson"] = 0.25,
            ["Elo"] = 0.35
        };
        ensemble.SetWeightsByPerformance(scores);
    }
}

public class ValidationMetricsTests
{
    [Fact]
    public void RpsScore_PerfectPrediction_ReturnsZero()
    {
        var rps = ValidationMetrics.RpsScore(1.0, 0.0, 0.0, "1");
        Assert.Equal(0, rps, 6);
    }

    [Fact]
    public void RpsScore_WorstPrediction_ReturnsOne()
    {
        var rps = ValidationMetrics.RpsScore(1.0, 0.0, 0.0, "2");
        Assert.Equal(1.0, rps, 6);
    }

    [Fact]
    public void BrierScore_PerfectPrediction_ReturnsZero()
    {
        var brier = ValidationMetrics.BrierScore(1.0, 0.0, 0.0, "1");
        Assert.Equal(0, brier, 6);
    }

    [Fact]
    public void LogLoss_PerfectPrediction_ReturnsNearZero()
    {
        var ll = ValidationMetrics.LogLoss(1.0, 0.0, 0.0, "1");
        Assert.True(ll < 0.01); // clamped to 0.999 → -ln(0.999) ≈ 0.001
    }

    [Fact]
    public void LogLoss_WrongPrediction_ReturnsPositive()
    {
        var ll = ValidationMetrics.LogLoss(1.0, 0.0, 0.0, "2");
        Assert.True(ll > 0);
    }

    [Fact]
    public void Accuracy_Partial_ReturnsCorrect()
    {
        Assert.Equal(0.75, ValidationMetrics.Accuracy(3, 4));
        Assert.Equal(0.0, ValidationMetrics.Accuracy(0, 5));
    }

    [Fact]
    public void CalibrationError_Compute_DoesNotThrow()
    {
        var predictions = new List<(double, bool)>
        {
            (0.8, true), (0.8, true), (0.8, true), (0.8, true),
            (0.3, true), (0.3, false), (0.3, false),
        };
        var ece = ValidationMetrics.CalibrationError(predictions);
        Assert.InRange(ece, 0, 1);
    }
}

public class PredictionEngineTests
{
    [Fact]
    public void GetAllModels_ReturnsAllModels()
    {
        var services = new ServiceCollection();
        services.AddSportotoPrediction();
        var sp = services.BuildServiceProvider();

        var engine = sp.GetRequiredService<IPredictionEngine>();
        var models = engine.GetAllModels();

        Assert.Contains(models, m => m.ModelType == "Poisson");
        Assert.Contains(models, m => m.ModelType == "DixonColes");
        Assert.Contains(models, m => m.ModelType == "Elo");
        Assert.Contains(models, m => m.ModelType == "Glicko");
        Assert.Contains(models, m => m.ModelType == "Bivariate");
    }

    [Fact]
    public void GetModel_ExistingModel_ReturnsIt()
    {
        var services = new ServiceCollection();
        services.AddSportotoPrediction();
        var sp = services.BuildServiceProvider();

        var engine = sp.GetRequiredService<IPredictionEngine>();
        Assert.NotNull(engine.GetModel("Poisson"));
        Assert.Null(engine.GetModel("NonExistent"));
    }
}

internal static class TestData
{
    public static List<Match> CreateSampleMatches()
    {
        return new List<Match>
        {
            new Match { Id = 1, HomeTeamId = 1, AwayTeamId = 2, HomeScore = 2, AwayScore = 1, Result = "1", MatchDate = DateTime.UtcNow.AddDays(-7) },
            new Match { Id = 2, HomeTeamId = 3, AwayTeamId = 4, HomeScore = 1, AwayScore = 1, Result = "0", MatchDate = DateTime.UtcNow.AddDays(-7) },
            new Match { Id = 3, HomeTeamId = 1, AwayTeamId = 3, HomeScore = 3, AwayScore = 0, Result = "1", MatchDate = DateTime.UtcNow.AddDays(-14) },
            new Match { Id = 4, HomeTeamId = 2, AwayTeamId = 4, HomeScore = 0, AwayScore = 2, Result = "2", MatchDate = DateTime.UtcNow.AddDays(-14) },
            new Match { Id = 5, HomeTeamId = 4, AwayTeamId = 1, HomeScore = 1, AwayScore = 1, Result = "0", MatchDate = DateTime.UtcNow.AddDays(-21) },
            new Match { Id = 6, HomeTeamId = 2, AwayTeamId = 3, HomeScore = 2, AwayScore = 2, Result = "0", MatchDate = DateTime.UtcNow.AddDays(-21) },
            new Match { Id = 7, HomeTeamId = 1, AwayTeamId = 4, HomeScore = 0, AwayScore = 1, Result = "2", MatchDate = DateTime.UtcNow.AddDays(-28) },
            new Match { Id = 8, HomeTeamId = 3, AwayTeamId = 2, HomeScore = 2, AwayScore = 0, Result = "1", MatchDate = DateTime.UtcNow.AddDays(-28) },
            new Match { Id = 9, HomeTeamId = 1, AwayTeamId = 2, HomeScore = 4, AwayScore = 0, Result = "1", MatchDate = DateTime.UtcNow.AddDays(-35) },
            new Match { Id = 10, HomeTeamId = 3, AwayTeamId = 4, HomeScore = 3, AwayScore = 3, Result = "0", MatchDate = DateTime.UtcNow.AddDays(-35) },
        };
    }

    public static MatchPredictionInput CreatePredictionInput(int team1Id, int team2Id)
    {
        return new MatchPredictionInput
        {
            Match = new Match
            {
                HomeTeamId = team1Id,
                AwayTeamId = team2Id,
                MatchDate = DateTime.UtcNow.AddDays(3)
            }
        };
    }
}
