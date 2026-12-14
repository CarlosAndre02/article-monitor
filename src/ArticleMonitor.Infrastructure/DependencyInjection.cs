using System.Net;
using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Channels;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Http;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Pages;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Retention;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Application.Search;
using ArticleMonitor.Infrastructure.Http;
using ArticleMonitor.Infrastructure.Http.Robots;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.Infrastructure.Persistence.Queries;
using ArticleMonitor.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ArticleMonitor";

    /// <summary>
    /// Persistence, the HTTP pipeline the collector reads the sources through and the text analyzer of the score.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddPersistence(configuration)
            .AddCollectorHttp()
            .AddSingleton<ITextAnalyzer, LuceneTextAnalyzer>();

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is missing. Set it with user-secrets "
                + $"or the ConnectionStrings__{ConnectionStringName} environment variable.");

        services.AddDbContext<ArticleMonitorDbContext>(options => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
            // A retry that recovers is still a database outage; at its default level the Warning filter hides it.
            .ConfigureWarnings(warnings => warnings.Log((CoreEventId.ExecutionStrategyRetrying, LogLevel.Warning))));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ArticleMonitorDbContext>());
        services.AddScoped<ISourceRepository, SourceRepository>();
        services.AddScoped<IArticleRepository, ArticleRepository>();
        services.AddScoped<ICollectionRunRepository, CollectionRunRepository>();
        services.AddScoped<IArticleQueries, ArticleQueries>();
        services.AddScoped<IKeywordRepository, KeywordRepository>();
        services.AddScoped<IKeywordQueries, KeywordQueries>();
        services.AddScoped<IRelevantArticleQueries, RelevantArticleQueries>();
        services.AddScoped<IKeywordChannelRepository, KeywordChannelRepository>();
        services.AddScoped<IOperationsQueries, OperationsQueries>();
        services.AddScoped<IScoreRepository, ScoreRepository>();
        services.AddScoped<IEmbeddingRepository, EmbeddingRepository>();
        services.AddScoped<IRetentionRepository, RetentionRepository>();
        return services;
    }

    private static IServiceCollection AddCollectorHttp(this IServiceCollection services)
    {
        services.AddOptions<CollectorHttpOptions>()
            .BindConfiguration(CollectorHttpOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<HostRateLimiter>();
        services.AddSingleton<RobotsTxtCache>();
        services.AddTransient<RedirectHandler>();
        services.AddTransient<HttpsOnlyHandler>();
        services.AddTransient<RobotsTxtHandler>();
        services.AddTransient<HostRateLimitHandler>();

        // Outer to inner: each redirect hop goes through every handler below it; robots.txt is checked once per
        // hop, retries happen inside it, and every attempt (retries included) waits for its turn on the host.
        var collector = services.AddHttpClient(CollectorHttp.ClientName).WithCollectorDefaults();
        collector.AddHttpMessageHandler<RedirectHandler>();
        collector.AddHttpMessageHandler<HttpsOnlyHandler>();
        collector.AddHttpMessageHandler<RobotsTxtHandler>();
        collector.AddStandardResilienceHandler().SelectPipelineByAuthority();
        collector.AddHttpMessageHandler<HostRateLimitHandler>();

        var robots = services.AddHttpClient(RobotsTxtCache.HttpClientName).WithCollectorDefaults();
        robots.AddHttpMessageHandler<RedirectHandler>();
        robots.AddHttpMessageHandler<HttpsOnlyHandler>();
        robots.AddStandardResilienceHandler().SelectPipelineByAuthority();
        robots.AddHttpMessageHandler<HostRateLimitHandler>();

        services.AddSingleton<IPageFetcher, PageFetcher>();
        return services;
    }

    private static IHttpClientBuilder WithCollectorDefaults(this IHttpClientBuilder builder) =>
        builder
            .ConfigureHttpClient((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<CollectorHttpOptions>>().Value;
                client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
                client.MaxResponseContentBufferSize = options.MaxResponseBytes;
            })
            // Some sources (e.g. G1) send gzip even when it is not requested.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                // RedirectHandler follows them, through the whole pipeline.
                AllowAutoRedirect = false,
                // A proxy would make the connector check the proxy's address instead of the source's.
                UseProxy = false,
                ConnectCallback = PublicNetworkConnector.ConnectAsync,
            });
}
