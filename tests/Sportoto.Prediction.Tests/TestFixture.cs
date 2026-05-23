using Microsoft.Extensions.DependencyInjection;
using Sportoto.Prediction.Tests;

namespace Sportoto.Prediction;

public class TestFixture
{
    public ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddSportotoPrediction();
        return services.BuildServiceProvider();
    }
}
