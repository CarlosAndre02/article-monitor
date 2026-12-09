namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// An article's analyzed tokens, by field. A missing lead or body is an empty field: an article with partial
/// content scores by what it has. Each field is indexed once, so looking up a term costs the same however long the
/// text is.
/// </summary>
public sealed class ScoringText
{
    private readonly IReadOnlyList<string>[] _fields;
    private readonly Dictionary<string, List<int>>[] _starts;

    public ScoringText(IReadOnlyList<string> title, IReadOnlyList<string> lead, IReadOnlyList<string> body)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(body);

        _fields = [title, lead, body];
        _starts = [.. _fields.Select(Index)];
    }

    public TermMatch Find(ScoringTerm term)
    {
        ArgumentNullException.ThrowIfNull(term);
        return new TermMatch(
            term.Term, Count(TextField.Title, term.Tokens), Count(TextField.Lead, term.Tokens),
            Count(TextField.Body, term.Tokens));
    }

    private int Count(TextField field, IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0 || !_starts[(int)field].TryGetValue(tokens[0], out var starts)) return 0;

        var text = _fields[(int)field];
        return starts.Count(start => FollowsAt(text, start, tokens));
    }

    private static bool FollowsAt(IReadOnlyList<string> text, int start, IReadOnlyList<string> tokens) =>
        start + tokens.Count <= text.Count
        && Enumerable.Range(1, tokens.Count - 1).All(offset => text[start + offset] == tokens[offset]);

    private static Dictionary<string, List<int>> Index(IReadOnlyList<string> tokens)
    {
        var starts = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var position = 0; position < tokens.Count; position++)
        {
            if (!starts.TryGetValue(tokens[position], out var positions))
            {
                positions = [];
                starts[tokens[position]] = positions;
            }

            positions.Add(position);
        }

        return starts;
    }
}
