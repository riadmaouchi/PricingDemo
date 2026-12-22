using MarketData.Entities;

namespace MarketData.Tests;

public sealed class SeededUniformSequenceTests
{
    [Fact]
    public void A_seed_gives_the_splitmix64_sequence_mapped_onto_the_unit_interval()
    {
        var uniforms = new SeededUniformSequence(42);

        new[] { uniforms.Next(), uniforms.Next(), uniforms.Next() }.ShouldBe([0.7415648787718233, 0.1599103928769201, 0.27860113025513866]);
    }

    [Fact]
    public void Draws_stay_in_the_unit_interval_and_spread_evenly()
    {
        var uniforms = new SeededUniformSequence(7);
        var draws = Enumerable.Range(0, 20_000).Select(_ => uniforms.Next()).ToArray();

        draws.ShouldAllBe(draw => draw >= 0 && draw < 1);
        draws.Average().ShouldBe(0.5, 0.01);
        ((double)draws.Count(draw => draw < 0.25)).ShouldBe(5_000, 300);
    }

    [Fact]
    public void A_draw_is_read_at_its_position_without_drawing_the_ones_before()
    {
        var uniforms = new SeededUniformSequence(42);
        var drawn = Enumerable.Range(0, 5).Select(_ => uniforms.Next()).ToArray();

        Enumerable.Range(0, 5).Select(position => SeededUniformSequence.UniformAt(42, (ulong)position)).ShouldBe(drawn);
    }
}
