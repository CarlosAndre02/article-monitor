using ArticleMonitor.Domain.Scoring;
using CsCheck;

namespace ArticleMonitor.UnitTests.Domain;

public class EmbeddingTests
{
    [Fact]
    public void An_embedding_is_kept_at_unit_length()
    {
        var embedding = Embedding.From(Vector(3f, 4f));

        Assert.Equal(1.0, Norm(embedding), precision: 5);
        Assert.Equal((0.6f, 0.8f), (embedding.Values.Span[0], embedding.Values.Span[1]));
    }

    [Theory]
    [InlineData(Embedding.Dimensions - 1)]
    [InlineData(Embedding.Dimensions + 1)]
    [InlineData(0)]
    public void Only_the_expected_number_of_values_is_an_embedding(int length) =>
        Assert.False(Embedding.TryCreate(Enumerable.Repeat(1f, length).ToArray(), out _));

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void A_value_that_is_not_a_finite_number_is_refused(float value) =>
        Assert.False(Embedding.TryCreate(Vector(1f, value), out _));

    [Fact]
    public void All_zeros_has_no_direction_and_is_refused()
    {
        Assert.False(Embedding.TryCreate(new float[Embedding.Dimensions], out _));
        Assert.Throws<ArgumentException>(() => Embedding.From(new float[Embedding.Dimensions]));
    }

    [Fact]
    public void The_similarity_is_the_cosine_of_the_two_directions()
    {
        var same = Embedding.From(Vector(1f, 0f));

        Assert.Equal(1.0, same.Similarity(Embedding.From(Vector(5f, 0f))), precision: 6);
        Assert.Equal(0.0, same.Similarity(Embedding.From(Vector(0f, 2f))), precision: 6);
        Assert.Equal(-1.0, same.Similarity(Embedding.From(Vector(-1f, 0f))), precision: 6);
        Assert.Equal(Math.Sqrt(0.5), same.Similarity(Embedding.From(Vector(1f, 1f))), precision: 6);
    }

    [Fact]
    public void Embeddings_are_equal_by_their_values()
    {
        Assert.Equal(Embedding.From(Vector(1f, 2f)), Embedding.From(Vector(2f, 4f)));
        Assert.Equal(Embedding.From(Vector(1f, 2f)).GetHashCode(), Embedding.From(Vector(2f, 4f)).GetHashCode());
        Assert.NotEqual(Embedding.From(Vector(1f, 2f)), Embedding.From(Vector(2f, 1f)));
    }

    [Fact]
    public void The_similarity_never_leaves_minus_one_to_one() =>
        Gen.Float[-100f, 100f].Array[Embedding.Dimensions].Select(Gen.Float[-100f, 100f].Array[Embedding.Dimensions])
            .Where((a, b) => a.Any(value => value != 0) && b.Any(value => value != 0))
            .Sample(
                (a, b) => Assert.InRange(Embedding.From(a).Similarity(Embedding.From(b)), -1.0, 1.0),
                iter: 500);

    private static float[] Vector(float first, float second)
    {
        var values = new float[Embedding.Dimensions];
        values[0] = first;
        values[1] = second;
        return values;
    }

    private static double Norm(Embedding embedding) =>
        Math.Sqrt(embedding.Values.ToArray().Sum(value => (double)value * value));
}
