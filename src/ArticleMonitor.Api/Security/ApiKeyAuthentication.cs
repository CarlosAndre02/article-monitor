using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using ArticleMonitor.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Api.Security;

/// <summary>
/// The API is reached by its clients (the Discord bot) with a key they share with it. Every endpoint requires it,
/// including the ones added later, because authentication is the fallback policy.
/// </summary>
internal static class ApiKeyAuthentication
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = ApiHeaders.ApiKey;

    public static IServiceCollection AddApiKeyAuthentication(this IServiceCollection services)
    {
        services.AddOptions<ApiKeyOptions>()
            .BindConfiguration(ApiKeyOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(SchemeName, configureOptions: null);

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }
}

internal sealed class ApiKeyOptions
{
    public const string SectionName = "Api";

    /// <summary>Shared with the clients. Long enough that guessing it is not an option.</summary>
    [Required]
    [MinLength(32)]
    public string Key { get; set; } = string.Empty;
}

internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IOptions<ApiKeyOptions> apiKey)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
    private static readonly ClaimsPrincipal Client =
        new(new ClaimsIdentity(authenticationType: ApiKeyAuthentication.SchemeName));

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthentication.HeaderName, out var provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        var result = provided.Count == 1 && Matches(provided.ToString())
            ? AuthenticateResult.Success(new AuthenticationTicket(Client, ApiKeyAuthentication.SchemeName))
            : AuthenticateResult.Fail("Invalid API key.");

        return Task.FromResult(result);
    }

    // Comparing hashes in fixed time reveals neither the key length nor how many leading characters matched.
    private bool Matches(string provided) =>
        CryptographicOperations.FixedTimeEquals(Hash(provided), Hash(apiKey.Value.Key));

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
