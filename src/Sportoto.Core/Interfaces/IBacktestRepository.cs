using Sportoto.Core.Models;

namespace Sportoto.Core.Interfaces;

/// <summary>
/// Repository interface for backtest operations.
/// </summary>
public interface IBacktestRepository
{
    Task<BacktestRun> SaveBacktestRunAsync(BacktestRun run);
    Task<IReadOnlyList<BacktestRun>> GetBacktestRunsAsync(int limit = 20);
    Task<BacktestRun?> GetBacktestRunByIdAsync(int id);
}
