using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Glicko-2 Rating System (Mark Glickman, 2012).
/// Extends Elo with:
/// 1. RD (Rating Deviation) — uncertainty measurement
/// 2. σ (Volatility) — how consistent the player/team is
/// 3. Dynamic rating updates based on opponent's RD
/// </summary>
public class Glicko2Model : IPredictionModel
{
    public string ModelType => "Glicko";
    public string DisplayName => "Glicko-2";

    // Constants
    private const double InitialRating = 1500.0;
    private const double InitialRd = 350.0;      // High initial uncertainty
    private const double InitialVolatility = 0.06;
    private const double Tau = 0.5;               // System constant (constrains volatility)
    private const double HomeAdvantage = 80;      // Elo-equivalent home advantage

    // Glicko-2 scale constants
    private static readonly double Q = Math.Log(10) / 400.0;
    private static readonly double Q2 = Q * Q;
    private static readonly double Pi2 = Math.PI * Math.PI;

    private readonly Dictionary<int, GlickoRating> _ratings = new();

    public record GlickoRating(double R, double Rd, double Vol);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var teamIds = historicalMatches
            .SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId })
            .Distinct();

        foreach (var id in teamIds)
        {
            if (!_ratings.ContainsKey(id))
                _ratings[id] = new GlickoRating(InitialRating, InitialRd, InitialVolatility);
        }

        var played = historicalMatches
            .Where(m => m.HasResult && m.MatchDate.HasValue)
            .OrderBy(m => m.MatchDate)
            .ToList();

        foreach (var match in played)
        {
            UpdateRatings(match);
        }

        return Task.CompletedTask;
    }

    private void UpdateRatings(Match match)
    {
        var home = GetRating(match.HomeTeamId);
        var away = GetRating(match.AwayTeamId);

        // Step 1: Convert to Glicko-2 scale
        var mu1 = (home.R - InitialRating) / 173.7178;
        var phi1 = home.Rd / 173.7178;
        var sigma1 = home.Vol;

        var mu2 = (away.R - InitialRating) / 173.7178;
        var phi2 = away.Rd / 173.7178;
        var sigma2 = away.Vol;

        // Step 2: Apply home advantage
        var muHome = mu1 + HomeAdvantage / 173.7178;

        // Step 3: Compute match outcome (1 = home wins, 0.5 = draw, 0 = away wins)
        var homeGoals = match.HomeScore ?? 0;
        var awayGoals = match.AwayScore ?? 0;
        double sHome = homeGoals > awayGoals ? 1.0 : homeGoals == awayGoals ? 0.5 : 0.0;
        double sAway = 1.0 - sHome;

        // Step 4: Update home rating
        var newHome = GlickoUpdate(muHome, phi1, sigma1, mu2, phi2, sHome);
        var newAway = GlickoUpdate(mu2, phi2, sigma2, muHome, phi1, sAway);

        // Convert back to original scale
        _ratings[match.HomeTeamId] = new GlickoRating(
            newHome.mu * 173.7178 + InitialRating,
            newHome.phi * 173.7178,
            newHome.sigma
        );
        _ratings[match.AwayTeamId] = new GlickoRating(
            newAway.mu * 173.7178 + InitialRating,
            newAway.phi * 173.7178,
            newAway.sigma
        );
    }

    private static (double mu, double phi, double sigma) GlickoUpdate(
        double mu, double phi, double sigma, double opponentMu, double opponentPhi, double score)
    {
        // Step 5: Compute the quantity v (variance of the outcome)
        var gPhi = 1.0 / Math.Sqrt(1.0 + 3.0 * Q2 * opponentPhi * opponentPhi / Pi2);
        var e = 1.0 / (1.0 + Math.Exp(-gPhi * (mu - opponentMu)));
        var v = 1.0 / (Q2 * gPhi * gPhi * e * (1.0 - e));

        // Step 6: Compute delta
        var delta = v * gPhi * (score - e);

        // Step 7: Update volatility using Illinois algorithm
        var newSigma = UpdateVolatility(delta, phi, v, sigma, Tau);

        // Step 8: Update rating deviation
        var phiStar = Math.Sqrt(phi * phi + newSigma * newSigma);

        // Step 9: Update rating and RD
        var phiPrime = 1.0 / Math.Sqrt(1.0 / (phiStar * phiStar) + 1.0 / v);
        var muPrime = mu + phiPrime * phiPrime * gPhi * (score - e) / v;

        return (muPrime, phiPrime, newSigma);
    }

    private static double UpdateVolatility(double delta, double phi, double v, double sigma, double tau)
    {
        // Illinois algorithm (simplified): finds σ' that satisfies the equation
        var a = Math.Log(sigma * sigma);
        var epsilon = 0.000001;

        double B(double x)
        {
            var xExp = Math.Exp(x);
            var sigmaSq = xExp;
            var phiStarSq = phi * phi + sigmaSq;
            var sqrtPhiStar = Math.Sqrt(phiStarSq);

            var e = delta * delta / (phiStarSq + v);
            var result = xExp * (e - 1.0) / (2.0 * phiStarSq) - (x - a) / (tau * tau);

            return result;
        }

        // Initial bounds
        double aVal = a;
        double bVal;

        if (delta * delta > phi * phi + v)
        {
            bVal = Math.Log(delta * delta - phi * phi - v);
        }
        else
        {
            double k = 1.0;
            while (B(a - k * tau) < 0)
                k += 1.0;
            bVal = a - k * tau;
        }

        // Illinois bisection (simplified)
        double fa = B(aVal);
        double fb = B(bVal);

        for (int i = 0; i < 100; i++)
        {
            if (Math.Abs(bVal - aVal) < epsilon)
                break;

            var c = aVal + (aVal - bVal) * fa / (fb - fa);
            var fc = B(c);

            if (fc * fb <= 0)
            {
                aVal = bVal;
                fa = fb;
            }
            else
            {
                fa /= 2;
            }

            bVal = c;
            fb = fc;
        }

        return Math.Exp(aVal / 2.0);
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var home = GetRating(input.Match.HomeTeamId);
        var away = GetRating(input.Match.AwayTeamId);

        var homeEffective = home.R + HomeAdvantage;

        // Map rating difference to expected goals (similar to Elo)
        var expectedHomeGoals = Math.Clamp(1.25 + (homeEffective - away.R) / 200.0, 0.2, 4.0);
        var expectedAwayGoals = Math.Clamp(1.25 - (homeEffective - away.R) / 200.0, 0.2, 4.0);

        // Compute confidence discount based on RD
        var avgRd = (home.Rd + away.Rd) / 2;
        var rdDiscount = Math.Max(0.5, 1.0 - avgRd / 800.0); // Higher RD → less confidence

        var matrix = MathUtils.BuildScoreMatrix(expectedHomeGoals, expectedAwayGoals);
        var (pHome, pDraw, pAway) = MathUtils.OutcomeProbsFromMatrix(matrix);
        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        double probUnder25 = 0, probOver25 = 0, probBtts = 0;
        foreach (var (key, prob) in matrix)
        {
            var parts = key.Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var a))
                continue;
            if (h + a <= 2) probUnder25 += prob;
            else probOver25 += prob;
            if (h > 0 && a > 0) probBtts += prob;
        }

        var predictedResult = pHome >= pDraw && pHome >= pAway ? "1"
                            : pAway >= pDraw && pAway >= pHome ? "2" : "0";

        return Task.FromResult(new PredictionResult
        {
            ProbHome = Math.Round(pHome * rdDiscount + (1 - rdDiscount) / 3, 4),
            ProbDraw = Math.Round(pDraw * rdDiscount + (1 - rdDiscount) / 3, 4),
            ProbAway = Math.Round(pAway * rdDiscount + (1 - rdDiscount) / 3, 4),
            HomeExpectedGoals = Math.Round(expectedHomeGoals, 3),
            AwayExpectedGoals = Math.Round(expectedAwayGoals, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway) * rdDiscount,
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["home_rating"] = Math.Round(home.R, 1),
                ["home_rd"] = Math.Round(home.Rd, 1),
                ["home_volatility"] = Math.Round(home.Vol, 4),
                ["away_rating"] = Math.Round(away.R, 1),
                ["away_rd"] = Math.Round(away.Rd, 1),
                ["away_volatility"] = Math.Round(away.Vol, 4),
            }
        });
    }

    private GlickoRating GetRating(int teamId) =>
        _ratings.GetValueOrDefault(teamId, new GlickoRating(InitialRating, InitialRd, InitialVolatility));
}
