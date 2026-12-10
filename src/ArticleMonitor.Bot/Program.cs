using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Hosting;
using ArticleMonitor.Bot.Observability;

const string ServiceName = "article-monitor-bot";

var builder = Host.CreateApplicationBuilder(args);

builder.AddTelemetry(ServiceName);

builder.Services
    .AddArticleMonitorApi()
    .AddDiscordBot();

await builder.Build().RunAsync();
