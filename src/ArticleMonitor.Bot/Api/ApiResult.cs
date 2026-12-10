namespace ArticleMonitor.Bot.Api;

/// <summary>What a call to the API came to, so a command answers each case without handling HTTP.</summary>
internal abstract record ApiResult<T>
{
    private ApiResult()
    {
    }

    public sealed record Ok(T Value) : ApiResult<T>;

    public sealed record NotFound : ApiResult<T>;

    /// <summary>A duplicate keyword, a cloud already generated or a keyword not ready to be searched.</summary>
    public sealed record Conflict : ApiResult<T>;

    /// <param name="Fields">The request fields the API refused.</param>
    public sealed record Invalid(IReadOnlyList<string> Fields) : ApiResult<T>;

    /// <summary>No answer in time, the network, the API or its configuration: worth trying again later.</summary>
    public sealed record Unavailable : ApiResult<T>;
}

/// <summary>The value of a call that answers with no content.</summary>
internal readonly record struct Done;
