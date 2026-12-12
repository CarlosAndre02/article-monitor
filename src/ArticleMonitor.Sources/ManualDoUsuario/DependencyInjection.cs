using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.ManualDoUsuario;

public static class DependencyInjection
{
    public static IServiceCollection AddManualDoUsuarioSource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, ManualDoUsuarioSourceModule>();
        return services;
    }
}
