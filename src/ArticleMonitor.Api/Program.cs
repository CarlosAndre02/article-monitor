using ArticleMonitor.Api.Channels;
using ArticleMonitor.Api.Documentation;
using ArticleMonitor.Api.Keywords;
using ArticleMonitor.Api.Operations;
using ArticleMonitor.Api.Search;
using ArticleMonitor.Api.Security;
using ArticleMonitor.Application;
using ArticleMonitor.Infrastructure;
using ArticleMonitor.Infrastructure.Observability;

const string ServiceName = "article-monitor-api";

// Requests carry a keyword and its description, a few KB at most; Kestrel's default is 30 MB.
const long MaxRequestBodyBytes = 16 * 1024;

var builder = WebApplication.CreateBuilder(args);

builder.AddTelemetry(ServiceName);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes);

builder.Services
    .AddKeywords()
    .AddArticleSearch()
    .AddKeywordChannels()
    .AddPersistence(builder.Configuration)
    .AddApiKeyAuthentication()
    .AddProblemDetails()
    .AddApiDocumentation();

var app = builder.Build();

// Unhandled errors and bare status codes (401, 404, 413) answer as ProblemDetails, never with a stack trace.
app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

app.MapKeywordEndpoints();
app.MapSearchEndpoints();
app.MapChannelEndpoints();
app.MapStatusEndpoints();
app.MapApiDocumentation();

await app.RunAsync();
