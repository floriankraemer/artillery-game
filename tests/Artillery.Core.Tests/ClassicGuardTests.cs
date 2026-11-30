using Artillery.Core.Ai;
using Artillery.Core.Match;
using Artillery.Core.Util;
using Artillery.Core.World;
using Xunit;

namespace Artillery.Core.Tests;

/// <summary>
/// Pins classic (50x50) behaviour while the map size became variable (terrain generator design, anti-goals).
/// The expected hashes were captured before that change: never edit them to make a test pass.
/// </summary>
public class ClassicGuardTests
{
    private ulong _h = 14695981039346656037;   // FNV-1a 64

    private void Add(long v)
    {
        for (int i = 0; i < 8; i++) { _h ^= (byte)(v >> (8 * i)); _h *= 1099511628211; }
    }

    private void AddWorld(WorldState w)
    {
        for (int x = -5; x <= 55; x++)
        for (int y = -5; y <= 55; y++) { Add(w.Height[x, y]); Add(w.Props[x, y]); Add(w.Effects[x, y]); }
    }

    [Fact]
    public void ClassicLandscapesUnchanged()
    {
        for (int id = 1; id <= 27; id++)
            foreach (uint seed in new uint[] { 1, 777 })
            {
                var w = new WorldState();
                var rng = new TpRandom(seed);
                TerrainGenerator.Generate(w, LandscapeCatalog.Get(id), rng);
                AddWorld(w);
                Add(rng.Next(1000000));
            }
        Assert.Equal(6913523544454364372UL, _h);
    }

    [Theory]
    [InlineData(7u, 3114268818417913186UL)]
    [InlineData(42u, 6900503051922013404UL)]
    public void ClassicAiMatchUnchanged(uint seed, ulong expected)
    {
        var settings = new MatchSettings
        {
            Seed = seed, Rounds = 5, MaxShots = 10, StartCash = 10000, AirResistance = true, Wind = true,
            Players = new()
            {
                new("A", PlayerType.Goldfish), new("B", PlayerType.Owl),
                new("C", PlayerType.Fox), new("D", PlayerType.Dolphin),
            },
            Landscapes = new() { 2, 13, 14, 22, 24 },
        };
        var engine = new MatchEngine(settings) { AiDecide = AiPlayer.ChooseShot };
        engine.StartMatch();
        var s = engine.State;
        int guard = 0;
        while (s.Phase != MatchPhase.MatchOver && guard++ < 20000)
        {
            switch (s.Phase)
            {
                case MatchPhase.Shopping: engine.StartRound(); break;
                case MatchPhase.Playing: engine.BeginTurn(); if (s.Phase == MatchPhase.Playing) engine.PlayComputerTurn(); break;
                case MatchPhase.RoundOver: engine.BeginRoundSetup(); break;
            }
            foreach (var t in s.AllTanks)
            {
                Add(BitConverter.DoubleToInt64Bits(t.X)); Add(BitConverter.DoubleToInt64Bits(t.Y)); Add(BitConverter.DoubleToInt64Bits(t.Z));
                Add(t.Hull); Add(t.Shield); Add(t.Cash);
            }
        }
        AddWorld(s.World);
        Add(s.Rng.Next(1000000));
        Assert.Equal(expected, _h);
    }
}
