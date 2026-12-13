using ArticleMonitor.Application.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.Sources.InfoMoney;

public static class DependencyInjection
{
    public static IServiceCollection AddInfoMoneySource(this IServiceCollection services)
    {
        services.AddSingleton<ISourceModule, InfoMoneySourceModule>();
        return services;
    }
}
