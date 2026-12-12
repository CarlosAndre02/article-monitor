using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.BbcBrasil;

public static class DependencyInjection
{
    public static IServiceCollection AddBbcBrasilSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, BbcBrasilSourceModule>();
        return services;
    }
}
