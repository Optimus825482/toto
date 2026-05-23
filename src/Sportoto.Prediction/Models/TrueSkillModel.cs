using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// TrueSkill Rating System (Microsoft Research, Herbrich et al.).
/// Represents each team as a Gaussian: skill ~ N(μ, σ²).
/// After a match, both teams' Gaussians are updated via Bayesian inference.
/// 
/// Key parameters:
/// - μ (mu): estimated skill level
/// - σ (sigma): uncertainty about the estimate  
/// - β (beta): performance variance = skill difference to win probability mapping
/// - τ (tau): additive dynamics factor (skill drift between matches)
/// - ε (epsilon): draw margin
/// </summary>
public class TrueSkillModel : IPredictionModel
{
    public string ModelType => "TrueSkill";
    public string DisplayName => "TrueSkill";

    // TrueSkill constants
    private const double InitialMu = 25.0;
    private const double InitialSigma = 8.333; // 25/3
    private const double Beta = 4.166;         // sigma/2
    private const double Tau = 0.083;           // additive dynamics
    private const double DrawMargin = 0.5;       // epsilon — draw probability width
    private const double HomeAdvMu = 1.5;        // home advantage in skill units

    private readonly Dictionary<int, (double Mu, double Sigma)> _skills = new();

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches
            .Where(m => m.HasResult && m.MatchDate.HasValue)
            .OrderBy(m => m.MatchDate)
            .ToList();

        if (played.Count == 0) return Task.CompletedTask;

