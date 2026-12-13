using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.OAntagonista;

public static class DependencyInjection
{
    public static IServiceCollection AddOAntagonistaSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, OAntagonistaSourceModule>();
        return services;
    }
}
