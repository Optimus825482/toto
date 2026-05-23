using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Kelly Criterion — optimal bet sizing for positive expected value.
/// Full Kelly: f = (b·p - q) / b   where b = odds-1, q = 1-p
/// Fractional Kelly: f_fraction = f · fraction (typically 0.25 or 0.5)
/// 
/// This class serves as BOTH a utility and a prediction model wrapper
/// that enhances predictions with edge/kelly metrics.
/// </summary>
public static class KellyCriterion
{
    #region Core Kelly Formulas

    /// <summary>
    /// Full Kelly fraction: optimal % of bankroll to bet.
    /// f = (b·p - q) / b
    /// Returns negative value if -EV (no bet advised).
    /// </summary>
    public static double FullKelly(double probability, double decimalOdds)
    {
        var b = decimalOdds - 1.0; // net odds
        var q = 1.0 - probability;

        if (b <= 0) return -1;
        var f = (b * probability - q) / b;
        return f;
    }

    /// <summary>
    /// Fractional Kelly: dampened bet size.
    /// Typical fractions: 0.25 (quarter Kelly) or 0.5 (half Kelly).
    /// </summary>
    public static double FractionalKelly(double probability, double decimalOdds, double fraction = 0.5)
    {
        var full = FullKelly(probability, decimalOdds);
        return full * fraction;
    }

    /// <summary>
    /// Simultaneous Kelly for multiple independent bets.
    /// Each bet sized independently — real simultaneous Kelly requires solving
    /// a system of equations, but independent approximation works well.
    /// </summary>
    public static Dictionary<string, double> SimultaneousKelly(
        Dictionary<string, (double prob, double odds)> bets, double fraction = 0.5)
    {
        var result = new Dictionary<string, double>();
        foreach (var (key, (prob, odds)) in bets)
        {
            result[key] = FractionalKelly(prob, odds, fraction);
        }
        return result;
    }

    /// <summary>Calculate edge: model probability minus implied market probability.</summary>
    public static double CalculateEdge(double modelProbability, double decimalOdds, double overround = 0.06)
    {
        var impliedProb = 1.0 / decimalOdds;
        // Adjust for overround (bookmaker margin)
        var adjustedImplied = impliedProb / (1.0 + overround);
        return modelProbability - adjustedImplied;
    }

    /// <summary>Remove overround from decimal odds to get fair implied probability.</summary>
    public static double FairProbability(double decimalOdds, double overround = 0.06)
    {
        return 1.0 / (decimalOdds * (1.0 + overround));
    }

    /// <summary>
    /// Compute optimal Kelly stakes for a 1X2 match.
    /// Returns the recommended bet (outcome + stake as % of bankroll).
    /// </summary>
    public static (string Outcome, double Stake, double Edge)? BestKellyBet(
        double pHome, double pDraw, double pAway,
        double oddsHome, double oddsDraw, double oddsAway,
        double fraction = 0.5)
    {
        var bets = new List<(string outcome, double prob, double odds, double edge, double stake)>
        {
            ("1", pHome, oddsHome,
                CalculateEdge(pHome, oddsHome),
                FractionalKelly(pHome, oddsHome, fraction)),
            ("0", pDraw, oddsDraw,
                CalculateEdge(pDraw, oddsDraw),
                FractionalKelly(pDraw, oddsDraw, fraction)),
            ("2", pAway, oddsAway,
                CalculateEdge(pAway, oddsAway),
                FractionalKelly(pAway, oddsAway, fraction)),
        };

        var best = bets
            .Where(b => b.stake > 0.001)
            .OrderByDescending(b => b.edge)
            .FirstOrDefault();

        if (best == default || best.stake <= 0)
            return null;

        return (best.outcome, Math.Round(best.stake, 4), Math.Round(best.edge, 4));
    }

    /// <summary>Simulate Kelly growth: expected log-wealth multiplier.</summary>
    public static double ExpectedLogGrowth(double probability, double decimalOdds, double stakeFraction)
    {
        var b = decimalOdds - 1.0;
        var win = probability * Math.Log(1.0 + b * stakeFraction);
        var lose = (1.0 - probability) * Math.Log(1.0 - stakeFraction);
        return win + lose;
    }

