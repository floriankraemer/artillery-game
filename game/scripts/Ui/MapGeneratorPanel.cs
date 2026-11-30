using Godot;
using Artillery.Core.World;

namespace Artillery.Game.Ui;

/// <summary>Generator tab of the setup screen: biome, size and sliders (terrain generator design, "Setup screen").</summary>
public partial class MapGeneratorPanel : VBoxContainer
{
    /// <summary>The player changed a parameter (sliders: on release).</summary>
    public event Action? Changed;
    public event Action? NewPreviewRequested;

    private readonly Dictionary<Biome, Button> _biomes = new();
    private readonly Dictionary<int, Button> _sizes = new();
    private readonly Dictionary<MapSlider, (Label label, HSlider slider)> _sliders = new();
    private GeneratedMap _value = GeneratedMap.Default(Biome.Hills);
    private bool _built, _dragging;

    public GeneratedMap Value
    {
        get => _value;
        set { _value = value.Clamped(); Sync(); }
    }

    public override void _Ready()
    {
        AddChild(UiKit.Lbl("Biome", "Heading"));
        var biomes = new GridContainer { Columns = 4 };
        AddChild(biomes);
        foreach (var b in Enum.GetValues<Biome>())
        {
            // picking a biome loads its slider defaults and keeps the size
            var btn = Toggle(b.ToString(), () => Pick(GeneratedMap.Default(b, _value.Size)));
            _biomes[b] = btn; biomes.AddChild(btn);
        }

        var sizes = new HBoxContainer();
        AddChild(sizes);
        sizes.AddChild(UiKit.Lbl("Size"));
        foreach (var (size, name) in new[] { (GeneratedMap.Large, "Large 100x100"), (GeneratedMap.Huge, "Huge 150x150") })
        {
            var btn = Toggle(name, () => Pick(_value with { Size = size }));
            _sizes[size] = btn; sizes.AddChild(btn);
        }

        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 14);
        AddChild(grid);
        foreach (var s in Enum.GetValues<MapSlider>()) AddSlider(grid, s);

        var buttons = new HBoxContainer();
        AddChild(buttons);
        buttons.AddChild(UiKit.Btn("Reset biome", () => Pick(GeneratedMap.Default(_value.Biome, _value.Size))));
        buttons.AddChild(UiKit.Btn("New preview", () => NewPreviewRequested?.Invoke()));

        _built = true;
        Sync();
    }

    private static Button Toggle(string text, Action onPressed)
    {
        var b = new Button { Text = text, ToggleMode = true, CustomMinimumSize = new Vector2(150, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b.AddThemeFontSizeOverride("font_size", 15);
        b.Pressed += onPressed;
        return b;
    }

    private void AddSlider(GridContainer grid, MapSlider which)
    {
        var label = UiKit.Lbl(which.ToString());
        label.CustomMinimumSize = new Vector2(130, 0);
        var slider = new HSlider
        {
            MinValue = 0, MaxValue = GeneratedMap.SliderMax, Step = 1,
            CustomMinimumSize = new Vector2(160, 24), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        slider.ValueChanged += v =>
        {
            _value = _value.With(which, (int)v);
            SyncLabel(which);
            if (!_dragging) Changed?.Invoke();           // keyboard or wheel
        };
        slider.DragStarted += () => _dragging = true;
        slider.DragEnded += changed => { _dragging = false; if (changed) Changed?.Invoke(); };
        grid.AddChild(label); grid.AddChild(slider);
        _sliders[which] = (label, slider);
    }

    private void Pick(GeneratedMap map)
    {
        Value = map;
        Changed?.Invoke();
    }

    private void SyncLabel(MapSlider s)
        => _sliders[s].label.Text = MapGenerator.Uses(_value.Biome, s) ? $"{s}  {_value.Get(s)}" : s.ToString();

    private void Sync()
    {
        if (!_built) return;
        foreach (var (biome, b) in _biomes) b.SetPressedNoSignal(biome == _value.Biome);
        foreach (var (size, b) in _sizes) b.SetPressedNoSignal(size == _value.Size);
        foreach (var (which, (label, slider)) in _sliders)
        {
            bool used = MapGenerator.Uses(_value.Biome, which);
            slider.SetValueNoSignal(_value.Get(which));
            slider.Editable = used;
            slider.Modulate = label.Modulate = used ? Colors.White : new Color(1, 1, 1, 0.35f);
            SyncLabel(which);
        }
    }
}
