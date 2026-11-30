using Godot;
using Artillery.Game.World;

namespace Artillery.Game.Battle;

/// <summary>
/// 3D compass dial showing the wind (WIND-AND-SETTINGS, Display). Rendered in its own viewport with a camera that copies
/// the orientation of the battle camera, so the arrow stays parallel to the wind direction on the terrain.
/// N = bearing 0, E = bearing 90 (same scale as the aiming bearing).
/// </summary>
public partial class WindRose : VBoxContainer
{
    private const float CameraDistance = 6f;

    private readonly Camera3D _camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Size = 3.1f, Current = true };
    private readonly MeshInstance3D _arrow = new() { Name = "Arrow" };
    private readonly Label _text = new() { HorizontalAlignment = HorizontalAlignment.Center };

    public override void _Ready()
    {
        var frame = new SubViewportContainer { MouseFilter = MouseFilterEnum.Ignore };
        var view = new SubViewport
        {
            Size = new Vector2I(170, 170), OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X,
        };
        frame.AddChild(view);
        AddChild(frame);

        var mat = WorldMath.VertexColorMaterial(unshaded: true);
        var dial = new MeshBuilder();
        dial.Cone(new Vector3(0, -0.14f, 0), 1f, 1f, 0.12f, 32, new Color(0.2f, 0.23f, 0.31f), new Color(0.24f, 0.27f, 0.36f));
        for (int i = 0; i < 4; i++)
        {
            bool alongZ = i % 2 == 0;
            var dir = new Vector3(0, 0, -1).Rotated(Vector3.Up, i * Mathf.Pi / 2);
            dial.Box(dir * 0.88f, alongZ ? new Vector3(0.05f, 0.03f, 0.2f) : new Vector3(0.2f, 0.03f, 0.05f), new Color(0.7f, 0.74f, 0.85f));
        }
        view.AddChild(new MeshInstance3D { Name = "Dial", Mesh = dial.ToMesh(), MaterialOverride = mat });

        var arrow = new MeshBuilder();
        arrow.Arrow(-0.75f, 0.8f, 0.2f, 0.6f, 0.55f, 0.16f, new Color(1f, 0.9f, 0.2f));
        _arrow.Mesh = arrow.ToMesh();
        _arrow.MaterialOverride = mat;
        view.AddChild(_arrow);

        string[] names = { "N", "E", "S", "W" };
        for (int i = 0; i < 4; i++)
            view.AddChild(new Label3D
            {
                Text = names[i], FontSize = 64, PixelSize = 0.0055f, OutlineSize = 14, NoDepthTest = true,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = i == 0 ? new Color(1f, 0.55f, 0.45f) : Colors.White,
                Position = WorldMath.SimDir(Math.Cos(i * Math.PI / 2), -Math.Sin(i * Math.PI / 2)) * 1.28f,
            });
        view.AddChild(_camera);

        _text.AddThemeFontSizeOverride("font_size", 15);
        AddChild(_text);
    }

    /// <summary>Points the arrow toward the bearing the wind blows to; hides it when calm.</summary>
    public void SetWind(int strength, int bearing)
    {
        _arrow.Visible = strength > 0;
        _arrow.Rotation = new Vector3(0, WorldMath.BearingToYaw(bearing), 0);
        _text.Text = strength > 0 ? $"Wind {strength} · {bearing}°" : "Wind calm";
    }

    /// <summary>Copies the battle camera orientation (call every frame).</summary>
    public void SetView(Basis orientation) => _camera.Transform = new Transform3D(orientation, orientation.Z * CameraDistance);
}
