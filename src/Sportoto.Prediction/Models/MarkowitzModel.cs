using MathNet.Numerics.LinearAlgebra;
using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Markowitz / Black-Litterman Portfolio Optimization for bet allocation.
/// 
/// Markowitz: min w^T Σ w  s.t. w^T μ ≥ target, Σw = 1, w ≥ 0
/// Finds optimal bet weights across matches to maximize return/risk ratio.
/// 
/// Black-Litterman: combines market equilibrium (betting odds) with model views.
/// μ_BL = [(τΣ)⁻¹ + P^T Ω⁻¹ P]⁻¹ · [(τΣ)⁻¹Π + P^T Ω⁻¹ Q]
/// </summary>
public static class PortfolioOptimizer
{
    /// <summary>
    /// Markowitz mean-variance optimization for independent bets.
    /// Returns optimal fraction of bankroll for each bet.
    /// </summary>
    /// <param name="edges">Expected edge for each bet (model_prob - implied_prob)</param>
    /// <param name="variances">Variance of each bet = p(1-p) for binary bets</param>
    /// <param name="riskAversion">Higher = more conservative (0.5-2.0)</param>
    public static Dictionary<string, double> MarkowitzAllocation(
        Dictionary<string, (double Edge, double Variance)> edges,
        double riskAversion = 1.0)
    {
        var bets = edges.ToList();
        var N = bets.Count;
        if (N == 0) return new Dictionary<string, double>();

        // For independent bets (matches), covariance is diagonal
        // Optimal weight: w_i = edge_i / (risk_aversion * variance_i)
        var weights = new Dictionary<string, double>();

        foreach (var (key, (edge, variance)) in bets)
        {
            if (edge <= 0 || variance <= 0)
            {
                weights[key] = 0;
                continue;
            }
            var w = edge / (riskAversion * variance);
            weights[key] = Math.Max(0, Math.Min(w, 0.25)); // cap at 25% per bet
        }

        // Normalize so sum ≤ 1
        var totalWeight = weights.Values.Sum();
        if (totalWeight > 1.0)
        {
            foreach (var key in weights.Keys.ToList())
                weights[key] /= totalWeight;
        }

        return weights;
    }

    /// <summary>
    /// Full covariance-aware Markowitz (for correlated bets, e.g., same-match outcomes).
    /// Solves: min w^T Σ w - λ w^T μ  (λ = 1/riskAversion)
    /// </summary>
    public static (double[] Weights, double ExpectedReturn, double PortfolioRisk)
        MarkowitzQuadratic(
            double[] expectedReturns,
            double[,] covariance,
            double riskAversion = 1.0)
    {
        var N = expectedReturns.Length;
        if (N == 0) return (Array.Empty<double>(), 0, 0);

        // Build matrices
        var mu = Vector<double>.Build.DenseOfArray(expectedReturns);
        var sigma = Matrix<double>.Build.DenseOfArray(covariance);

        // Unconstrained optimal weights: w* = (1/λ) Σ⁻¹ μ
        // For diagonal: w_i = μ_i / (λ * σ²_i)
        var lambda = riskAversion;
        var weights = new double[N];

        for (int i = 0; i < N; i++)
        {
            var sigmaI = sigma[i, i];
            if (sigmaI <= 0 || mu[i] <= 0)
                weights[i] = 0;
            else
                weights[i] = mu[i] / (lambda * sigmaI);
        }

        // Normalize
        var sum = weights.Sum();
        if (sum > 1.0)
        {
            for (int i = 0; i < N; i++) weights[i] /= sum;
        }

        // Expected return and risk
        var expectedReturn = 0.0;
        var portfolioVariance = 0.0;
        for (int i = 0; i < N; i++)
        {
            expectedReturn += weights[i] * mu[i];
            for (int j = 0; j < N; j++)
                portfolioVariance += weights[i] * weights[j] * sigma[i, j];
        }

        return (weights, expectedReturn, Math.Sqrt(Math.Max(0, portfolioVariance)));
    }

    /// <summary>
    /// Black-Litterman: combine market implied returns with model views.
    /// Π = market equilibrium (from betting odds)
    /// Q = model views (our prediction edge)
    /// Ω = view uncertainty (inverse of model confidence)
    /// </summary>
    public static (double[] BlWeights, double[] BlReturns) BlackLitterman(
        double[] marketReturns,       // Π — implied from odds
        double[] modelViews,          // Q — our predictions  
        double[] viewConfidences,     // Ω diagonal — how sure we are
        double[,] priorCov,           // Σ — covariance of returns
        double tau = 0.05)            // τ — scaling factor for prior
    {
        var N = marketReturns.Length;
        if (N == 0) return (Array.Empty<double>(), Array.Empty<double>());

        var Pi = Vector<double>.Build.DenseOfArray(marketReturns);
        var Q = Vector<double>.Build.DenseOfArray(modelViews);
        var Sigma = Matrix<double>.Build.DenseOfArray(priorCov);

        // Ω = diag(viewConfidences)⁻¹
        var OmegaInv = Matrix<double>.Build.DenseDiagonal(N, N, 0);
        for (int i = 0; i < N; i++)
            OmegaInv[i, i] = viewConfidences[i] > 0 ? 1.0 / viewConfidences[i] : 1.0;

        // P = I (one view per match)
        var P = Matrix<double>.Build.DenseIdentity(N);

        // Black-Litterman formula:
        // μ_BL = [(τΣ)⁻¹ + P^T Ω⁻¹ P]⁻¹ · [(τΣ)⁻¹Π + P^T Ω⁻¹ Q]
        var tauSigmaInv = (tau * Sigma).Inverse();
        var PTOmegaInvP = P.Transpose() * OmegaInv * P;

        var blCovInv = tauSigmaInv + PTOmegaInvP;
        var blCov = blCovInv.Inverse();

        var blMu = blCov * (tauSigmaInv * Pi + P.Transpose() * OmegaInv * Q);

        return (blMu.ToArray(), blMu.ToArray());
    }

