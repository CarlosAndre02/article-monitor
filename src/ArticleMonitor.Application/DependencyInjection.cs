using ArticleMonitor.Application.Channels;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Retention;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Application.Search;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Collection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Use cases of the scheduled collection. Needs the <c>Collector</c> and <c>Retention</c> configurations: nothing
    /// older than the retention window is collected.
    /// </summary>
    public static IServiceCollection AddCollection(this IServiceCollection services)
    {
        services.AddOptions<CollectionOptions>()
            .BindConfiguration(CollectionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<RetentionOptions>()
            .BindConfiguration(RetentionOptions.SectionName)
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

    /// <summary>The search of the articles of a keyword, by the API. Needs the <c>Search</c> configuration.</summary>
    public static IServiceCollection AddArticleSearch(this IServiceCollection services)
    {
        services.AddOptions<SearchOptions>()
            .BindConfiguration(SearchOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<RelevantArticleSearch>();
        return services;
    }

    /// <summary>
    /// The channels each keyword's articles are sent to, by the API. Needs the <c>Channels</c> configuration.
    /// </summary>
    public static IServiceCollection AddKeywordChannels(this IServiceCollection services)
    {
        services.AddOptions<ChannelOptions>()
            .BindConfiguration(ChannelOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ChannelLinks>();
        services.AddScoped<ChannelDelivery>();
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
    /// Embedding of the keywords and articles, run by the worker. Needs an <see cref="ITextEmbedder"/>.
    /// </summary>
    public static IServiceCollection AddEmbeddingGeneration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IEmbeddingGeneration, EmbeddingGeneration>();
        return services;
    }

    /// <summary>
    /// Relevance scoring, run by the worker. Needs the <c>Relevance</c> configuration, an <see cref="ITextAnalyzer"/>
    /// and an <see cref="ITextEmbedder"/> (its model).
    /// </summary>
    public static IServiceCollection AddRelevanceScoring(this IServiceCollection services)
    {
        services.AddOptions<RelevanceOptions>()
            .BindConfiguration(RelevanceOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                options => options.TryCreateWeights(out _),
                "Relevance:SimilarityLow must be below Relevance:SimilarityHigh.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ScoringRule>();
        services.AddSingleton<IRelevanceScoring, RelevanceScoring>();
        return services;
    }

    /// <summary>
    /// The retention of the articles, run by the worker. Needs <see cref="AddCollection"/> (the <c>Retention</c>
    /// configuration) and <see cref="AddRelevanceScoring"/> (the rule the stored scores were made with).
    /// </summary>
    public static IServiceCollection AddArticleRetention(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IArticleRetention, ArticleRetention>();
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
