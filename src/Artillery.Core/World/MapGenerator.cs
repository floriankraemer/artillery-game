using Artillery.Core.Match;
using Artillery.Core.Util;

namespace Artillery.Core.World;

/// <summary>
/// Procedural maps for the big sizes (terrain generator design, "Generator"), beside the untouched classic
/// <see cref="TerrainGenerator"/>. Deterministic given the passed <see cref="TpRandom"/>; only + - * / and Sqrt, so online peers agree.
/// </summary>
public static partial class MapGenerator
{
    private const int MaxHeight = 100;
    private const double MinDryShare = 0.15;

    /// <summary>False when moving the slider would change nothing for the biome.</summary>
    public static bool Uses(Biome biome, MapSlider slider) => slider switch
    {
        MapSlider.Water => biome is not (Biome.Lunar or Biome.City),
        MapSlider.Vegetation => biome is Biome.Hills or Biome.Desert or Biome.Archipelago or Biome.Canyon,
        MapSlider.Roughness => biome != Biome.City,
        _ => true,
    };

    /// <summary>Resizes the world and fills landscape, heights, effects and props. Returns the number of features placed.</summary>
    public static int Generate(WorldState world, GeneratedMap spec, TpRandom rng)
    {
        spec = spec.Clamped();
        int n = spec.Size;
        world.Resize(n);
        world.Effects = new CellMap(n);
        world.Props = new CellMap(n);
        var h = new double[n + 1, n + 1];

        var noise = Noise(n, spec.Roughness, rng);
        int features = Shape(world, spec, h, noise, rng);

        var map = world.Height;
        map.Fill(0);
        for (int x = 1; x <= n; x++)
        for (int y = 1; y <= n; y++)
        {
            // per-cell grain only on the jagged half of the slider: below it, integer steps read as speckle
            double jitter = Uses(spec.Biome, MapSlider.Roughness) ? (rng.NextDouble() - 0.5) * Math.Max(0, spec.Roughness - 4) * 0.8 : 0;
            map[x, y] = Pas.Clamp(Pas.Round(h[x, y] + jitter), 0, MaxHeight);
        }

        int water = Uses(spec.Biome, MapSlider.Water) && spec.Water > 0 ? WaterFor(map, spec.Water * 0.07) : 0;
        world.Landscape = Describe(spec.Biome, water);
        world.Gravity = world.Landscape.Gravity;
        world.AirResistance = world.Landscape.AirResistance;
        if (water > 0) KeepSpawnGround(world, water);
        map.SetBorder(0);
        Scatter(world, spec, rng);
        return features;
    }

    private static LandscapeDef Describe(Biome biome, int water)
    {
        int palette = biome switch
        {
            Biome.Hills => 6, Biome.Desert => 14, Biome.Arctic => 11, Biome.Archipelago => 12,
            Biome.Canyon => 4, Biome.Volcanic => 13, _ => 1,
        };
        bool lunar = biome == Biome.Lunar;
        return new LandscapeDef
        {
            Id = 0, Name = biome.ToString(), Mode = GenMode.Plain, Generated = true, PaletteScheme = palette,
            Light = biome switch { Biome.City => 0.1, Biome.Arctic or Biome.Archipelago => 0.7, _ => 0.8 },
            SlopeShading = biome is not (Biome.Arctic or Biome.Archipelago),
            Gravity = lunar ? 0.008 : Balance.DefaultGravity,
            AirResistance = lunar ? 0.9999 : Balance.DefaultAir,
            HasWater = water > 0, WaterLevel = water, MeltsTerrain = biome == Biome.Arctic,
        };
    }

    /// <summary>Layered value noise in [0,1], indexed [x, y] for 0..n. Roughness weights the fine layers.</summary>
    private static double[,] Noise(int n, int roughness, TpRandom rng)
    {
        var sum = new double[n + 1, n + 1];
        double persistence = 0.12 + roughness * 0.065, weight = 1, total = 0;
        for (int cell = 32; cell >= 2; cell /= 2, weight *= persistence)
        {
            int side = n / cell + 2;
            var lattice = new double[side, side];
            for (int i = 0; i < side; i++)
            for (int j = 0; j < side; j++) lattice[i, j] = rng.NextDouble();
            for (int x = 0; x <= n; x++)
            for (int y = 0; y <= n; y++)
            {
                int i = x / cell, j = y / cell;
                double fx = Smooth(x % cell / (double)cell), fy = Smooth(y % cell / (double)cell);
                double a = lattice[i, j] + (lattice[i + 1, j] - lattice[i, j]) * fx;
                double b = lattice[i, j + 1] + (lattice[i + 1, j + 1] - lattice[i, j + 1]) * fx;
                sum[x, y] += weight * (a + (b - a) * fy);
            }
            total += weight;
        }
        for (int x = 0; x <= n; x++)
        for (int y = 0; y <= n; y++) sum[x, y] /= total;
        return sum;
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    /// <summary>Height below which the requested share of the map lies (at least 1).</summary>
    private static int WaterFor(Heightmap map, double share)
    {
        var all = new List<int>(map.Play * map.Play);
        for (int x = 1; x <= map.Play; x++)
        for (int y = 1; y <= map.Play; y++) all.Add(map[x, y]);
        all.Sort();
        return Math.Clamp(all[(int)(all.Count * share)], 1, MaxHeight - 10);
    }

    /// <summary>Raises the shore (then lowers the water) until enough cells are dry for tank placement.</summary>
    private static void KeepSpawnGround(WorldState w, int water)
    {
        var map = w.Height;
        int n = map.Play;

        double Dry()
        {
            int dry = 0, all = 0;
            for (int x = 5; x <= n - 5; x++)
            for (int y = 5; y <= n - 5; y++, all++)
                if (map[x, y] >= water + 5 && w.Effects[x, y] == 0) dry++;
            return dry / (double)all;
        }

        if (Dry() >= MinDryShare) return;
        for (int x = 1; x <= n; x++)
        for (int y = 1; y <= n; y++)
            if (map[x, y] > water) map[x, y] = Math.Min(map[x, y] + 5, MaxHeight);
        while (Dry() < MinDryShare && water > 1) water--;
        for (int x = 1; x <= n && Dry() < MinDryShare; x++)       // almost flat map: lift whole rows until enough ground is dry
        for (int y = 1; y <= n; y++) map[x, y] = Math.Max(map[x, y], water + 5);
        w.Landscape = w.Landscape with { WaterLevel = water };
    }

    private static void Scatter(WorldState w, GeneratedMap spec, TpRandom rng)
    {
        byte[] kinds = spec.Biome switch
        {
            Biome.Hills or Biome.Archipelago => new[] { Prop.Tree, Prop.TreeDark },
            Biome.Desert => new[] { Prop.Palm, Prop.Bush },
            Biome.Canyon => new[] { Prop.Palm },
            _ => Array.Empty<byte>(),
        };
        if (kinds.Length == 0) return;
        int n = spec.Size, dryAbove = w.HasWater ? w.WaterLevel + 2 : 0;
        for (int i = n * n * spec.Vegetation / 400; i > 0; i--)
        {
            int x = rng.Next(n - 3) + 2, y = rng.Next(n - 3) + 2;
            byte kind = kinds[rng.Next(kinds.Length)];
            if (w.Height[x, y] > dryAbove) w.Props[x, y] = kind;
        }
    }
}
