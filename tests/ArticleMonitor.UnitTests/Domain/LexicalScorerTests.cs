using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using CsCheck;

namespace ArticleMonitor.UnitTests.Domain;

/// <summary>
/// The texts are already tokens (lower case, no accents, no stemming): the analyzer has its own tests, and here only
/// the rule is under test. The expected values follow from the documented formula (docs/features/score-lexical.md).
/// </summary>
public class LexicalScorerTests
{
    private static readonly ScoringTerm[] Inflation =
    [
        ScoringTerm.ForKeyword("inflação", ["inflacao"]),
        Term("IPCA", TermKind.Synonym, 0.9m),
        Term("Selic", TermKind.Related, 0.6m),
        Term("Copom", TermKind.Related, 0.6m),
        Term("juros", TermKind.Related, 0.5m),
        Term("economia", TermKind.Generic, 0.1m),
        Term("Banco Central", TermKind.Related, 0.6m),
    ];

    private static readonly ScoringTerm[] Jaguar =
    [
        ScoringTerm.ForKeyword("Jaguar", ["jaguar"]),
        Term("SUV", TermKind.Generic, 0.2m),
        Term("elétrico", TermKind.Generic, 0.1m),
        Term("onça", TermKind.Negative, null),
    ];

    [Fact]
    public void Terms_in_the_title_lead_and_body_add_up_with_where_each_appeared()
    {
        var score = Score(
            Inflation,
            title: "ipca sobe em novembro",
            lead: "alta dos juros pressiona precos",
            body: "o ipca acumulado ipca do ano ipca segundo o copom e o copom");

        Assert.Equal(0.94m, score.Value);
        Assert.Equal(
            [new TermMatch("IPCA", 1, 0, 3), new TermMatch("juros", 0, 1, 0), new TermMatch("Copom", 0, 0, 2)],
            score.Matches);
    }

    [Fact]
    public void A_generic_term_in_a_footer_link_is_noise_and_not_stored()
    {
        var score = Score(Inflation, title: "time vence o classico", body: "leia tambem economia cresce");

        Assert.Equal(0.03m, score.Value);
        Assert.False(score.IsStored);
    }

    [Fact]
    public void Related_terms_only_in_the_body_give_a_borderline_score() =>
        Assert.Equal(0.35m, Score(Inflation, title: "bolsa fecha em alta", body: "juros juros juros e selic").Value);

    [Fact]
    public void Distinct_terms_count_more_than_one_term_repeated()
    {
        var repeated = Score(Inflation, title: "mercado", body: "juros juros juros juros juros");
        var distinct = Score(Inflation, title: "mercado", body: "juros selic copom");

        Assert.Equal((0.20m, 0.45m), (repeated.Value, distinct.Value));
    }

    [Theory]
    [InlineData("a inflacao desacelera", "")]
    [InlineData("governo anuncia medidas", "a inflacao desacelerou")]
    public void The_keyword_alone_in_the_title_or_lead_is_worth_the_floor(string title, string lead) =>
        Assert.Equal((decimal)LexicalScorer.KeywordInHeadlineFloor, Score(Inflation, title, lead).Value);

    [Fact]
    public void The_score_tells_whether_the_keyword_is_in_the_title_or_lead()
    {
        Assert.True(Score(Inflation, title: "ipca e inflacao sobem").KeywordInHeadline);
        Assert.True(Score(Inflation, title: "ipca sobe", lead: "a inflacao desacelerou").KeywordInHeadline);
        Assert.False(Score(Inflation, title: "ipca sobe", body: "a inflacao desacelerou").KeywordInHeadline);
        Assert.False(LexicalScore.None.KeywordInHeadline);
    }

    [Fact]
    public void The_keyword_only_in_the_body_has_no_floor() =>
        Assert.Equal(0.32m, Score(Inflation, title: "governo anuncia medidas", body: "fala sobre inflacao").Value);

    [Theory]
    [InlineData("onca pintada o jaguar brasileiro e flagrada", "")]
    [InlineData("jaguar flagrado no pantanal", "a onca foi vista perto do rio")]
    public void A_negative_term_in_the_title_or_lead_excludes_the_article(string title, string lead)
    {
        var score = Score(Jaguar, title, lead, body: "o jaguar suv eletrico");

        Assert.Equal(0m, score.Value);
        Assert.Empty(score.Matches);
    }

