namespace ArticleMonitor.Contracts.Keywords;

/// <summary>
/// The API's limits for a keyword, so a client can refuse a longer text before sending it. A unit test keeps them
/// equal to the domain's.
/// </summary>
public static class KeywordLimits
{
    public const int TextMaxLength = 100;
    public const int DescriptionMaxLength = 500;
}