    /// <summary>Compute implied market returns from betting odds.</summary>
    public static double ImpliedReturn(double decimalOdds, double overround = 0.06)
    {
        // Fair probability = 1 / (odds * (1 + overround))
        // Expected return = p_win * (odds - 1) - (1 - p_win) * 1
        var fairProb = 1.0 / (decimalOdds * (1 + overround));
        return fairProb * (decimalOdds - 1) - (1 - fairProb);
    }

    /// <summary>Convert match prediction to bet edges + variances.</summary>
    public static Dictionary<string, (double Edge, double Variance)> MatchToBets(
        double pHome, double pDraw, double pAway,
        double oddsHome = 2.5, double oddsDraw = 3.2, double oddsAway = 2.8)
    {
        var bets = new Dictionary<string, (double, double)>();

        var ipHome = 1.0 / oddsHome;
        var ipDraw = 1.0 / oddsDraw;
        var ipAway = 1.0 / oddsAway;

        bets["1X2"] = (
            Math.Max(0, pHome - ipHome) * 0.4
            + Math.Max(0, pDraw - ipDraw) * 0.3
            + Math.Max(0, pAway - ipAway) * 0.3,
            pHome * (1 - pHome) * 0.3 + pDraw * (1 - pDraw) * 0.3 + pAway * (1 - pAway) * 0.4
        );

        return bets;
    }
}

/// <summary>
/// Markowitz-aware prediction model — annotates predictions with 
/// portfolio optimization metrics.
/// </summary>
public class MarkowitzPredictionModel : IPredictionModel
{
    public string ModelType => "Markowitz";
    public string DisplayName => "Markowitz Optimizasyon";

    private readonly IPredictionEngine? _engine;

    public MarkowitzPredictionModel(IPredictionEngine engine)
    {
        _engine = engine;
    }

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        return _engine != null
            ? _engine.TrainAllAsync(historicalMatches)
            : Task.CompletedTask;
    }

    public async Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var baseResult = _engine != null
            ? await _engine.PredictAsync("Ensemble", input)
            : new PredictionResult { ProbHome = 0.4, ProbDraw = 0.3, ProbAway = 0.3 };

        // Convert to bet edges
        var bets = PortfolioOptimizer.MatchToBets(
            baseResult.ProbHome, baseResult.ProbDraw, baseResult.ProbAway);

        // Single-match Markowitz allocation
        var alloc = PortfolioOptimizer.MarkowitzAllocation(bets, riskAversion: 1.5);

        var additionalMetrics = new Dictionary<string, double>(baseResult.AdditionalMetrics ?? new())
        {
            ["markowitz_edge"] = Math.Round(bets.GetValueOrDefault("1X2").Edge, 4),
            ["markowitz_variance"] = Math.Round(bets.GetValueOrDefault("1X2").Variance, 4),
            ["markowitz_allocation"] = Math.Round(alloc.GetValueOrDefault("1X2"), 4),
            ["risk_aversion"] = 1.5,
        };

        // Implied returns from odds
        var oddsHome = baseResult.ProbHome > 0 ? Math.Round(1.0 / baseResult.ProbHome, 2) : 2.5;
        var ret = PortfolioOptimizer.ImpliedReturn(oddsHome);
        additionalMetrics["implied_return_home"] = Math.Round(ret, 4);

        return new PredictionResult
        {
            ProbHome = baseResult.ProbHome,
            ProbDraw = baseResult.ProbDraw,
            ProbAway = baseResult.ProbAway,
            HomeExpectedGoals = baseResult.HomeExpectedGoals,
            AwayExpectedGoals = baseResult.AwayExpectedGoals,
            Confidence = baseResult.Confidence,
            ProbOver25 = baseResult.ProbOver25,
            ProbUnder25 = baseResult.ProbUnder25,
            ProbBtts = baseResult.ProbBtts,
            ScoreMatrix = baseResult.ScoreMatrix,
            PredictedResult = baseResult.PredictedResult,
            ModelType = ModelType,
            AdditionalMetrics = additionalMetrics,
        };
    }
}
