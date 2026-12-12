using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.MeioBit;

public static class DependencyInjection
{
    public static IServiceCollection AddMeioBitSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, MeioBitSourceModule>();
        return services;
    }
}
