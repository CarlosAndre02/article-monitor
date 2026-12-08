namespace ArticleMonitor.Domain.Keywords;

/// <summary>A term proposed from outside (the LLM), not validated yet: see <see cref="TermCloud.TryCreate"/>.</summary>
public sealed record TermCandidate(string? Term, TermKind Kind, decimal? Weight);
