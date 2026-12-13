namespace ArticleMonitor.Sources.Tests;

/// <summary>Reads the synthetic fixtures each module keeps in its own <c>&lt;Module&gt;/Fixtures</c> folder.</summary>
internal static class SourceFixtures
{
    public static string Read(string module, string name) => File.ReadAllText(PathOf(module, name));

    public static bool Exists(string module, string name) => File.Exists(PathOf(module, name));

    private static string PathOf(string module, string name) =>
        Path.Combine(AppContext.BaseDirectory, module, "Fixtures", name);
}
