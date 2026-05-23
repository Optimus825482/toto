using Microsoft.Extensions.DependencyInjection;
using Sportoto.Core.Interfaces;
using Sportoto.Data.Repositories;
using Sportoto.Data.Services;

namespace Sportoto.Data;

/// <summary>
/// Extension methods for registering Sportoto.Data services in DI.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddSportotoData(
        this IServiceCollection services,
        string connectionString)
    {
        // Register repositories as singletons (Dapper is stateless)
        services.AddSingleton<ITeamRepository>(_ => new TeamRepository(connectionString));
        services.AddSingleton<IMatchRepository>(_ => new MatchRepository(connectionString));
        services.AddSingleton<IPredictionRepository>(_ => new PredictionRepository(connectionString));
        services.AddSingleton<IBacktestRunRepository>(_ => new BacktestRunRepository(connectionString));
        services.AddSingleton<ITeamRatingRepository>(_ => new TeamRatingRepository(connectionString));

        // Register scraper service
        services.AddSingleton<IScraperService, ScraperService>();

        return services;
    }
}
