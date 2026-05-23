using Sportoto.Core.Interfaces;
using Sportoto.Core.Models;

namespace Sportoto.Prediction.Models;

/// <summary>
/// PageRank Rating Model — computes team strength from the win/loss graph.
/// Teams are nodes, wins are directed edges. PageRank centrality → team strength.
/// Damping factor d=0.85, convergence threshold 1e-6.
/// </summary>
public class PageRankModel : IPredictionModel
{
    public string ModelType => "PageRank";
    public string DisplayName => "PageRank Rating";

    private readonly Dictionary<int, double> _ratings = new();
    private double _homeAdvantage = 0.15;
    private const double Damping = 0.85;
    private const double Convergence = 1e-6;

    public Task TrainAsync(IReadOnlyList<Match> historicalMatches)
    {
        var played = historicalMatches.Where(m => m.HasResult).ToList();
        if (played.Count == 0) return Task.CompletedTask;

        // Build adjacency: team → list of teams they beat
        var teamIds = played.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct().ToList();
        var N = teamIds.Count;
        if (N == 0) return Task.CompletedTask;

        var idToIdx = teamIds.Select((id, idx) => (id, idx)).ToDictionary(x => x.id, x => x.idx);
        var idxToId = teamIds.ToArray();

        // Build weighted adjacency matrix: A[i,j] = wins of i over j (including draws as half)
        var adjacency = new Dictionary<(int, int), double>();
        var outDegree = new double[N];

        foreach (var m in played)
        {
            var hi = idToIdx[m.HomeTeamId];
            var ai = idToIdx[m.AwayTeamId];

            if (m.Result == "1")      { AddEdge(hi, ai, 1.0); }
            else if (m.Result == "2") { AddEdge(ai, hi, 1.0); }
            else if (m.Result == "0") { AddEdge(hi, ai, 0.5); AddEdge(ai, hi, 0.5); }
        }

        void AddEdge(int from, int to, double weight)
        {
            var key = (from, to);
            adjacency[key] = adjacency.GetValueOrDefault(key) + weight;
            outDegree[from] += weight;
        }

        // PageRank iteration
        var pr = new double[N];
        var prNew = new double[N];
        for (int i = 0; i < N; i++) pr[i] = 1.0 / N;

        for (int iter = 0; iter < 100; iter++)
        {
            var baseRank = (1.0 - Damping) / N;

            for (int i = 0; i < N; i++)
            {
                double sum = 0;
                for (int j = 0; j < N; j++)
                {
                    if (i == j) continue;
                    var key = (j, i);
                    if (adjacency.TryGetValue(key, out var weight) && outDegree[j] > 0)
                        sum += pr[j] * weight / outDegree[j];
                }
                prNew[i] = baseRank + Damping * sum;
            }

            // Check convergence
            double maxDiff = 0;
            for (int i = 0; i < N; i++)
            {
                maxDiff = Math.Max(maxDiff, Math.Abs(prNew[i] - pr[i]));
                pr[i] = prNew[i];
            }
            if (maxDiff < Convergence) break;
        }

        // Normalize to [0.5, 2.0] range
        var maxPr = pr.Max();
        var minPr = pr.Min();
        var range = maxPr - minPr;
        for (int i = 0; i < N; i++)
        {
            var normalized = range > 0 ? (pr[i] - minPr) / range * 1.5 + 0.5 : 1.0;
            _ratings[idxToId[i]] = normalized;
        }

        // Estimate home advantage
        if (played.Count > 0)
        {
            var homeWinRatio = (double)played.Count(m => m.Result == "1") /
                               Math.Max(1, played.Count(m => m.Result is "1" or "2"));
            _homeAdvantage = Math.Clamp(homeWinRatio - 0.45, 0.05, 0.35);
        }

        return Task.CompletedTask;
    }

    public Task<PredictionResult> PredictAsync(MatchPredictionInput input)
    {
        var homeRating = _ratings.GetValueOrDefault(input.Match.HomeTeamId, 1.0);
        var awayRating = _ratings.GetValueOrDefault(input.Match.AwayTeamId, 1.0);

        var homeEffective = homeRating + _homeAdvantage;

        // Logistic transform: P(home) = 1 / (1 + exp(-k * (home - away)))
        var diff = homeEffective - awayRating;
        var pHome = 1.0 / (1.0 + Math.Exp(-3.0 * diff));
        var pAway = 1.0 / (1.0 + Math.Exp(3.0 * (diff + 0.1)));
        var pDraw = 1.0 - pHome - pAway;
        if (pDraw < 0) { var t = pHome + pAway; pHome /= t; pAway /= t; pDraw = 0; }

        (pHome, pDraw, pAway) = MathUtils.NormalizeProbs(pHome, pDraw, pAway);

        var homeXg = Math.Clamp(homeEffective * 0.9, 0.2, 4.0);
        var awayXg = Math.Clamp(awayRating * 0.8, 0.2, 3.5);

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
                ["pagerank_home"] = Math.Round(homeRating, 4),
                ["pagerank_away"] = Math.Round(awayRating, 4),
                ["home_advantage"] = Math.Round(_homeAdvantage, 3),
                ["damping"] = Damping,
            }
        });
    }
}
