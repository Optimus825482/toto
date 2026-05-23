using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// Logistic Regression Model — directly predicts 1X2 probabilities.
/// Uses team strength features with multinomial logistic regression.
/// 
/// P(1) = exp(z1) / (exp(z1) + exp(z0) + exp(z2))
/// P(0) = exp(z0) / (exp(z1) + exp(z0) + exp(z2))  
/// P(2) = exp(z2) / (exp(z1) + exp(z0) + exp(z2))
/// where z_k = w_k · features + b_k
/// </summary>
public class LogisticRegressionModel : IPredictionModel
{
    public string ModelType => "LogisticRegression";
    public string DisplayName => "Lojistik Regresyon";

    // Model weights (learned via gradient descent)
    private double _wHomeAttack, _wHomeDefense, _wAwayAttack, _wAwayDefense;
    private double _b1, _b0, _b2; // biases
    private double _learningRate = 0.01;
    private readonly Dictionary<int, TeamStrength> _strengths = new();

    public record TeamStrength(double Attack, double Defense);

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Compute team strengths
        var totalGoals = played.Sum(m => (m.HomeScore ?? 0) + (m.AwayScore ?? 0));
        var leagueAvg = (double)totalGoals / played.Count / 2.0;

        var teamStats = new Dictionary<int, (int C, int Gf, int Ga)>();
        foreach (var m in played)
        {
            if (!teamStats.ContainsKey(m.HomeTeamId)) teamStats[m.HomeTeamId] = (0, 0, 0);
            if (!teamStats.ContainsKey(m.AwayTeamId)) teamStats[m.AwayTeamId] = (0, 0, 0);
            var ht = teamStats[m.HomeTeamId];
            teamStats[m.HomeTeamId] = (ht.C + 1, ht.Gf + (m.HomeScore ?? 0), ht.Ga + (m.AwayScore ?? 0));
            var at = teamStats[m.AwayTeamId];
            teamStats[m.AwayTeamId] = (at.C + 1, at.Gf + (m.AwayScore ?? 0), at.Ga + (m.HomeScore ?? 0));
        }

        foreach (var (tid, (c, gf, ga)) in teamStats)
        {
            if (c == 0) continue;
            _strengths[tid] = new TeamStrength(
                Attack: leagueAvg > 0 ? (double)gf / c / leagueAvg : 1.0,
                Defense: leagueAvg > 0 ? (double)ga / c / leagueAvg : 1.0
            );
        }

        // Initialize weights
        _wHomeAttack = _wAwayAttack = 1.0;
        _wHomeDefense = _wAwayDefense = -1.0;
        _b1 = 0.3; _b0 = -0.1; _b2 = -0.2;

