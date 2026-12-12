using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.BrasilDeFato;

public static class DependencyInjection
{
    public static IServiceCollection AddBrasilDeFatoSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, BrasilDeFatoSourceModule>();
        return services;
    }
}
