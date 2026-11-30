# Release pipeline and big-map fixes (short design)

## Intent
Pushing a `v*` tag produces downloadable builds, with the same release flow as fx-file-manager.
Two big-map bugs are fixed before the first tag.

## Goals
- Windows x86_64 (`.zip`), Linux x86_64 (`.tar.gz`), macOS arm64 (`.dmg`), each with the .NET runtime bundled.
- Strict semver tag `vX.Y.Z[-pre]`, tests first, smoke test of the exported game before upload,
  draft GitHub release with generated notes and `SHA256SUMS`; `-pre` tags are prereleases.
- `workflow_dispatch` builds everything without publishing.

## Non-goals
Intel macOS, Linux arm64, AppImage/.deb, a rolling `latest` build, paid code signing or notarization.

## Constraints
- Godot 4.7-stable .NET, downloaded from `godotengine/godot-builds` and checked against pinned SHA-512 sums.
- macOS is ad-hoc signed only; release notes explain `xattr -cr /Applications/Artillery3D.app`.
  Bundle id `com.github.floriankraemer.artillery3d`.
- Any platform failing blocks the release.
- Classic (50x50) play stays bit-identical.

## Approaches
1. Native runner per platform, all calling `tools/build-release.ps1` (**picked**): one preset source, real smoke tests.
2. One Ubuntu runner cross-exporting: cheaper, but Windows and macOS builds go untested.
3. Community Godot action or container: less YAML, third-party dependency, duplicated preset.

## Big-map fixes
- AI: weapon-choice thresholds use the real distance in cells, because weapon reaches and radii do not scale.
- Gravity shield: on big maps the per-step damping is raised to the power of the reach factor.

## Left to the builder
Script parameter names, smoke test mechanics.
