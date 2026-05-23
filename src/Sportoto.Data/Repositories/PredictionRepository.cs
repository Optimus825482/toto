using Dapper;
using Sportoto.Core.Models;
using Sportoto.Core.Interfaces;

namespace Sportoto.Data.Repositories;

public class PredictionRepository : BaseRepository<Prediction>, IPredictionRepository
{
    public PredictionRepository(string connectionString) : base(connectionString) { }

    public async Task<Prediction?> GetByIdAsync(int id)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Prediction>(
            "SELECT * FROM predictions WHERE id = @Id", new { Id = id });
    }

    public async Task<IReadOnlyList<Prediction>> GetAllAsync()
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Prediction>(
            "SELECT * FROM predictions ORDER BY created_at DESC");
        return list.ToList();
    }

    public async Task<int> AddAsync(Prediction entity)
    {
        using var conn = CreateConnection();
        return await conn.QuerySingleAsync<int>(@"
            INSERT INTO predictions (match_id, model_id, prob_home, prob_draw, prob_away,
                predicted_result, confidence, home_expected_goals, away_expected_goals,
                was_correct, prob_over25, prob_under25, prob_btts, score_matrix)
            VALUES (@MatchId, @ModelId, @ProbHome, @ProbDraw, @ProbAway,
                @PredictedResult, @Confidence, @HomeExpectedGoals, @AwayExpectedGoals,
                @WasCorrect, @ProbOver25, @ProbUnder25, @ProbBtts, @ScoreMatrix::jsonb)
            RETURNING id", entity);
    }

    public async Task UpdateAsync(Prediction entity)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync(@"
            UPDATE predictions SET prob_home=@ProbHome, prob_draw=@ProbDraw, prob_away=@ProbAway,
                predicted_result=@PredictedResult, confidence=@Confidence,
                home_expected_goals=@HomeExpectedGoals, away_expected_goals=@AwayExpectedGoals,
                was_correct=@WasCorrect, prob_over25=@ProbOver25, prob_under25=@ProbUnder25,
                prob_btts=@ProbBtts, score_matrix=@ScoreMatrix::jsonb
            WHERE id=@Id", entity);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync("DELETE FROM predictions WHERE id=@Id", new { Id = id });
    }

    public async Task<IReadOnlyList<Prediction>> GetByMatchAsync(int matchId)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Prediction>(
            "SELECT * FROM predictions WHERE match_id = @MatchId ORDER BY created_at DESC",
            new { MatchId = matchId });
        return list.ToList();
    }

    public async Task<IReadOnlyList<Prediction>> GetByModelAsync(int modelId)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Prediction>(
            "SELECT * FROM predictions WHERE model_id = @ModelId ORDER BY created_at DESC",
            new { ModelId = modelId });
        return list.ToList();
    }

    public async Task<IReadOnlyList<Prediction>> GetByWeekAsync(int week, string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Prediction>(@"
            SELECT p.* FROM predictions p
            JOIN matches m ON p.match_id = m.id
            WHERE m.week = @Week AND m.season = @Season
            ORDER BY m.match_order", new { Week = week, Season = season });
        return list.ToList();
    }

    public async Task<double> GetAccuracyAsync(int modelId, string season)
    {
        using var conn = CreateConnection();
        return await conn.QuerySingleAsync<double>(@"
            SELECT COALESCE(
                (SELECT COUNT(*)::float / NULLIF(COUNT(*), 0)
                 FROM predictions p
                 JOIN matches m ON p.match_id = m.id
                 WHERE p.model_id = @ModelId AND m.season = @Season AND p.was_correct = true), 0)",
            new { ModelId = modelId, Season = season });
    }
}

public class BacktestRunRepository : BaseRepository<BacktestRun>, IBacktestRunRepository
{
    public BacktestRunRepository(string connectionString) : base(connectionString) { }

