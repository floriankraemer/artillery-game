using Artillery.Core.Match;
using Artillery.Core.Util;

namespace Artillery.Core.World;

/// <summary>Round-start tank placement (GAME-MECHANICS §8).</summary>
public static class TankPlacement
{
    /// <summary>
    /// Places tanks on the current world and flattens a 4x4 pad (dx,dy in -1..2) under each. On big maps the spawn area and
    /// spacing grow with the map; on generated maps tanks never start on an effect and a dry cell is guaranteed.
    /// </summary>
    public static void Place(MatchState s)
    {
        var w = s.World;
        var h = w.Height;
        int n = s.PlayerCount;
        int size = w.Play;
        bool generated = w.Landscape?.Generated == true;
        int D = n <= 2 ? 45 : n == 3 ? 40 : 35;
        if (size > Heightmap.DefaultPlay) D = Pas.Round(Math.Min(D * w.Scale, (size - 10) * (n <= 2 ? 0.7 : 0.5)));
        int attempts = 0;
        for (int i = 1; i <= n; i++)
        {
            var t = s.Tanks[i];
            int x, y;
            bool bad;
            if (generated) attempts = 0;
            do
            {
                x = s.Rng.Next(size - 10) + 5; y = s.Rng.Next(size - 10) + 5;
                bad = false;
                for (int j = 1; j < i; j++)
                    if (Math.Abs(x - s.Tanks[j].X) < D && Math.Abs(y - s.Tanks[j].Y) < D) { bad = true; break; }
                if (w.Landscape?.VolcanoPlacement == true && h.HeightAt(x, y) > 45) bad = true;
                if (w.HasWater && h[x, y] < w.WaterLevel + 5) bad = true;
                if (generated && w.Effects[x, y] != 0) bad = true;
                if (bad && s.Rng.Next(20) == 1) D--;
                attempts++;
            } while (bad && attempts <= 1000);
            if (bad && generated) (x, y) = FarthestDry(s, i, (x, y));

            int g = h[x, y];
            for (int dx = -1; dx <= 2; dx++)
            for (int dy = -1; dy <= 2; dy++) h[x + dx, y + dy] = g;
            t.X = x; t.Y = y;
            t.Z = h.HeightAt(x + 0.5, y + 0.5) + 0.5;
        }
    }

    /// <summary>The dry, effect-free cell farthest from the tanks already placed (scan order, no random numbers).</summary>
    private static (int x, int y) FarthestDry(MatchState s, int placing, (int x, int y) otherwise)
    {
        var w = s.World;
        var best = otherwise;
        double bestDistance = -1;
        for (int x = 5; x <= w.Play - 5; x++)
        for (int y = 5; y <= w.Play - 5; y++)
        {
            if (w.Effects[x, y] != 0 || (w.HasWater && w.Height[x, y] < w.WaterLevel + 5)) continue;
            double nearest = double.MaxValue;
            for (int j = 1; j < placing; j++)
                nearest = Math.Min(nearest, (x - s.Tanks[j].X) * (x - s.Tanks[j].X) + (y - s.Tanks[j].Y) * (y - s.Tanks[j].Y));
            if (nearest > bestDistance) { bestDistance = nearest; best = (x, y); }
        }
        return best;
    }
}
