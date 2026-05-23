using Microsoft.Extensions.Logging;
using Dapper;
using Sportoto.Core.Interfaces;
using Sportoto.Data;
using Sportoto.Prediction;
using Sportoto.App.Views;
using Sportoto.App.ViewModels;
using Sportoto.App.Services;

namespace Sportoto.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Dapper: snake_case column names → PascalCase properties
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // PostgreSQL connection string
        const string connectionString =
            "Host=localhost;Port=5432;Database=sportoto;Username=postgres;Password=518518Erkan";

        // Register data layer
        builder.Services.AddSportotoData(connectionString);

        // Register prediction layer
        builder.Services.AddSportotoPrediction();

        // Register services
        builder.Services.AddTransient<PredictionPipeline>();

        // Register ViewModels
        builder.Services.AddTransient<MatchListViewModel>();
        builder.Services.AddTransient<PredictionViewModel>();
        builder.Services.AddTransient<CouponViewModel>();
        builder.Services.AddTransient<BacktestViewModel>();
        builder.Services.AddTransient<TeamAnalysisViewModel>();

        // Register pages
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<MatchListPage>();
        builder.Services.AddTransient<PredictionPage>();
        builder.Services.AddTransient<CouponPage>();
        builder.Services.AddTransient<BacktestPage>();
        builder.Services.AddTransient<TeamAnalysisPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
