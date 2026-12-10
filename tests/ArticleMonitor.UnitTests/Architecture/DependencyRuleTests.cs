using System.Reflection;

namespace ArticleMonitor.UnitTests.Architecture;

/// <summary>
/// Checks the references compiled into each assembly. Projects are discovered from the build output, so a new
/// project is covered as soon as a host (Worker or API) references it.
/// </summary>
public class DependencyRuleTests
{
    private const string ProjectPrefix = "ArticleMonitor.";
    private const string DomainProject = "ArticleMonitor.Domain";
    private const string ApplicationProject = "ArticleMonitor.Application";
    private const string InfrastructureProject = "ArticleMonitor.Infrastructure";
    private const string SourcesProject = "ArticleMonitor.Sources";
    private const string ContractsProject = "ArticleMonitor.Contracts";
    private const string WorkerProject = "ArticleMonitor.Worker";
    private const string ApiProject = "ArticleMonitor.Api";
    private const string BotProject = "ArticleMonitor.Bot";
    private const string TestsProject = "ArticleMonitor.UnitTests";

    private static readonly string[] ApplicationLibraries =
    [
        "Microsoft.Extensions.Configuration.Abstractions",
        "Microsoft.Extensions.Configuration.Binder",
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Logging.Abstractions",
        "Microsoft.Extensions.Options",
        "Microsoft.Extensions.Options.ConfigurationExtensions",
        "Microsoft.Extensions.Options.DataAnnotations",
    ];

    private static readonly string[] Hosts = [WorkerProject, ApiProject, BotProject];

    public static TheoryData<string> LayersBelowTheHosts => new(ProjectNames().Except(Hosts));

    [Fact]
    public void Every_layer_is_checked()
    {
        var projects = ProjectNames();

        Assert.Superset(
            new HashSet<string>
            {
                DomainProject, ApplicationProject, InfrastructureProject, SourcesProject, ContractsProject, ApiProject,
                BotProject,
            },
            projects.ToHashSet());
    }

    [Theory]
    [MemberData(nameof(LayersBelowTheHosts))]
    public void Layers_only_reference_the_ones_they_may_depend_on(string project)
    {
        var references = ReferencesOf(project).Where(reference => reference.StartsWith(ProjectPrefix, Ordinal));

        Assert.Empty(references.Except(AllowedProjects(project)));
    }

    [Fact]
    public void Api_does_not_reach_the_news_sources() =>
        Assert.DoesNotContain(SourcesProject, ReferencesOf(ApiProject));

    // A client of the API, never of the core: a rule in the bot would be a rule the API does not enforce.
    [Fact]
    public void Bot_references_only_the_contracts() =>
        Assert.Equal(
            [ContractsProject],
            ReferencesOf(BotProject).Where(reference => reference.StartsWith(ProjectPrefix, Ordinal)));

    [Fact]
    public void Domain_depends_only_on_the_base_class_library() =>
        Assert.All(ReferencesOf(DomainProject), reference => Assert.StartsWith("System", reference, Ordinal));

    [Fact]
    public void Contracts_depend_only_on_the_base_class_library() =>
        Assert.All(ReferencesOf(ContractsProject), reference => Assert.StartsWith("System", reference, Ordinal));

    [Fact]
    public void Application_has_no_io_or_site_specific_library()
    {
        var external = ReferencesOf(ApplicationProject).Where(reference => reference != DomainProject).ToList();

        Assert.DoesNotContain(external, IsNetworkOrDatabaseLibrary);
        Assert.Empty(external.Where(reference => !reference.StartsWith("System", Ordinal))
            .Except(ApplicationLibraries));
    }

    private static string[] AllowedProjects(string project) => project switch
    {
        DomainProject or ContractsProject => [],
        ApplicationProject => [DomainProject],
        InfrastructureProject or SourcesProject => [ApplicationProject, DomainProject],
        _ => throw new InvalidOperationException($"Define the dependency rule of {project}."),
    };

    private static bool IsNetworkOrDatabaseLibrary(string reference) =>
        reference.StartsWith("System.Net.", Ordinal) || reference.StartsWith("System.Data", Ordinal);

    private static List<string> ProjectNames() =>
    [
        .. Directory.GetFiles(AppContext.BaseDirectory, $"{ProjectPrefix}*.dll")
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .Where(name => name != TestsProject)
            .Order(StringComparer.Ordinal),
    ];

    private static List<string> ReferencesOf(string project) =>
        [.. Assembly.Load(project).GetReferencedAssemblies().Select(reference => reference.Name!)];

    private const StringComparison Ordinal = StringComparison.Ordinal;
}
