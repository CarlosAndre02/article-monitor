using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.AgenciaPublica;

public static class DependencyInjection
{
    public static IServiceCollection AddAgenciaPublicaSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, AgenciaPublicaSourceModule>();
        return services;
    }
}