        foreach (var m in played)
        {
            if (!_skills.ContainsKey(m.HomeTeamId))
                _skills[m.HomeTeamId] = (InitialMu, InitialSigma);
            if (!_skills.ContainsKey(m.AwayTeamId))
                _skills[m.AwayTeamId] = (InitialMu, InitialSigma);

            // Add dynamics (Tau) before each match
            var (muH, sigH) = _skills[m.HomeTeamId];
            var (muA, sigA) = _skills[m.AwayTeamId];
            sigH = Math.Sqrt(sigH * sigH + Tau * Tau);
            sigA = Math.Sqrt(sigA * sigA + Tau * Tau);

            // Apply home advantage
            var performanceH = muH + HomeAdvMu;
            var performanceA = muA;

            // Determine outcome
            var homeGoals = m.HomeScore ?? 0;
            var awayGoals = m.AwayScore ?? 0;

            if (homeGoals > awayGoals)
            {
                // Home win
                var (newMuH, newSigH, newMuA, newSigA) = Update(
                    muH, sigH, muA, sigA, 1);
                _skills[m.HomeTeamId] = (newMuH, newSigH);
                _skills[m.AwayTeamId] = (newMuA, newSigA);
            }
            else if (homeGoals == awayGoals)
            {
                // Draw
                var (newMuH, newSigH, newMuA, newSigA) = UpdateDraw(
                    muH, sigH, muA, sigA);
                _skills[m.HomeTeamId] = (newMuH, newSigH);
                _skills[m.AwayTeamId] = (newMuA, newSigA);
            }
            else
            {
                // Away win
                var (newMuA, newSigA, newMuH, newSigH) = Update(
                    muA, sigA, muH, sigH, 1);
                _skills[m.AwayTeamId] = (newMuA, newSigA);
                _skills[m.HomeTeamId] = (newMuH, newSigH);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>TrueSkill update for win/loss (no draw).</summary>
    private static (double muW, double sigW, double muL, double sigL) Update(
        double muW, double sigW, double muL, double sigL, double outcome)
    {
        var c = Math.Sqrt(2 * Beta * Beta + sigW * sigW + sigL * sigL);
        var t = (muW - muL) / c;
        var epsilon = DrawMargin / c;

        if (outcome > 0.5) // win
        {
            var v = VFunction(t - epsilon);
            var w = WFunction(t - epsilon);
            var muWNew = muW + sigW * sigW / c * v;
            var muLNew = muL - sigL * sigL / c * v;
            var sigWNew = Math.Sqrt(Math.Max(0.1, sigW * sigW * (1 - sigW * sigW / (c * c) * w)));
            var sigLNew = Math.Sqrt(Math.Max(0.1, sigL * sigL * (1 - sigL * sigL / (c * c) * w)));
            return (muWNew, sigWNew, muLNew, sigLNew);
        }
        else // loss
        {
            var v = VFunction(t + epsilon);
            var w = WFunction(t + epsilon);
            var muWNew = muW + sigW * sigW / c * v;
            var muLNew = muL - sigL * sigL / c * v;
            var sigWNew = Math.Sqrt(Math.Max(0.1, sigW * sigW * (1 - sigW * sigW / (c * c) * w)));
            var sigLNew = Math.Sqrt(Math.Max(0.1, sigL * sigL * (1 - sigL * sigL / (c * c) * w)));
            return (muWNew, sigWNew, muLNew, sigLNew);
        }
    }

    /// <summary>TrueSkill update for draw.</summary>
    private static (double mu1, double sig1, double mu2, double sig2) UpdateDraw(
        double mu1, double sig1, double mu2, double sig2)
    {
        var c = Math.Sqrt(2 * Beta * Beta + sig1 * sig1 + sig2 * sig2);
        var t = (mu1 - mu2) / c;
        var epsilon = DrawMargin / c;

        var v1 = VFunction(epsilon - t) - VFunction(-epsilon - t);
        var v2 = VFunction(epsilon - t) + VFunction(-epsilon - t);
        var w1 = WFunction(epsilon - t) + WFunction(-epsilon - t);
        var w2 = WFunction(epsilon - t) + WFunction(-epsilon - t);

        var mu1New = mu1 + sig1 * sig1 / c * v1;
        var mu2New = mu2 - sig2 * sig2 / c * v1;
        var sig1New = Math.Sqrt(Math.Max(0.1, sig1 * sig1 * (1 - sig1 * sig1 / (c * c) * w1)));
        var sig2New = Math.Sqrt(Math.Max(0.1, sig2 * sig2 * (1 - sig2 * sig2 / (c * c) * w2)));

        return (mu1New, sig1New, mu2New, sig2New);
    }

    // V and W functions for TrueSkill
    private static double VFunction(double x)
    {
        var pdf = Math.Exp(-x * x / 2.0) / Math.Sqrt(2 * Math.PI);
        var cdf = 0.5 * (1 + Erf(x / Math.Sqrt(2)));
        return pdf / Math.Max(1e-10, cdf);
    }

    private static double WFunction(double x)
    {
        var v = VFunction(x);
        return v * (v + x);
    }

    /// <summary>Error function approximation (Abramowitz & Stegun).</summary>
    private static double Erf(double x)
    {
        var sign = x >= 0 ? 1 : -1;
        x = Math.Abs(x);
        var t = 1.0 / (1.0 + 0.3275911 * x);
        var y = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t
                       - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return sign * y;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var (muH, sigH) = _skills.GetValueOrDefault(input.Match.HomeTeamId, (InitialMu, InitialSigma));
        var (muA, sigA) = _skills.GetValueOrDefault(input.Match.AwayTeamId, (InitialMu, InitialSigma));

        // Effective skill with home advantage
        var homeEffective = muH + HomeAdvMu;

        // Win probability: P(perf_h > perf_a + draw_margin)
        var diff = homeEffective - muA;
        var stdDev = Math.Sqrt(2 * Beta * Beta + sigH * sigH + sigA * sigA);
        var t = diff / stdDev;

        var pHome = 0.5 * (1 + Erf((t - DrawMargin / stdDev) / Math.Sqrt(2)));
        var pAway = 0.5 * (1 + Erf((-t - DrawMargin / stdDev) / Math.Sqrt(2)));
        var pDraw = 1.0 - pHome - pAway;
        if (pDraw < 0) { var sum = pHome + pAway; pHome /= sum; pAway /= sum; pDraw = 0; }

        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        // Map to expected goals
        var homeXg = Math.Clamp(1.25 + diff / 15.0, 0.2, 4.0);
        var awayXg = Math.Clamp(1.25 - diff / 15.0, 0.2, 4.0);

        var matrix = MathUtils.BuildScoreMatrix(homeXg, awayXg);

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
            ProbHome = Math.Round(pHome, 4),
            ProbDraw = Math.Round(pDraw, 4),
            ProbAway = Math.Round(pAway, 4),
            HomeExpectedGoals = Math.Round(homeXg, 3),
            AwayExpectedGoals = Math.Round(awayXg, 3),
            Confidence = MathUtils.ComputeConfidence(pHome, pDraw, pAway),
            ProbOver25 = Math.Round(probOver25, 4),
            ProbUnder25 = Math.Round(probUnder25, 4),
            ProbBtts = Math.Round(probBtts, 4),
            ScoreMatrix = matrix,
            PredictedResult = predictedResult,
            ModelType = ModelType,
            AdditionalMetrics = new Dictionary<string, double>
            {
                ["trueskill_mu_home"] = Math.Round(muH, 2),
                ["trueskill_sigma_home"] = Math.Round(sigH, 2),
                ["trueskill_mu_away"] = Math.Round(muA, 2),
                ["trueskill_sigma_away"] = Math.Round(sigA, 2),
                ["quality_gap"] = Math.Round(stdDev, 2),
            }
        });
    }
}
