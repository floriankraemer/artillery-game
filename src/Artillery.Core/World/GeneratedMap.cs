namespace Artillery.Core.World;

/// <summary>Biomes of the map generator (terrain generator design, "Generator").</summary>
public enum Biome { Hills, Desert, Arctic, Archipelago, Canyon, Volcanic, Lunar, City }

/// <summary>Adjustable generator parameters, each 0..10.</summary>
public enum MapSlider { Relief, Roughness, Water, Features, Vegetation }

/// <summary>Parameters of a generated map (terrain generator design, "Generator"). A slider a biome does not use is 0 by default.</summary>
public sealed record GeneratedMap(Biome Biome, int Size, int Relief, int Roughness, int Water, int Features, int Vegetation)
{
    public const int Large = 100, Huge = 150, SliderMax = 10;

    /// <summary>Slider defaults of a biome.</summary>
    public static GeneratedMap Default(Biome biome, int size = Large) => biome switch
    {
        Biome.Desert => new(biome, size, 4, 3, 0, 3, 3),
        Biome.Arctic => new(biome, size, 5, 3, 4, 4, 0),
        Biome.Archipelago => new(biome, size, 4, 4, 7, 4, 5),
        Biome.Canyon => new(biome, size, 7, 4, 0, 4, 2),
        Biome.Volcanic => new(biome, size, 5, 5, 0, 4, 0),
        Biome.Lunar => new(biome, size, 3, 4, 0, 4, 0),
        Biome.City => new(biome, size, 5, 0, 0, 6, 0),
        _ => new(biome, size, 5, 4, 2, 3, 5),
    };

    public int Get(MapSlider s) => s switch
    {
        MapSlider.Relief => Relief,
        MapSlider.Roughness => Roughness,
        MapSlider.Water => Water,
        MapSlider.Features => Features,
        _ => Vegetation,
    };

    public GeneratedMap With(MapSlider s, int value) => s switch
    {
        MapSlider.Relief => this with { Relief = value },
        MapSlider.Roughness => this with { Roughness = value },
        MapSlider.Water => this with { Water = value },
        MapSlider.Features => this with { Features = value },
        _ => this with { Vegetation = value },
    };

    /// <summary>Forces every value into its valid range.</summary>
    public GeneratedMap Clamped()
    {
        static int C(int v) => Math.Clamp(v, 0, SliderMax);
        return new GeneratedMap(Enum.IsDefined(Biome) ? Biome : Biome.Hills, Size >= 125 ? Huge : Large,
            C(Relief), C(Roughness), C(Water), C(Features), C(Vegetation));
    }

    /// <summary>Text form used by saved settings and the lobby: "Hills,100,5,4,2,3,5".</summary>
    public string Encode() => string.Join(",", Biome, Size, Relief, Roughness, Water, Features, Vegetation);

    /// <summary>Reads <see cref="Encode"/> output; false on a wrong field count, a non-number or an unknown biome.</summary>
    public static bool TryParse(string text, out GeneratedMap map)
    {
        map = Default(Biome.Hills);
        var f = (text ?? "").Split(',');
        if (f.Length != 7) return false;
        int biome = Array.IndexOf(Enum.GetNames<Biome>(), f[0]);
        if (biome < 0) return false;
        var v = new int[6];
        for (int i = 0; i < v.Length; i++)
            if (!int.TryParse(f[i + 1], out v[i])) return false;
        map = new GeneratedMap((Biome)biome, v[0], v[1], v[2], v[3], v[4], v[5]).Clamped();
        return true;
    }
}
