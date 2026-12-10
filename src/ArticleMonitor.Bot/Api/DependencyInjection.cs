using System.ComponentModel.DataAnnotations;
using ArticleMonitor.Contracts;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Bot.Api;

internal sealed class ArticleMonitorApiOptions
{
    public const string SectionName = "ArticleMonitorApi";

    /// <summary>HTTPS, unless the API runs on the same machine: the key goes in every request.</summary>
    [Required]
    public Uri? BaseUrl { get; set; }

    /// <summary>The API's <c>Api:Key</c>.</summary>
    [Required]
    [MinLength(32)]
    public string Key { get; set; } = string.Empty;

    public bool HasSafeBaseUrl() =>
        BaseUrl is { IsAbsoluteUri: true } url
        && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback));
}

internal static class DependencyInjection
{
    // Under the 15 minutes a deferred interaction allows, and short enough for someone waiting on Discord.
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(12);

    public static IServiceCollection AddArticleMonitorApi(this IServiceCollection services)
    {
        services.AddOptions<ArticleMonitorApiOptions>()
            .BindConfiguration(ArticleMonitorApiOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                options => options.HasSafeBaseUrl(),
                "ArticleMonitorApi:BaseUrl must be an absolute HTTPS URL, or HTTP on this machine.")
            .ValidateOnStart();

        services.AddHttpClient<ArticleMonitorApiClient>(Configure)
            .AddStandardResilienceHandler(resilience =>
            {
                // A POST or DELETE sent twice is not the same as once: a retried registration would answer 409.
                resilience.Retry.DisableForUnsafeHttpMethods();
                resilience.AttemptTimeout.Timeout = AttemptTimeout;
                resilience.TotalRequestTimeout.Timeout = TotalTimeout;
            });

        return services;
    }

    private static void Configure(IServiceProvider services, HttpClient http)
    {
        var options = services.GetRequiredService<IOptions<ArticleMonitorApiOptions>>().Value;

        // The routes are relative: without the trailing slash, the base's last segment would be dropped.
        http.BaseAddress = new Uri(options.BaseUrl!.AbsoluteUri.TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Add(ApiHeaders.ApiKey, options.Key);
    }
}
