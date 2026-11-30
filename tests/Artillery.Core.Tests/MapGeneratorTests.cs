using Artillery.Core.Match;
using Artillery.Core.Util;
using Artillery.Core.World;
using Xunit;

namespace Artillery.Core.Tests;

/// <summary>Procedural maps (terrain generator design, "Generator").</summary>
public class MapGeneratorTests
{
    private static (WorldState w, int features) Gen(GeneratedMap spec, uint seed = 777)
    {
        var w = new WorldState();
        int features = MapGenerator.Generate(w, spec, new TpRandom(seed));
        return (w, features);
    }

    public static IEnumerable<object[]> Maps()
        => from b in Enum.GetValues<Biome>() from size in new[] { 100, 150 } select new object[] { b, size };

    public static IEnumerable<object[]> UsedSliders()
        => from b in Enum.GetValues<Biome>() from s in Enum.GetValues<MapSlider>() where MapGenerator.Uses(b, s) select new object[] { b, s };

    private static IEnumerable<(int x, int y)> Cells(int from, int to)
    {
        for (int x = from; x <= to; x++)
        for (int y = from; y <= to; y++) yield return (x, y);
    }

    private static double DryShare(WorldState w)
    {
        var area = Cells(5, w.Play - 5).ToList();
        return area.Count(c => (!w.HasWater || w.Height[c.x, c.y] >= w.WaterLevel + 5) && w.Effects[c.x, c.y] == 0) / (double)area.Count;
    }

    [Theory, MemberData(nameof(Maps))]
    public void DeterministicAndSane(Biome biome, int size)
    {
        var a = Gen(GeneratedMap.Default(biome, size)).w;
        var b = Gen(GeneratedMap.Default(biome, size)).w;
        Assert.Equal(size, a.Play);
        Assert.True(a.Landscape.Generated);
        Assert.Equal(biome.ToString(), a.Landscape.Name);
        foreach (var (x, y) in Cells(1, size))
        {
            Assert.Equal(a.Height[x, y], b.Height[x, y]);
            Assert.Equal(a.Props[x, y], b.Props[x, y]);
            Assert.Equal(a.Effects[x, y], b.Effects[x, y]);
            Assert.InRange(a.Height[x, y], 0, 100);
        }
        for (int i = 1; i <= size; i++)
            Assert.True(a.Height[i, 1] == 0 && a.Height[1, i] == 0 && a.Height[size, i] == 0 && a.Height[i, size] == 0);
    }

    [Theory, MemberData(nameof(Maps))]
    public void DifferentSeedsDiffer(Biome biome, int size)
    {
        var a = Gen(GeneratedMap.Default(biome, size), 1).w;
        var b = Gen(GeneratedMap.Default(biome, size), 2).w;
        Assert.Contains(Cells(1, size), c => a.Height[c.x, c.y] != b.Height[c.x, c.y]);
    }

    [Theory, MemberData(nameof(Maps))]
    public void AlwaysHasDrySpawnGround(Biome biome, int size)
    {
        var d = GeneratedMap.Default(biome, size);
        foreach (int water in new[] { d.Water, 10 })
        foreach (int relief in new[] { 0, 10 })
        foreach (uint seed in new uint[] { 1, 2, 3 })
        {
            var w = Gen(d with { Water = water, Relief = relief }, seed).w;
            Assert.True(DryShare(w) >= 0.15, $"water {water} relief {relief} seed {seed}: {DryShare(w):0.00}");
        }
    }

    private static double Measure(MapSlider slider, GeneratedMap spec)
    {
        var (w, features) = Gen(spec, 3);
        var inner = Cells(2, w.Play - 1).ToList();
        switch (slider)
        {
            case MapSlider.Relief:
                double mean = inner.Average(c => (double)w.Height[c.x, c.y]);
                return Math.Sqrt(inner.Average(c => Math.Pow(w.Height[c.x, c.y] - mean, 2)));
            case MapSlider.Roughness:
                return Cells(2, w.Play - 2).Average(c => (double)Math.Abs(w.Height[c.x, c.y] - w.Height[c.x + 1, c.y]));
            case MapSlider.Water:
                return w.HasWater ? inner.Count(c => w.Height[c.x, c.y] <= w.WaterLevel) / (double)inner.Count : 0;
            case MapSlider.Features: return features;
            default: return inner.Count(c => w.Props[c.x, c.y] != 0);
        }
    }

    [Theory, MemberData(nameof(UsedSliders))]
    public void SlidersChangeWhatTheyName(Biome biome, MapSlider slider)
    {
        var d = GeneratedMap.Default(biome, 100);
        double low = Measure(slider, d.With(slider, 1)), high = Measure(slider, d.With(slider, 9));
        Assert.True(high > low, $"{low} -> {high}");
    }

    [Fact]
    public void UnusedSlidersAreAsSpecified()
    {
        Assert.False(MapGenerator.Uses(Biome.Arctic, MapSlider.Vegetation));
        Assert.False(MapGenerator.Uses(Biome.Volcanic, MapSlider.Vegetation));
        Assert.False(MapGenerator.Uses(Biome.Lunar, MapSlider.Water));
        Assert.False(MapGenerator.Uses(Biome.City, MapSlider.Roughness));
        Assert.True(MapGenerator.Uses(Biome.Hills, MapSlider.Water));
        Assert.Equal(33, UsedSliders().Count());   // 40 combinations, 7 unused
    }

    [Fact]
    public void BiomeSpecials()
    {
        var arctic = Gen(GeneratedMap.Default(Biome.Arctic)).w;
        Assert.True(arctic.Landscape.MeltsTerrain);
        var lunar = Gen(GeneratedMap.Default(Biome.Lunar)).w;
        Assert.Equal(0.008, lunar.Gravity);
        Assert.Equal(0.9999, lunar.AirResistance);
        Assert.False(lunar.HasWater);
        var volcanic = Gen(GeneratedMap.Default(Biome.Volcanic)).w;
        Assert.Contains(Cells(1, 100), c => Effect.IsLava(volcanic.Effects[c.x, c.y]));
        Assert.Equal(0.1, Gen(GeneratedMap.Default(Biome.City)).w.Landscape.Light);
    }

    [Fact]
    public void EncodeRoundTrips()
    {
        var m = new GeneratedMap(Biome.Canyon, 150, 1, 2, 3, 4, 5);
        Assert.Equal("Canyon,150,1,2,3,4,5", m.Encode());
        Assert.True(GeneratedMap.TryParse(m.Encode(), out var back));
        Assert.Equal(m, back);
    }

    [Theory]
    [InlineData(""), InlineData("x"), InlineData("Moon,100,1,1,1,1,1"), InlineData("3,100,1,1,1,1,1"), InlineData("Hills,x,1,1,1,1,1")]
    public void TryParseRejectsGarbage(string text) => Assert.False(GeneratedMap.TryParse(text, out _));

    [Fact]
    public void TryParseClamps()
    {
        Assert.True(GeneratedMap.TryParse("Hills,70,99,-4,1,1,1", out var m));
        Assert.Equal(100, m.Size);
        Assert.Equal(10, m.Relief);
        Assert.Equal(0, m.Roughness);
        Assert.Equal(150, new GeneratedMap(Biome.Hills, 999, 1, 1, 1, 1, 1).Clamped().Size);
    }
}