    #endregion
}

/// <summary>
/// Kelly-aware prediction model — wraps another model's output
/// and annotates it with edge/kelly metrics for bet sizing.
/// Assumes standard betting odds (2.5 decimal for fair 40% chance, etc.)
/// </summary>
public class KellyPredictionModel : IPredictionModel
{
    public string ModelType => "Kelly";
    public string DisplayName => "Kelly Kriteri";

    private readonly IPredictionEngine? _engine;
    private IPredictionModel? _baseModel;

    public KellyPredictionModel(IPredictionEngine engine, string baseModelType = "Ensemble")
    {
        _engine = engine;
        _baseModel = engine.GetModel(baseModelType);
    }

    public KellyPredictionModel(IPredictionModel baseModel)
    {
        _baseModel = baseModel;
    }

    public async Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        if (_baseModel != null)
            await _baseModel.TrainAsync(historicalMatches);
        else if (_engine != null)
            await _engine.TrainAllAsync(historicalMatches);
    }

    public async Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        // Get base prediction
        PredictionResult baseResult;
        if (_baseModel != null)
            baseResult = await _baseModel.PredictAsync(input);
        else if (_engine != null)
            baseResult = await _engine.PredictAsync("Ensemble", input);
        else
            throw new InvalidOperationException("No base model or engine configured.");

        // Assume standard odds: odds ≈ 1/probability (simplified market)
        var oddsHome = baseResult.ProbHome > 0 ? Math.Round(1.0 / baseResult.ProbHome, 2) : 3.0;
        var oddsDraw = baseResult.ProbDraw > 0 ? Math.Round(1.0 / baseResult.ProbDraw, 2) : 3.5;
        var oddsAway = baseResult.ProbAway > 0 ? Math.Round(1.0 / baseResult.ProbAway, 2) : 3.0;

        var edgeHome = KellyCriterion.CalculateEdge(baseResult.ProbHome, oddsHome);
        var edgeDraw = KellyCriterion.CalculateEdge(baseResult.ProbDraw, oddsDraw);
        var edgeAway = KellyCriterion.CalculateEdge(baseResult.ProbAway, oddsAway);

        var kellyHome = KellyCriterion.FractionalKelly(baseResult.ProbHome, oddsHome);
        var kellyDraw = KellyCriterion.FractionalKelly(baseResult.ProbDraw, oddsDraw);
        var kellyAway = KellyCriterion.FractionalKelly(baseResult.ProbAway, oddsAway);

        // Best bet if any
        var bestKelly = new[] {
            (Outcome: "1", Stake: kellyHome, Edge: edgeHome),
            (Outcome: "0", Stake: kellyDraw, Edge: edgeDraw),
            (Outcome: "2", Stake: kellyAway, Edge: edgeAway),
        }.Where(x => x.Stake > 0.005)
         .OrderByDescending(x => x.Edge)
         .FirstOrDefault();

        var additionalMetrics = new Dictionary<string, double>(baseResult.AdditionalMetrics ?? new())
        {
            ["kelly_home"] = Math.Round(kellyHome, 4),
            ["kelly_draw"] = Math.Round(kellyDraw, 4),
            ["kelly_away"] = Math.Round(kellyAway, 4),
            ["edge_home"] = Math.Round(edgeHome, 4),
            ["edge_draw"] = Math.Round(edgeDraw, 4),
            ["edge_away"] = Math.Round(edgeAway, 4),
        };

        if (bestKelly != default)
        {
            additionalMetrics["best_kelly_stake"] = Math.Round(bestKelly.Stake, 4);
            additionalMetrics["best_kelly_outcome"] = bestKelly.Outcome == "1" ? 1 :
                                                      bestKelly.Outcome == "0" ? 0 : 2;
            additionalMetrics["best_kelly_edge"] = Math.Round(bestKelly.Edge, 4);
        }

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
