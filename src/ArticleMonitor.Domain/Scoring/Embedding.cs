using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The meaning of a short text as a vector of <see cref="Dimensions"/> values (ADR 0011). It is kept at unit length,
/// so the cosine similarity of two embeddings is their dot product.
/// </summary>
public sealed class Embedding : IEquatable<Embedding>
{
    public const int Dimensions = 256;

    private readonly float[] _values;

    private Embedding(float[] values) => _values = values;

    /// <summary>Unit length.</summary>
    public ReadOnlyMemory<float> Values => _values;

    /// <summary>
    /// Normalizes <paramref name="values"/> to unit length. False when there are not exactly
    /// <see cref="Dimensions"/> values, one is not a finite number, or all are zero.
    /// </summary>
    public static bool TryCreate(ReadOnlySpan<float> values, [NotNullWhen(true)] out Embedding? embedding)
    {
        embedding = null;
        if (values.Length != Dimensions) return false;

        var sumOfSquares = 0.0;
        foreach (var value in values)
        {
            if (!float.IsFinite(value)) return false;
            sumOfSquares += (double)value * value;
        }

        var norm = Math.Sqrt(sumOfSquares);
        if (norm == 0) return false;

        var normalized = new float[Dimensions];
        for (var i = 0; i < Dimensions; i++) normalized[i] = (float)(values[i] / norm);

        embedding = new Embedding(normalized);
        return true;
    }

    /// <summary>An embedding already accepted once, such as a stored one. Throws when it is not valid.</summary>
    public static Embedding From(ReadOnlySpan<float> values) =>
        TryCreate(values, out var embedding)
            ? embedding
            : throw new ArgumentException(
                $"An embedding has {Dimensions} finite values, not all zero.", nameof(values));

    /// <summary>The cosine similarity, from −1 (opposite meaning) to 1 (same meaning).</summary>
    public double Similarity(Embedding other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var dot = 0.0;
        for (var i = 0; i < Dimensions; i++) dot += (double)_values[i] * other._values[i];

        // Rounding can push the dot product of unit vectors just past ±1.
        return Math.Clamp(dot, -1, 1);
    }

    public bool Equals(Embedding? other) =>
        other is not null && (ReferenceEquals(this, other) || _values.AsSpan().SequenceEqual(other._values));

    public override bool Equals(object? obj) => Equals(obj as Embedding);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_values.AsSpan()));
        return hash.ToHashCode();
    }
}
