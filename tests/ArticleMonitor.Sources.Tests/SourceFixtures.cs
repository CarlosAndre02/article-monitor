namespace ArticleMonitor.Sources.Tests;

/// <summary>Reads the synthetic fixtures each module keeps in its own <c>&lt;Module&gt;/Fixtures</c> folder.</summary>
internal static class SourceFixtures
{
    public static string Read(string module, string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, module, "Fixtures", name));
}
