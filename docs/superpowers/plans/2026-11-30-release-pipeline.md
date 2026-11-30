# Release Pipeline Implementation Plan

> Executed inline (superpowers:executing-plans).

**Goal:** `v*` tag builds Windows, Linux and macOS arm64 releases, after fixing two big-map bugs.
**Spec:** `docs/superpowers/specs/2026-11-30-release-pipeline-design.md`

## Global Constraints
Godot 4.7-stable .NET; classic play bit-identical; Core stays Godot-free.

## Review Focus
- Exported game hangs in the smoke test: must time out and fail (`smoke-export.ps1`).
- Tag that is not strict semver: workflow fails before building (`meta` job).
- Manual run from a branch: builds, publishes nothing.
- Local `build-release.ps1` without arguments: behaves as before.
- Players on different operating systems in one online match: floating-point drift; report, not solved here.

## Tasks
- [ ] **1. AI weapon thresholds.** Test `BigMapTests.AiDoesNotFlameOutOfReach` (150 map, tank 12 and 18 cells away,
      Dolphin with flamethrower, 30 seeds: never `Flamethrower`). Fix `AiPlayer.ChooseShot`: pass `dist`, not `dist / k0`. Commit.
- [ ] **2. Gravity shield.** Test `BigMapTests.GravityShieldStillDeflectsOnHugeMap` (shift of the impact at 150
      is at least 0.75 of the shift at 50). Fix in `Ballistics.Fly`, only when `reach > 1`. Commit.
- [ ] **3. Export script.** `build-release.ps1 -Platform windows|linux|macos -Version X.Y.Z[-pre]`;
      `tools/smoke-export.ps1 -Executable <path>` runs `--headless -- --autoplay`, requires `AUTOPLAY DONE`, exit 0, timeout.
      ETC2/ASTC import on in `game/project.godot`. Verify: local Windows build + smoke pass. Commit.
- [ ] **4. Workflow.** `.github/workflows/release.yml`: meta, test, build matrix, draft release;
      pinned sums in `tools/godot-4.7.sha512`; README section. Verify: actionlint. Commit.
- [ ] **5. Review** of the whole branch by a fresh reviewer; fix findings.
