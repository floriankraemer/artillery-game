using Artillery.Core.Match;
using Artillery.Core.Util;

namespace Artillery.Core.World;

/// <summary>Per-biome shaping of the generator.</summary>
public static partial class MapGenerator
{
    /// <summary>Writes unrounded heights into <paramref name="h"/> (and lava into the effects); returns the feature count.</summary>
    private static int Shape(WorldState w, GeneratedMap spec, double[,] h, double[,] noise, TpRandom rng)
    {
        int n = spec.Size, f = spec.Features;
        double amp = 6 + spec.Relief * 6.0;

        void Each(Func<int, int, double> height)
        {
            for (int x = 1; x <= n; x++)
            for (int y = 1; y <= n; y++) h[x, y] = height(x, y);
        }
        double Base(int x, int y, double level, double scale) => level + (noise[x, y] - 0.5) * amp * scale;
        (int x, int y) Spot(int margin) => (rng.Next(n - 2 * margin) + margin, rng.Next(n - 2 * margin) + margin);

        switch (spec.Biome)
        {
            case Biome.Desert:
            {
                Each((x, y) =>
                {
                    double t = (x + noise[x, y] * 24) / 14.0;
                    double ridge = Math.Abs(2 * (t - Math.Floor(t)) - 1);       // 1 at a crest, 0 in the trough
                    return Base(x, y, 20, 0.8) + (1 - ridge) * amp * 0.2;
                });
                int pyramids = Pas.Round(f * 0.8);
                for (int i = 0; i < pyramids; i++)
                {
                    var (cx, cy) = Spot(12);
                    double top = h[cx, cy] + 30;
                    Disc(n, cx, cy, 7, (x, y, _) => h[x, y] = Math.Max(h[x, y], top - 4 * Math.Max(Math.Abs(x - cx), Math.Abs(y - cy))));
                }
                return pyramids;
            }

            case Biome.Arctic:
            {
                Each((x, y) =>
                {
                    double v = Base(x, y, 28, 1.6);
                    return v * 0.25 + Math.Floor(v / 9) * 9 * 0.75;             // broad terraces
                });
                int channels = Pas.Round(f * 0.5);
                for (int i = 0; i < channels; i++) Valley(h, n, 4, 18, rng);
                return channels;
            }

            case Biome.Archipelago:
            {
                Each((x, y) => Base(x, y, 8, 0.3));
                int islands = 4 + 2 * f;
                for (int i = 0; i < islands; i++)
                {
                    var (cx, cy) = Spot(8);
                    int radius = 8 + rng.Next(8);
                    double top = 12 + amp * 0.6;
                    Disc(n, cx, cy, radius, (x, y, d) => h[x, y] += (1 - d / radius) * top * (0.5 + noise[x, y]));
                }
                return islands;
            }

            case Biome.Canyon:
            {
                Each((x, y) =>
                {
                    double mesa = Smooth(Math.Clamp((noise[x, y] - 0.42) * 6, 0, 1));   // 0 valley floor .. 1 mesa top
                    return 30 + mesa * amp * 0.8 + (noise[x, y] - 0.5) * amp * 0.3;
                });
                int gorges = 1 + f / 2;
                for (int i = 0; i < gorges; i++) Valley(h, n, 5, 28, rng);
                return gorges;
            }

            case Biome.Volcanic:
            {
                Each((x, y) => Base(x, y, 14, 0.7));
                int volcanoes = 1 + f / 2;
                for (int i = 0; i < volcanoes; i++)
                {
                    var (cx, cy) = Spot(18);
                    double top = 18 + spec.Relief * 3;
                    Disc(n, cx, cy, 15, (x, y, d) => h[x, y] += (1 - d / 15) * top);
                    Disc(n, cx, cy, 3, (x, y, _) =>
                    {
                        h[x, y] -= 7;
                        if (Math.Abs(x - cx) + Math.Abs(y - cy) <= 2) w.Effects[x, y] = 22;
                    });
                }
                return volcanoes;
            }

            case Biome.Lunar:
            {
                Each((x, y) => Base(x, y, 24, 0.6));
                int craters = (5 + 4 * f) * n * n / (GeneratedMap.Large * GeneratedMap.Large);
                for (int i = 0; i < craters; i++)
                {
                    var (cx, cy) = Spot(4);
                    int radius = 3 + rng.Next(7);
                    Disc(n, cx, cy, radius + 2, (x, y, d) =>
                    {
                        if (d < radius) h[x, y] -= (1 - d * d / (radius * radius)) * radius * 1.4;
                        else h[x, y] += (1 - (d - radius) / 2) * radius * 0.4;           // raised rim
                    });
                }
                return craters;
            }

            case Biome.City:
            {
                Each((_, _) => 10);
                int built = 0;
                for (int bx = 4; bx + 6 < n; bx += 9)
                for (int by = 4; by + 6 < n; by += 9)
                {
                    int chance = rng.Next(100), floors = rng.Next(1000);   // always drawn, so density does not reshuffle heights
                    if (chance >= 20 + f * 7) continue;
                    double height = 20 + floors % (6 + spec.Relief * 6);
                    for (int x = bx; x < bx + 6; x++)
                    for (int y = by; y < by + 6; y++) h[x, y] = height;
                    built++;
                }
                return built;
            }

            default: // Hills
            {
                Each((x, y) => Base(x, y, 26, 1.6));
                int rivers = Pas.Round(f * 0.3);
                for (int i = 0; i < rivers; i++) Valley(h, n, 6, 14, rng);
                return rivers;
            }
        }
    }

    /// <summary>Calls <paramref name="at"/>(x, y, distance) for every map cell closer than <paramref name="radius"/> to the centre.</summary>
    private static void Disc(int n, int cx, int cy, int radius, Action<int, int, double> at)
    {
        for (int x = Math.Max(1, cx - radius); x <= Math.Min(n, cx + radius); x++)
        for (int y = Math.Max(1, cy - radius); y <= Math.Min(n, cy + radius); y++)
        {
            double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            if (d < radius) at(x, y, d);
        }
    }

    /// <summary>A meandering trench across the whole map, along a random axis.</summary>
    private static void Valley(double[,] h, int n, int halfWidth, double depth, TpRandom rng)
    {
        bool alongX = rng.Next(2) == 0;
        double across = n / 5 + rng.Next(n * 3 / 5), drift = 0;
        var cut = new double[n + 1, n + 1];                 // deepest cut per cell, so overlapping steps do not add up
        for (int along = 1; along <= n; along++)
        {
            drift = Math.Clamp(drift + (rng.NextDouble() - 0.5) * 0.5, -1, 1);
            across = Math.Clamp(across + drift, 2, n - 2);
            for (int d = -halfWidth; d <= halfWidth; d++)
            {
                int a = Pas.Round(across) + d;
                if (a < 1 || a > n) continue;
                int x = alongX ? along : a, y = alongX ? a : along;
                double c = depth * Math.Min(1, 1.5 * (1 - Math.Abs(d) / (halfWidth + 1.0)));
                cut[x, y] = Math.Max(cut[x, y], c);
            }
        }
        for (int x = 1; x <= n; x++)
        for (int y = 1; y <= n; y++) h[x, y] -= cut[x, y];
    }
}
