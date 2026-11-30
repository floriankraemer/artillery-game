using Artillery.Core.Ai;
using Artillery.Core.Combat;
using Artillery.Core.Items;
using Artillery.Core.Match;
using Artillery.Core.Physics;
using Artillery.Core.Util;
using Artillery.Core.World;
using Xunit;

namespace Artillery.Core.Tests;

/// <summary>Maps larger than the classic 50x50 (terrain generator design).</summary>
public class BigMapTests
{
    /// <summary>Flat world of side n (height 10 everywhere) with one tank per position.</summary>
    internal static MatchState Flat(int n, params (double x, double y)[] tanks)
    {
        var s = new MatchState(new MatchSettings { Seed = 3 });
        s.World.Resize(n);
        s.World.Landscape = LandscapeCatalog.Get(1);
        s.World.Height.Fill(10);
        int i = 1;
        foreach (var (x, y) in tanks)
        {
            var t = new Tank { Index = i, Name = "T" + i, X = x, Y = y, Z = 10.5, Hull = 100, Type = PlayerType.Human };
            t.Weapons[(int)WeaponId.BasicShell] = Tank.Infinite;
            s.Tanks.Add(t); i++;
        }
        return s;
    }

    private static MatchState Far() => Flat(150, (130, 130), (100, 100));
    private static void Use(MatchState s, WeaponId id, double x, double y, (int, int)? click = null)
        => Specials.Apply(s, 1, ItemCatalog.Get(id), new Vec3d(x, y, 10), click, new List<GameEvent>());

    [Fact]
    public void CraterWorksFarOut()
    {
        var s = Far();
        Blast.Crater(s, new Vec3d(130, 120, 10), 5, new List<GameEvent>());
        Assert.True(s.World.Height[130, 120] < 10);
    }

    [Fact]
    public void NapalmBurnsFarOut()
    {
        var s = Far();
        Use(s, WeaponId.Napalm, 130, 120);
        Assert.Contains(from x in Enumerable.Range(125, 11) from y in Enumerable.Range(115, 11) select s.World.Effects[x, y], Effect.IsFire);
    }

    [Fact]
    public void TeleportFarOutKeepsTankAlive()
    {
        var s = Far();
        Use(s, WeaponId.Teleporter, 130, 60);
        Assert.Equal(100, s[1].Hull);
        Assert.InRange(s[1].X, 128, 132); Assert.InRange(s[1].Y, 58, 62);
    }

    [Fact]
    public void AirStrikeHitsFarTarget()
    {
        var s = Far();
        Use(s, WeaponId.AirStrike, 0, 0, (120, 120));
        Assert.Contains(from x in Enumerable.Range(101, 49) from y in Enumerable.Range(101, 49) select s.World.Height[x, y], h => h < 10);
    }

    private static FlightResult Shot(MatchState s, double x, double y, double power)
        => Ballistics.Fly(s, 1, WeaponId.BasicShell, CasingId.Impact, new Vec3d(x, y, 11), Ballistics.LaunchVelocity(s[1], power, 0, 45), false);

    [Fact]
    public void ShellFliesPast50()
    {
        var r = Shot(Far(), 60, 60, 40);
        Assert.False(r.OffMap);
        Assert.True(r.Impact.X > 70);
    }

    private static (double range, double drift) Fired(int n, bool air, bool wind)
    {
        var s = Flat(n, (5, 5), (5, 40));
        s.Settings.AirResistance = air;
        if (wind) { s.Settings.Wind = true; s.WindStrength = 10; s.WindBearing = 90; }
        var r = Ballistics.Fly(s, 1, WeaponId.BasicShell, CasingId.Impact, new Vec3d(5, 40, 11), Ballistics.LaunchVelocity(s[1], 45, 0, 45), false);
        return (r.Impact.X - 5, r.Impact.Y - 40);
    }

    [Theory]
    [InlineData(100, 2.0, false), InlineData(150, 3.0, false), InlineData(100, 2.0, true), InlineData(150, 3.0, true)]
    public void RangeScalesWithMap(int n, double k, bool air)
        => Assert.InRange(Fired(n, air, false).range / Fired(50, air, false).range, k * 0.97, k * 1.03);

    [Fact]
    public void WindDriftScalesWithMap()
        => Assert.InRange(Math.Abs(Fired(150, false, true).drift) / Math.Abs(Fired(50, false, true).drift), 2.85, 3.15);

