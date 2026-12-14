using ArticleMonitor.Application;
using ArticleMonitor.Infrastructure;
using ArticleMonitor.Infrastructure.Alerts;
using ArticleMonitor.Infrastructure.Embeddings;
using ArticleMonitor.Infrastructure.Llm;
using ArticleMonitor.Infrastructure.Observability;
using ArticleMonitor.Sources.AgenciaPublica;
using ArticleMonitor.Sources.BbcBrasil;
using ArticleMonitor.Sources.BrasilDeFato;
using ArticleMonitor.Sources.Common;
using ArticleMonitor.Sources.G1;
using ArticleMonitor.Sources.InfoMoney;
using ArticleMonitor.Sources.ManualDoUsuario;
using ArticleMonitor.Sources.MeioBit;
using ArticleMonitor.Sources.OAntagonista;
using ArticleMonitor.Worker;
using ArticleMonitor.Worker.Commands;

const string ServiceName = "article-monitor-worker";

var builder = Host.CreateApplicationBuilder(args);

builder.AddTelemetry(ServiceName);

builder.Services
    .AddCollection()
    .AddTermCloudGeneration()
    .AddEmbeddingGeneration()
    .AddRelevanceScoring()
    .AddArticleRetention()
    .AddInfrastructure(builder.Configuration)
    .AddLlm()
    .AddEmbeddings()
    .AddOpsAlerts()
    .AddSourcesCommon()
    .AddG1Source()
    .AddBbcBrasilSource()
    .AddBrasilDeFatoSource()
    .AddAgenciaPublicaSource()
    .AddMeioBitSource()
    .AddManualDoUsuarioSource()
    .AddInfoMoneySource()
    .AddOAntagonistaSource();

if (ArticlesCommand.IsInvoked(args))
{
    using var host = builder.Build();
    return await ArticlesCommand.RunAsync(host.Services, args, Console.Out, Console.Error);
}

if (CloudCommand.IsInvoked(args))
{
    using var host = builder.Build();
    return await CloudCommand.RunAsync(host.Services, args, Console.Out, Console.Error);
}

if (ScoreCommand.IsInvoked(args))
{
    using var host = builder.Build();
    return await ScoreCommand.RunAsync(host.Services, args, Console.Out, Console.Error);
}

builder.Services.AddHostedService<CollectionScheduler>();
builder.Services.AddHostedService<TermCloudWorker>();
builder.Services.AddHostedService<EmbeddingWorker>();
builder.Services.AddHostedService<ScoringWorker>();
builder.Services.AddHostedService<RetentionWorker>();
builder.Services.AddHostedService<DatabaseSizeWorker>();

await builder.Build().RunAsync();
return 0;