    [Fact]
    public void A_negative_term_only_in_the_body_is_ignored()
    {
        var score = Score(Jaguar, title: "jaguar lanca suv eletrico", body: "leia tambem onca e resgatada");

        Assert.Equal(0.85m, score.Value);
        Assert.DoesNotContain(score.Matches, match => match.Term == "onça");
    }

    [Fact]
    public void A_lead_only_article_scores_by_its_title_and_lead() =>
        Assert.Equal(0.81m, Score(Inflation, title: "ipca sobe", lead: "decisao do copom").Value);

    [Fact]
    public void An_article_without_lead_scores_by_its_title_and_body() =>
        Assert.Equal(0.77m, Score(Inflation, title: "ipca sobe", body: "decisao do copom").Value);

    [Fact]
    public void An_article_with_only_a_title_scores_by_it()
    {
        var score = Score(Inflation, title: "ipca sobe");

        Assert.Equal(0.72m, score.Value);
        Assert.Equal([new TermMatch("IPCA", 1, 0, 0)], score.Matches);
    }

    [Fact]
    public void A_multi_word_term_matches_only_its_words_in_a_row()
    {
        Assert.Empty(Score(Inflation, title: "mercado", body: "banco do brasil e o central").Matches);
        Assert.Equal(
            [new TermMatch("Banco Central", 0, 0, 1)],
            Score(Inflation, title: "mercado", body: "diretor do banco central").Matches);
    }

    [Fact]
    public void Nothing_found_scores_zero_and_is_not_stored()
    {
        var score = Score(Inflation, title: "time vence o classico", lead: "gol no fim", body: "torcida comemora");

        Assert.Equal((0m, false), (score.Value, score.IsStored));
        Assert.Empty(score.Matches);
    }

    [Fact]
    public void A_term_the_analyzer_left_without_tokens_never_matches()
    {
        var empty = ScoringTerm.For(KeywordTerm("x", TermKind.Synonym, 1m), []);

        Assert.Equal(0m, LexicalScorer.Score(Text("x", "x", "x"), [empty]).Value);
    }

    [Fact]
    public void The_score_stays_between_zero_and_one_and_more_evidence_never_lowers_it() =>
        Gen.Select(Words, Words, Words, Gen.Int[0, Vocabulary.Length - 1]).Sample(
            (title, lead, body, extra) =>
            {
                var before = LexicalScorer.Score(new ScoringText(title, lead, body), Inflation).Value;
                var after = LexicalScorer.Score(
                    new ScoringText(title, lead, [.. body, Vocabulary[extra]]), Inflation).Value;

                Assert.InRange(before, 0m, 1m);
                Assert.True(after >= before, $"{after} < {before}");
            },
            iter: 2_000);

    // Positive terms only: a negative one may lower a score, and it has its own tests.
    private static readonly string[] Vocabulary =
        ["inflacao", "ipca", "selic", "copom", "juros", "economia", "banco", "central", "mercado", "o"];

    private static readonly Gen<string[]> Words =
        Gen.Int[0, Vocabulary.Length - 1].Select(index => Vocabulary[index]).Array[0, 12];

    private static LexicalScore Score(
        IEnumerable<ScoringTerm> terms, string title, string lead = "", string body = "") =>
        LexicalScorer.Score(Text(title, lead, body), terms);

    private static ScoringText Text(string title, string lead, string body) =>
        new(Tokens(title), Tokens(lead), Tokens(body));

    private static ScoringTerm Term(string term, TermKind kind, decimal? weight) =>
        ScoringTerm.For(KeywordTerm(term, kind, weight), Tokens(Fold(term)));

    private static KeywordTerm KeywordTerm(string term, TermKind kind, decimal? weight) =>
        ArticleMonitor.Domain.Keywords.KeywordTerm.TryCreate(term, kind, weight, out var created)
            ? created
            : throw new ArgumentException(term);

    private static string Fold(string term) => term.ToLowerInvariant().Replace("é", "e").Replace("ç", "c");

    private static string[] Tokens(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
