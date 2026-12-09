using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Collection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application;

public static class DependencyInjection
{
    /// <summary>Use cases of the scheduled collection. Needs the <c>Collector</c> configuration.</summary>
    public static IServiceCollection AddCollection(this IServiceCollection services)
    {
        services.AddOptions<CollectionOptions>()
            .BindConfiguration(CollectionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ScheduleOptions>()
            .BindConfiguration(ScheduleOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                schedule => schedule.TryCreateSchedule(out _),
                "Collector:Schedule needs valid HH:mm times and time zone.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(CreateSchedule);
        services.AddSingleton<SourceModuleCatalog>();
        services.AddSingleton<ICollectionCycle, CollectionCycle>();

        services.AddScoped<CollectSource>();
        services.AddScoped<SourceHarvester>();
        services.AddScoped<ArticleIngestor>();
        services.AddScoped<ArticleContentReader>();

        return services;
    }

    public static IServiceCollection AddKeywords(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<KeywordRegistry>();
        return services;
    }

    /// <summary>Term cloud generation, run by the worker. Needs an <see cref="ITermCloudGenerator"/>.</summary>
    public static IServiceCollection AddTermCloudGeneration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITermCloudGeneration, TermCloudGeneration>();
        return services;
    }

    /// <summary>
    /// Lexical scoring, run by the worker. Needs <see cref="AddCollection"/> (the retention window) and an
    /// <see cref="ITextAnalyzer"/>.
    /// </summary>
    public static IServiceCollection AddLexicalScoring(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILexicalScoring, LexicalScoring>();
        return services;
    }

    private static CollectionSchedule CreateSchedule(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<ScheduleOptions>>().Value;
        return options.TryCreateSchedule(out var schedule)
            ? schedule
            : throw new InvalidOperationException("Collector:Schedule is invalid.");
    }
}
