using Sportoto.Core.Models;

namespace Sportoto.Core.Interfaces;

/// <summary>
/// Base repository interface with common CRUD operations.
/// </summary>
/// <typeparam name="T">Entity type.</typeparam>
public interface IRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id);
    Task<IReadOnlyList<T>> GetAllAsync();
    Task<int> AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(int id);
}

/// <summary>
/// Match-specific repository operations.
/// </summary>
public interface IMatchRepository : IRepository<Match>
{
    Task<IReadOnlyList<Match>> GetByWeekAsync(int week, string season);
    Task<IReadOnlyList<Match>> GetBySeasonAsync(string season);
    Task<IReadOnlyList<Match>> GetUnplayedByWeekAsync(int week, string season);
    Task<IReadOnlyList<Match>> GetPlayedByWeekAsync(int week, string season);
    Task<Match?> GetByFotmobIdAsync(int fotmobMatchId);
}

/// <summary>
/// Team-specific repository operations.
/// </summary>
public interface ITeamRepository : IRepository<Team>
{
    Task<Team?> GetByNameAsync(string name);
    Task<Team?> GetByFotmobIdAsync(int fotmobTeamId);
}

/// <summary>
/// Prediction-specific repository operations.
/// </summary>
public interface IPredictionRepository : IRepository<Prediction>
{
    Task<IReadOnlyList<Prediction>> GetByMatchAsync(int matchId);
    Task<IReadOnlyList<Prediction>> GetByModelAsync(int modelId);
    Task<IReadOnlyList<Prediction>> GetByWeekAsync(int week, string season);
    Task<double> GetAccuracyAsync(int modelId, string season);
}

/// <summary>
/// Backtest run repository.
/// </summary>
public interface IBacktestRunRepository : IRepository<BacktestRun>
{
    Task<IReadOnlyList<BacktestRun>> GetBySeasonAsync(string season);
    Task<IReadOnlyList<BacktestRun>> GetByModelAsync(int modelId);
}

/// <summary>
/// Team rating time-series repository.
/// </summary>
public interface ITeamRatingRepository : IRepository<TeamRating>
{
    Task<IReadOnlyList<TeamRating>> GetByTeamAsync(int teamId, string ratingSystem);
    Task<TeamRating?> GetLatestByTeamAsync(int teamId, string ratingSystem);
}
