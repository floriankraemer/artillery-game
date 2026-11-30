# Third-party licenses

Artillery3D itself is GPL-3.0-or-later (`LICENSE`). The packaged builds also contain:

| Component | License | Files | Source of the texts |
|---|---|---|---|
| Godot Engine 4.7 (export template, GodotSharp) | MIT, plus its bundled libraries | `godot/LICENSE.txt`, `godot/COPYRIGHT.txt` | `godotengine/godot`, tag `4.7-stable` |
| .NET 8 runtime | MIT, plus third-party notices | `dotnet/LICENSE.TXT`, `dotnet/THIRD-PARTY-NOTICES.TXT` | `dotnet/runtime`, tag `v8.0.34` |

Update these files when the Godot or .NET version changes. `tools/build-release.ps1` puts them into every build.
