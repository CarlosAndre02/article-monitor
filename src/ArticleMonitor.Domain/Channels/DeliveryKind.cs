namespace ArticleMonitor.Domain.Channels;

public enum DeliveryKind
{
    /// <summary>Once, when linked: the most relevant of the articles already collected.</summary>
    Digest,

    /// <summary>The articles scored since the last delivery.</summary>
    New,
}
