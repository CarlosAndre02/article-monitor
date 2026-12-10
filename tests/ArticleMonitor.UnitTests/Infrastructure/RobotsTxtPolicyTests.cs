using System.Text.RegularExpressions;
using ArticleMonitor.Infrastructure.Http.Robots;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class RobotsTxtPolicyTests
{
    private const string Agent = "article-monitor";

    // Excerpt of g1.globo.com/robots.txt.
    private const string G1Robots = """
        User-Agent: *
        Disallow: /jornalismo/g1/
        Disallow: /busca/*
        Disallow: /teste-*.html$
        Disallow: /beta/
        Disallow: *globo-cdn-src/*
        Sitemap: https://g1.globo.com/sitemap/g1/sitemap.xml
        """;

    [Theory]
    [InlineData("/politica/noticia/2026/11/10/materia.ghtml", true)]
    [InlineData("/rss/g1/politica/", true)]
    [InlineData("/busca/?q=inflacao", false)]
    [InlineData("/beta/pagina", false)]
    [InlineData("/teste-layout.html", false)]
    [InlineData("/teste-layout.html?versao=2", true)]
    [InlineData("/assets/globo-cdn-src/app.js", false)]
    public void Applies_the_g1_rules(string path, bool allowed) =>
        Assert.Equal(allowed, RobotsTxtPolicy.Parse(G1Robots, Agent).IsAllowed(path));

    [Theory]
    [InlineData("/pasta/publico/pagina", true)]
    [InlineData("/pasta/privado", false)]
    public void The_longest_matching_rule_wins(string path, bool allowed)
    {
        var policy = RobotsTxtPolicy.Parse("User-agent: *\nDisallow: /pasta\nAllow: /pasta/publico", Agent);
        Assert.Equal(allowed, policy.IsAllowed(path));
    }

    [Fact]
    public void Allow_wins_a_tie()
    {
        var policy = RobotsTxtPolicy.Parse("User-agent: *\nDisallow: /pagina\nAllow: /pagina", Agent);
        Assert.True(policy.IsAllowed("/pagina"));
    }

    [Fact]
    public void A_group_for_our_agent_replaces_the_generic_one()
    {
        const string robots = """
            User-agent: *
            Disallow: /

            User-agent: Article-Monitor
            Disallow: /privado
            """;
        var policy = RobotsTxtPolicy.Parse(robots, Agent);

        Assert.True(policy.IsAllowed("/noticia"));
        Assert.False(policy.IsAllowed("/privado/x"));
    }

    [Fact]
    public void Consecutive_user_agent_lines_share_their_rules()
    {
        var policy = RobotsTxtPolicy.Parse("User-agent: outro-bot\nUser-agent: article-monitor\nDisallow: /x", Agent);
        Assert.False(policy.IsAllowed("/x"));
    }

    [Fact]
    public void Ignores_comments_and_empty_disallow()
    {
        var policy = RobotsTxtPolicy.Parse("# regras\nUser-agent: * # todos\nDisallow:", Agent);
        Assert.True(policy.IsAllowed("/qualquer"));
    }

    [Fact]
    public void Allows_everything_without_a_matching_group() =>
        Assert.True(RobotsTxtPolicy.Parse("User-agent: outro-bot\nDisallow: /", Agent).IsAllowed("/x"));

    [Fact]
    public void Disallow_all_blocks_every_path() => Assert.False(RobotsTxtPolicy.DisallowAll.IsAllowed("/x"));

    // Regression: a 100 ms match timeout made a cold first match on a busy machine throw, failing the request (and
    // this suite, intermittently). Time cannot be faked, so the rule's limit itself is checked.
    [Fact]
    public void A_rule_never_fails_for_taking_too_long() =>
        Assert.Equal(Regex.InfiniteMatchTimeout, RobotsRule.Create("/busca/*", allow: false)!.MatchTimeout);

    // Without a timeout, the non-backtracking engine is what keeps a hostile rule cheap. A backtracking one would take
    // hours on this input (one ".*" per wildcard against a path that never matches), and the test would time out.
    [Fact(Timeout = 10_000)]
    public async Task A_hostile_rule_is_matched_in_linear_time()
    {
        var rule = RobotsRule.Create("/" + string.Concat(Enumerable.Repeat("a*", 30)) + "b$", allow: false)!;
        var path = "/" + new string('a', 20_000);

        var matches = await Task.Run(() => rule.Matches(path), TestContext.Current.CancellationToken);

        Assert.False(matches);
    }
}