    public async Task<BacktestRun?> GetByIdAsync(int id)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<BacktestRun>(
            "SELECT * FROM backtest_runs WHERE id = @Id", new { Id = id });
    }

    public async Task<IReadOnlyList<BacktestRun>> GetAllAsync()
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<BacktestRun>(
            "SELECT * FROM backtest_runs ORDER BY created_at DESC");
        return list.ToList();
    }

    public async Task<int> AddAsync(BacktestRun entity)
    {
        using var conn = CreateConnection();
        return await conn.QuerySingleAsync<int>(@"
            INSERT INTO backtest_runs (model_id, season, start_week, end_week, parameters,
                total_matches, accuracy, rps_score, brier_score, roi_percent, log_loss,
                calibration_error, duration_seconds)
            VALUES (@ModelId, @Season, @StartWeek, @EndWeek, @Parameters::jsonb,
                @TotalMatches, @Accuracy, @RpsScore, @BrierScore, @RoiPercent, @LogLoss,
                @CalibrationError, @DurationSeconds)
            RETURNING id", entity);
    }

    public async Task UpdateAsync(BacktestRun entity)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync(@"
            UPDATE backtest_runs SET total_matches=@TotalMatches, accuracy=@Accuracy,
                rps_score=@RpsScore, brier_score=@BrierScore, roi_percent=@RoiPercent,
                log_loss=@LogLoss, calibration_error=@CalibrationError,
                duration_seconds=@DurationSeconds
            WHERE id=@Id", entity);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync("DELETE FROM backtest_runs WHERE id=@Id", new { Id = id });
    }

    public async Task<IReadOnlyList<BacktestRun>> GetBySeasonAsync(string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<BacktestRun>(
            "SELECT * FROM backtest_runs WHERE season = @Season ORDER BY created_at DESC",
            new { Season = season });
        return list.ToList();
    }

    public async Task<IReadOnlyList<BacktestRun>> GetByModelAsync(int modelId)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<BacktestRun>(
            "SELECT * FROM backtest_runs WHERE model_id = @ModelId ORDER BY created_at DESC",
            new { ModelId = modelId });
        return list.ToList();
    }
}

public class TeamRatingRepository : BaseRepository<TeamRating>, ITeamRatingRepository
{
    public TeamRatingRepository(string connectionString) : base(connectionString) { }

    public async Task<TeamRating?> GetByIdAsync(int id)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<TeamRating>(
            "SELECT * FROM team_ratings WHERE id = @Id", new { Id = id });
    }

    public async Task<IReadOnlyList<TeamRating>> GetAllAsync()
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<TeamRating>(
            "SELECT * FROM team_ratings ORDER BY season DESC, week DESC");
        return list.ToList();
    }

    public async Task<int> AddAsync(TeamRating entity)
    {
        using var conn = CreateConnection();
        return await conn.QuerySingleAsync<int>(@"
            INSERT INTO team_ratings (team_id, rating_system, rating, rd, volatility, week, season)
            VALUES (@TeamId, @RatingSystem, @Rating, @Rd, @Volatility, @Week, @Season)
            RETURNING id", entity);
    }

    public async Task UpdateAsync(TeamRating entity)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync(@"
            UPDATE team_ratings SET rating=@Rating, rd=@Rd, volatility=@Volatility
            WHERE id=@Id", entity);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync("DELETE FROM team_ratings WHERE id=@Id", new { Id = id });
    }

    public async Task<IReadOnlyList<TeamRating>> GetByTeamAsync(int teamId, string ratingSystem)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<TeamRating>(
            "SELECT * FROM team_ratings WHERE team_id = @TeamId AND rating_system = @RatingSystem ORDER BY season, week",
            new { TeamId = teamId, RatingSystem = ratingSystem });
        return list.ToList();
    }

    public async Task<TeamRating?> GetLatestByTeamAsync(int teamId, string ratingSystem)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<TeamRating>(@"
            SELECT * FROM team_ratings
            WHERE team_id = @TeamId AND rating_system = @RatingSystem
            ORDER BY season DESC, week DESC LIMIT 1",
            new { TeamId = teamId, RatingSystem = ratingSystem });
    }
}