    [Fact]
    public void FastShellDoesNotSkipRidge()
    {
        for (int step = 0; step <= 14; step++)
        {
            var s = Flat(150, (5, 5), (100, 100));
            for (int y = -5; y <= 155; y++) s.World.Height[40, y] = 15;
            var r = Ballistics.Fly(s, 1, WeaponId.BasicShell, CasingId.Impact, new Vec3d(10 + step * 0.1, 25, 11),
                Ballistics.LaunchVelocity(s[1], 100, 0, 5), false);
            Assert.True(r.Impact.X < 41.5, $"offset {step * 0.1}: flew to {r.Impact.X}");
        }
    }

    [Fact]
    public void SmartCruiseReachesDistantTank()
    {
        var s = Flat(150, (10, 10), (130, 130));
        var r = Ballistics.Fly(s, 1, WeaponId.BasicShell, CasingId.SmartCruise, Ballistics.LaunchPoint(s, s[1]),
            Ballistics.LaunchVelocity(s[1], 50, 315, 0), false);
        Assert.True(Math.Abs(r.Impact.X - 130) <= 3 && Math.Abs(r.Impact.Y - 130) <= 3, $"hit {r.Impact.X},{r.Impact.Y}");
    }

    private static MatchEngine Generated(GeneratedMap map, uint seed, int players = 4)
    {
        var settings = new MatchSettings
        {
            Seed = seed, Generated = map,
            Players = Enumerable.Range(1, players).Select(i => new PlayerSetup("P" + i, PlayerType.Human)).ToList(),
        };
        var e = new MatchEngine(settings);
        e.StartMatch();
        return e;
    }

    [Fact]
    public void GeneratedMatchUsesGenerator()
    {
        var e = Generated(GeneratedMap.Default(Biome.Hills, 150), 5);
        var w = e.State.World;
        Assert.Equal(150, w.Play);
        Assert.True(w.Landscape.Generated);
        Assert.All(e.State.LandscapeUsage, u => Assert.Equal(0, u));
        var first = w.Height.Clone();
        e.BeginRoundSetup();
        Assert.Contains(Enumerable.Range(2, 148), x => first[x, x] != e.State.World.Height[x, x]);
    }

    private static void AssertSpawn(MatchState s)
    {
        var w = s.World;
        foreach (var t in s.AllTanks)
        {
            int x = (int)t.X, y = (int)t.Y;
            Assert.InRange(x, 5, w.Play - 5); Assert.InRange(y, 5, w.Play - 5);
            if (w.HasWater) Assert.True(w.Height[x, y] >= w.WaterLevel + 5, $"tank {t.Index} wet at {x},{y}");
            Assert.Equal(0, w.Effects[x, y]);
        }
    }

