using ArticleMonitor.Application.Scoring;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Analysis.Miscellaneous;
using Lucene.Net.Analysis.Pt;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Util;

namespace ArticleMonitor.Infrastructure.Text;

/// <summary>
/// Lucene analyzers, kept to tokenizing and normalizing (ADR 0006). Stop words are kept: dropping them would break
/// terms such as "Banco do Brasil". Analyzers are thread-safe, so one instance serves the whole process.
/// </summary>
internal sealed class LuceneTextAnalyzer : ITextAnalyzer, IDisposable
{
    private const LuceneVersion Version = LuceneVersion.LUCENE_48;
    private const string PortuguesePrefix = "pt";
    private const string FieldName = "text";

    private readonly Analyzer _portuguese = Create(stem: stream => new PortugueseLightStemFilter(stream));

    // No stemmer for languages without a source yet: the cloud is generated in Portuguese only.
    private readonly Analyzer _other = Create(stem: stream => stream);

    public IReadOnlyList<string> Analyze(string text, string language)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(language);
        if (string.IsNullOrWhiteSpace(text)) return [];

        using var stream = AnalyzerFor(language).GetTokenStream(FieldName, text);
        var term = stream.AddAttribute<ICharTermAttribute>();
        var tokens = new List<string>();

        stream.Reset();
        while (stream.IncrementToken()) tokens.Add(term.ToString());
        stream.End();

        return tokens;
    }

    public void Dispose()
    {
        _portuguese.Dispose();
        _other.Dispose();
    }

    private Analyzer AnalyzerFor(string language) =>
        language.StartsWith(PortuguesePrefix, StringComparison.OrdinalIgnoreCase) ? _portuguese : _other;

    // The stemmer runs before the accents are removed: its rules match accented suffixes, so folding first would
    // make "eleições" and "eleição" differ.
    private static Analyzer Create(Func<TokenStream, TokenStream> stem) =>
        Analyzer.NewAnonymous((_, reader) =>
        {
            var tokenizer = new StandardTokenizer(Version, reader);
            var stream = new ASCIIFoldingFilter(stem(new LowerCaseFilter(Version, tokenizer)));
            return new TokenStreamComponents(tokenizer, stream);
        });
}