        // Mini-batch gradient descent (stochastic on all matches)
        for (int epoch = 0; epoch < 200; epoch++)
        {
            double totalLoss = 0;
            double gradWha = 0, gradWhd = 0, gradWaa = 0, gradWad = 0;
            double gradB1 = 0, gradB0 = 0, gradB2 = 0;
            int count = 0;

            foreach (var m in played.Take(500))
            {
                var ha = _strengths.GetValueOrDefault(m.HomeTeamId, new TeamStrength(1, 1)).Attack;
                var ad = _strengths.GetValueOrDefault(m.AwayTeamId, new TeamStrength(1, 1)).Defense;
                var aa = _strengths.GetValueOrDefault(m.AwayTeamId, new TeamStrength(1, 1)).Attack;
                var hd = _strengths.GetValueOrDefault(m.HomeTeamId, new TeamStrength(1, 1)).Defense;

                // Feature vector
                var xHa = ha; var xAd = ad; var xAa = aa; var xHd = hd;

                // Logits
                var z1 = _wHomeAttack * xHa + _wHomeDefense * xAd + _b1;
                var z0 = _wHomeDefense * xHd + _wAwayDefense * xAd + _b0;
                var z2 = _wAwayAttack * xAa + _wAwayDefense * xHd + _b2;

                // Softmax
                var maxZ = Math.Max(z1, Math.Max(z0, z2));
                var expZ1 = Math.Exp(z1 - maxZ);
                var expZ0 = Math.Exp(z0 - maxZ);
                var expZ2 = Math.Exp(z2 - maxZ);
                var sumExp = expZ1 + expZ0 + expZ2;

                var p1 = expZ1 / sumExp;
                var p0 = expZ0 / sumExp;
                var p2 = expZ2 / sumExp;

                // Target one-hot
                var y1 = m.Result == "1" ? 1.0 : 0.0;
                var y0 = m.Result == "0" ? 1.0 : 0.0;
                var y2 = m.Result == "2" ? 1.0 : 0.0;

                // Gradients
                gradWha += (p1 - y1) * xHa;
                gradWhd += (p1 - y1) * xAd;
                gradWaa += (p2 - y2) * xAa;
                gradWad += (p2 - y2) * xHd;
                gradB1 += (p1 - y1);
                gradB0 += (p0 - y0);
                gradB2 += (p2 - y2);

                // Loss: cross-entropy
                totalLoss += -(y1 * Math.Log(Math.Max(p1, 1e-10))
                             + y0 * Math.Log(Math.Max(p0, 1e-10))
                             + y2 * Math.Log(Math.Max(p2, 1e-10)));
                count++;
            }

            if (count == 0) break;

            // Update weights
            var lr = _learningRate / Math.Sqrt(epoch + 1);
            _wHomeAttack -= lr * gradWha / count;
            _wHomeDefense -= lr * gradWhd / count;
            _wAwayAttack -= lr * gradWaa / count;
            _wAwayDefense -= lr * gradWad / count;
            _b1 -= lr * gradB1 / count;
            _b0 -= lr * gradB0 / count;
            _b2 -= lr * gradB2 / count;

            if (epoch % 50 == 0)
            {
                // Adaptive learning rate based on loss
            }
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var ha = _strengths.GetValueOrDefault(input.Match.HomeTeamId, new TeamStrength(1, 1)).Attack;
        var hd = _strengths.GetValueOrDefault(input.Match.HomeTeamId, new TeamStrength(1, 1)).Defense;
        var aa = _strengths.GetValueOrDefault(input.Match.AwayTeamId, new TeamStrength(1, 1)).Attack;
        var ad = _strengths.GetValueOrDefault(input.Match.AwayTeamId, new TeamStrength(1, 1)).Defense;

        var z1 = _wHomeAttack * ha + _wHomeDefense * ad + _b1;
        var z0 = (hd + ad) * 0.5 + _b0;  // draw depends on both defenses
        var z2 = _wAwayAttack * aa + _wAwayDefense * hd + _b2;

        var maxZ = Math.Max(z1, Math.Max(z0, z2));
        var exp1 = Math.Exp(z1 - maxZ);
        var exp0 = Math.Exp(z0 - maxZ);
        var exp2 = Math.Exp(z2 - maxZ);
        var sum = exp1 + exp0 + exp2;

        var pHome = exp1 / sum;
        var pDraw = exp0 / sum;
        var pAway = exp2 / sum;

        // Expected goals via logistic mapping
        var homeXg = Math.Clamp(1.5 + z1 * 0.5, 0.2, 5.0);
        var awayXg = Math.Clamp(1.2 + z2 * 0.5, 0.2, 4.5);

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
                ["z_home"] = Math.Round(z1, 3),
                ["z_draw"] = Math.Round(z0, 3),
                ["z_away"] = Math.Round(z2, 3),
                ["weight_home_attack"] = Math.Round(_wHomeAttack, 3),
                ["weight_away_attack"] = Math.Round(_wAwayAttack, 3),
                ["bias_home"] = Math.Round(_b1, 3),
            }
        });
    }
}