    [Fact]
    public void TanksSpawnDryAndApart()
    {
        foreach (var biome in Enum.GetValues<Biome>())
        foreach (int size in new[] { 100, 150 })
        for (uint seed = 1; seed <= 10; seed++)
        {
            var e = Generated(GeneratedMap.Default(biome, size) with { Water = 10 }, seed);
            e.StartRound();
            var s = e.State;
            AssertSpawn(s);
            foreach (var a in s.AllTanks)
            foreach (var b in s.AllTanks)
                if (a.Index < b.Index)
                    Assert.True(Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2)) >= 15, $"{biome} {size} seed {seed}: tanks too close");
        }
    }

    [Fact]
    public void PlacementFallbackFindsDryCell()
    {
        var s = Flat(100, (0, 0), (0, 0));
        s.World.Landscape = new LandscapeDef { Id = 0, Name = "T", Mode = GenMode.Plain, Generated = true, HasWater = true, WaterLevel = 20 };
        for (int x = 80; x < 90; x++)
        for (int y = 80; y < 90; y++) s.World.Height[x, y] = 40;
        TankPlacement.Place(s);
        AssertSpawn(s);
        Assert.All(s.AllTanks, t => Assert.True(t.X is >= 80 and < 90 && t.Y is >= 80 and < 90, $"{t.X},{t.Y}"));
    }

    [Theory, InlineData(1u), InlineData(2u), InlineData(3u), InlineData(4u), InlineData(5u)]
    public void DolphinHitsAcrossHugeMapInWind(uint seed)
    {
        var s = Flat(150, (10, 10), (130, 120));
        s.Settings.AirResistance = true; s.Settings.Wind = true; s.WindStrength = 10; s.WindBearing = 45;
        s.Rng.Seed = seed; s[1].Type = PlayerType.Dolphin;
        var shot = AiPlayer.ChooseShot(s, 1);
        var r = Ballistics.Fly(s, 1, shot.Weapon, shot.Casing, Ballistics.LaunchPoint(s, s[1]),
            Ballistics.LaunchVelocity(s[1], shot.Power, shot.Bearing, shot.Elevation), false);
        double miss = Math.Sqrt(Math.Pow(r.Impact.X - 130, 2) + Math.Pow(r.Impact.Y - 120, 2));
        Assert.True(miss <= 8, $"missed by {miss:0.0} cells at {r.Impact.X:0},{r.Impact.Y:0}");
    }

    [Theory]
    [InlineData(Biome.Hills, 100, 2), InlineData(Biome.Archipelago, 150, 8), InlineData(Biome.City, 150, 0)]
    public void BigMapSoak(Biome biome, int size, int water)
    {
        var settings = new MatchSettings
        {
            Seed = 11, Rounds = 2, MaxShots = 25, StartCash = 10000, AirResistance = true, Wind = true,
            Generated = GeneratedMap.Default(biome, size) with { Water = water },
            Players = new()
            {
                new("A", PlayerType.Goldfish), new("B", PlayerType.Owl),
                new("C", PlayerType.Fox), new("D", PlayerType.Dolphin),
            },
        };
        var engine = new MatchEngine(settings) { AiDecide = AiPlayer.ChooseShot };
        engine.StartMatch();
        var s = engine.State;
        var damaged = new HashSet<int>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int guard = 0; s.Phase != MatchPhase.MatchOver && guard < 2000; guard++)
        {
            var events = new List<GameEvent>();
            if (s.Phase == MatchPhase.Shopping) engine.StartRound();
            else if (s.Phase == MatchPhase.RoundOver) engine.BeginRoundSetup();
            else
            {
                events.AddRange(engine.BeginTurn());
                if (s.Phase == MatchPhase.Playing) events.AddRange(engine.PlayComputerTurn());
            }
            if (events.Any(e => e is TankDamagedEvent)) damaged.Add(s.Round);
            foreach (var e in events.OfType<TankMovedEvent>().Where(e => e.Kind == MoveKind.Teleport && s.World.HasWater))
                Assert.True(s.World.Height[(int)e.To.X, (int)e.To.Y] >= s.World.WaterLevel, $"teleported into water at {e.To.X},{e.To.Y}");
        }
        Assert.Equal(MatchPhase.MatchOver, s.Phase);
        Assert.Equal(new[] { 1, 2 }, damaged.OrderBy(r => r));
        Assert.True(clock.Elapsed.TotalSeconds < 60, $"took {clock.Elapsed.TotalSeconds:0} s");
    }

    [Theory, InlineData(12), InlineData(18)]
    public void AiDoesNotFlameOutOfReach(int cells)
    {
        for (uint seed = 1; seed <= 30; seed++)
        {
            var s = Flat(150, (60, 60), (60 + cells, 60));
            s.Rng.Seed = seed; s[1].Type = PlayerType.Dolphin;
            s[1].Weapons[(int)WeaponId.Flamethrower] = 5;
            s[1].Ai.Target = s[1].Ai.LastTarget = 2; s[1].Ai.ShotsAtTarget = 5;   // first shots are always plain shells
            Assert.NotEqual(WeaponId.Flamethrower, AiPlayer.ChooseShot(s, 1).Weapon);
        }
    }

    /// <summary>How far (cells) a gravity shield at the unshielded impact point (the owner being shot at) moves the impact.</summary>
    private static double ShieldShift(int n)
    {
        double range = Shot(Flat(n, (5, 25), (5, 45)), 5, 25, 45).Impact.X - 5;
        var s = Flat(n, (5, 25), (5 + range, 27));
        var plain = Shot(s, 5, 25, 45).Impact;
        s[2].Utilities[(int)UtilityId.GravityShield] = 1;
        var damped = Shot(s, 5, 25, 45).Impact;
        return Math.Abs(plain.X - damped.X);
    }

    [Theory, InlineData(100), InlineData(150)]
    public void GravityShieldStillDeflectsOnBigMap(int n)
    {
        double classic = ShieldShift(50), big = ShieldShift(n);
        Assert.True(big >= classic * 0.75, $"shift {big:0.00} cells, classic {classic:0.00}");
    }

    [Fact]
    public void ClassicEdgeStillOffMap() => Assert.True(Shot(Flat(50, (30, 30), (10, 10)), 45, 25, 40).OffMap);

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
