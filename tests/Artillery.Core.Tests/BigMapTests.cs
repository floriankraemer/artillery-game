using Artillery.Core.Match;
using Artillery.Core.Util;
using Artillery.Core.World;
using Xunit;

namespace Artillery.Core.Tests;

/// <summary>Maps larger than the classic 50x50 (terrain generator design).</summary>
public class BigMapTests
{
    [Theory, InlineData(50), InlineData(100), InlineData(150)]
    public void HeightmapStoresItsSize(int n)
    {
        var h = new Heightmap(n);
        h[n + 5, n + 5] = 7; h[n + 6, 0] = 9;
        Assert.Equal(7, h[n + 5, n + 5]); Assert.Equal(0, h[n + 6, 0]);
        h.SetBorder(3); Assert.Equal(3, h[n, n / 2]); Assert.Equal(3, h[n / 2, n]);
    }

    [Fact]
    public void ClassicGenerateRestoresSize50AfterBigMap()
    {
        var big = new WorldState(); big.Resize(150);
        TerrainGenerator.Generate(big, LandscapeCatalog.Get(14), new TpRandom(5));
        var fresh = new WorldState(); TerrainGenerator.Generate(fresh, LandscapeCatalog.Get(14), new TpRandom(5));
        Assert.Equal(50, big.Play); Assert.Equal(1.0, big.Scale);
        for (int x = -5; x <= 55; x++)
        for (int y = -5; y <= 55; y++) Assert.Equal(fresh.Height[x, y], big.Height[x, y]);
    }
}
