using System.Diagnostics;
using System.Globalization;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Worker.Commands;

/// <summary>
/// <c>cloud "keyword" ["description"]</c>: asks the configured LLM for a term cloud and prints it, without storing
/// anything. Used to compare models: <c>--Llm:Provider=...</c> and <c>--Llm:Model=...</c> pick the one asked.
/// </summary>
internal static class CloudCommand
{
    public const string Name = "cloud";

    public const int Success = 0;
    public const int UsageError = 2;
    public const int GenerationError = 1;

    // Configuration switches (--Llm:Model=...) go to the host, not to the command.
    private const string SwitchPrefix = "--";

    private static readonly string Usage =
        $"Usage: {Name} \"keyword\" [\"description\"] [--Llm:Provider=Ollama|Anthropic] [--Llm:Model=<model>]";

    public static bool IsInvoked(string[] args) => args is [Name, ..];

    public static async Task<int> RunAsync(
        IServiceProvider services, string[] args, TextWriter output, TextWriter error)
    {
        if (!TryParse(args, out var keyword, out var description))
        {
            await error.WriteLineAsync(Usage);
            return UsageError;
        }

        var generator = services.GetRequiredService<ITermCloudGenerator>();
        var started = Stopwatch.GetTimestamp();
        try
        {
            var generated = await generator.GenerateAsync(keyword, description, CancellationToken.None);
            Write(output, keyword, generated, Stopwatch.GetElapsedTime(started));
            return Success;
        }
        catch (TermCloudGenerationException exception)
        {
            await error.WriteLineAsync($"Generation failed ({exception.Reason}): {exception.Message}");
            return GenerationError;
        }
    }

    public static bool TryParse(string[] args, out KeywordText keyword, out KeywordDescription? description)
    {
        keyword = null!;
        description = null;

        var positional = args.Skip(1).Where(arg => !arg.StartsWith(SwitchPrefix, StringComparison.Ordinal)).ToList();
        if (positional.Count is < 1 or > 2 || !KeywordText.TryCreate(positional[0], out var text)) return false;
        if (positional.Count == 2 && !KeywordDescription.TryCreate(positional[1], out description)) return false;

        keyword = text;
        return true;
    }

    /// <summary>The terms as the model sent them, then whether they make a valid cloud.</summary>
    public static void Write(TextWriter output, KeywordText keyword, GeneratedTerms generated, TimeSpan elapsed)
    {
        output.WriteLine($"{keyword.Value} · {generated.Model} · {elapsed.TotalSeconds:0.0} s");
        foreach (var candidate in generated.Candidates)
        {
            var weight = candidate.Weight?.ToString("0.00", CultureInfo.InvariantCulture) ?? "    ";
            output.WriteLine($"{candidate.Kind,-9} {weight}  {TerminalText.Safe(candidate.Term ?? "(empty)")}");
        }

        output.WriteLine(TermCloud.TryCreate(keyword, generated.Candidates, out var cloud)
            ? $"Valid cloud: {cloud.Terms.Count} terms."
            : "Invalid cloud: a term is empty or too long, a weight is out of range, or no positive term is left.");
    }
}
