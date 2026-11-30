# Terrain Generator and Big Maps Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Procedural map generator with eight biomes on 100x100 and 150x150 maps, selectable from Game Setup.

**Architecture:** The map's playable side `N` becomes a per-instance property of `Heightmap`/`CellMap`/`WorldState`; all sim and view bounds derive from it. A new `MapGenerator` sits beside the untouched classic `TerrainGenerator`. Range factor `k = N/50` is applied in one place, `Ballistics.Fly`.

**Tech Stack:** C# / net8.0 (Artillery.Core), xUnit, Godot 4.7 mono.

**Spec:** `docs/superpowers/specs/2026-11-30-terrain-generator-design.md`

## Global Constraints

- Branch `feature/terrain-generator` (already checked out).
- Core never references Godot. All randomness via a passed `TpRandom` / `MatchState.Rng`; never `System.Random`, never time.
- Classic maps (`N = 50`) behave exactly as before: terrain, shots, AI, RNG sequence. Task 1's guard stays green and its constants are never edited.
- Every new behaviour for big maps is gated on `N > 50` / `k > 1`, or on generated maps.
- XML doc comments on new public API citing the spec section.
- Green before each commit: `dotnet build Artillery3D.slnx` and `dotnet test tests/Artillery.Core.Tests` (baseline: 142 passed, 1 old warning CS0169 in `BattleScene.cs`).
- Commit messages end with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.

## Review Focus

1. Water slider at 10 with relief at 0: a person expects dry places to start on, not drowned tanks (Task 5).
2. A classic match after a Huge generated one in the same session: map is 50 again and plays as before (Task 2).
3. Weapons used beyond cell 50 on a big map: blasts, fire, teleport and air strike work there (Task 3).
4. A damaged or hand-edited saved/lobby map value (unknown biome, size 70): no crash (Task 5).
5. AI on a water-heavy Huge map with wind: it still hits and never teleports into water (Task 7).

## File Structure

| File | Role |
|---|---|
| `src/Artillery.Core/World/Heightmap.cs`, `CellMap.cs` | sized storage |
| `src/Artillery.Core/Match/MatchState.cs` | `WorldState.Resize`, `Play`, `Scale` |
| `src/Artillery.Core/World/GeneratedMap.cs` (new) | `Biome`, `MapSlider`, parameter record, text codec |
| `src/Artillery.Core/World/MapGenerator.cs` (new) | generator; split per-biome shaping into `MapGenerator.Biomes.cs` if over ~300 lines |
| `Physics/Ballistics.cs`, `Combat/*.cs`, `Ai/AiPlayer.cs`, `World/TankPlacement.cs`, `Match/MatchEngine.cs`, `MatchSettings.cs` | derive bounds from `N`, scaling, integration |
| `game/scripts/World/{WorldMath,TerrainView}.cs`, `Camera/CameraRig.cs`, `Battle/BattleScene.cs`, `Main.cs` | big-map view |
| `game/scripts/Ui/MapGeneratorPanel.cs` (new), `SetupScreen.cs`, `MultiplayerScreen.cs`, `Net/NetSession.cs` | UI and online |
| `tests/Artillery.Core.Tests/{ClassicGuardTests,BigMapTests,MapGeneratorTests}.cs` (new) | tests |

---

### Task 1: Classic guard

**Files:** Create `tests/Artillery.Core.Tests/ClassicGuardTests.cs`. No production changes.

- [ ] **Step 1: Write the tests** with placeholder expected value `0`. Hash is FNV-1a 64 over values fed as `long`. Do not use `Heightmap.Min/Max` (they change in Task 2); loop literal `-5..55`.

```csharp
[Fact] public void ClassicLandscapesUnchanged()   // ids 1..27 x seeds {1, 777}: Height, Props, Effects at -5..55, then rng.Next(1000000)
    => Assert.Equal(Expected, hash);

[Theory, InlineData(7u), InlineData(42u)]
public void ClassicAiMatchUnchanged(uint seed)    // 4 players Goldfish/Owl/Fox/Dolphin, Landscapes {2,13,14,22,24}, Rounds 5, MaxShots 10,
                                                  // StartCash 10000, AirResistance = true, Wind = true; same loop as AiSoakTests.
                                                  // Hash after every turn: each tank's X,Y,Z (DoubleToInt64Bits), Hull, Shield, Cash; end: heights + Rng.Next(1000000)
```

- [ ] **Step 2: Run** `dotnet test tests/Artillery.Core.Tests --filter ClassicGuard`. Expected: 3 FAIL, each message showing the actual hash.
- [ ] **Step 3:** Paste the actual hashes as expected constants. Run again: 3 PASS. Run once more to confirm they are stable.
- [ ] **Step 4: Commit** `test: pin classic terrain and match behaviour`

### Task 2: Sized map

**Files:** Modify `World/Heightmap.cs`, `World/CellMap.cs`, `Match/MatchState.cs`, `World/TerrainGenerator.cs` (only `Generate`), `Combat/Blast.cs:99`, `Combat/EffectTicker.cs:43`, `tests/.../AiTests.cs:19`. Create `tests/.../BigMapTests.cs`.

**Interfaces (Produces):**
- `Heightmap(int play = Heightmap.DefaultPlay)`; `const int Min = -5, PlayMin = 1, DefaultPlay = 50`; instance `int Play`, `int Max` (`Play + 5`), `bool InStorage(int x, int y)`, `bool Interior(int x, int y)` (`x > 1 && x < Play && y > 1 && y < Play`). Remove `Size`, `PlayMax`.
- `CellMap(int play = 50)`.
- `WorldState.Resize(int play)` (replaces the three maps only if the size differs; otherwise leaves them), `int Play`, `double Scale` (`Play / 50.0`). `Height`, `Effects`, `Props` get private setters.

- [ ] **Step 1: Failing tests** in `BigMapTests.cs`:

```csharp
[Theory, InlineData(50), InlineData(100), InlineData(150)]
public void HeightmapStoresItsSize(int n)
{
    var h = new Heightmap(n);
    h[n + 5, n + 5] = 7; h[n + 6, 0] = 9;
    Assert.Equal(7, h[n + 5, n + 5]); Assert.Equal(0, h[n + 6, 0]);
    h.SetBorder(3); Assert.Equal(3, h[n, n / 2]); Assert.Equal(3, h[n / 2, n]);
}

[Fact] public void ClassicGenerateRestoresSize50AfterBigMap()
{
    var big = new WorldState(); big.Resize(150);
    TerrainGenerator.Generate(big, LandscapeCatalog.Get(14), new TpRandom(5));
    var fresh = new WorldState(); TerrainGenerator.Generate(fresh, LandscapeCatalog.Get(14), new TpRandom(5));
    Assert.Equal(50, big.Play); Assert.Equal(1.0, big.Scale);
    for (int x = -5; x <= 55; x++) for (int y = -5; y <= 55; y++) Assert.Equal(fresh.Height[x, y], big.Height[x, y]);
}
```

- [ ] **Step 2:** Run `dotnet test tests/Artillery.Core.Tests`. Expected: compile errors (no such constructor/`Resize`).
- [ ] **Step 3: Implement.** `Smooth8`/`SetBorder` run over `1..Play`, `Smooth5` over `1..Play-1`. `TerrainGenerator.Generate` calls `world.Resize(50)` first; nothing else in that file changes.
- [ ] **Step 4:** All tests pass, guard included.
- [ ] **Step 5: Commit** `refactor: give maps a per-instance size`

### Task 3: Sim bounds follow the map size

**Files:** Modify `Combat/Blast.cs`, `Combat/Specials.cs`, `Combat/EffectTicker.cs`, `Physics/Ballistics.cs:215-218`, `Ai/AiPlayer.cs` (teleport candidates), `Match/MatchEngine.cs` (initial bearing target). Test `BigMapTests.cs`.

**Interfaces:** Consumes Task 2. Produces test helper `internal static MatchState Flat(int n, params (double x, double y)[] tanks)` in `BigMapTests`: world resized to `n`, all storage cells height 10, `Landscape = LandscapeCatalog.Get(1)`, default gravity/air, tanks with `Hull = 100`, `Z = 10.5`.

Map each literal by meaning (`N = world.Play`):

| Literal in code | Becomes |
|---|---|
| `Blast.Inside` | `Heightmap.Interior` |
| upper `49` / `50` / `48` / `47` / `45` used as a **coordinate** | `N-1` / `N` / `N-2` / `N-3` / `N-5` |
| `25,25` map centre | `N/2` |
| AI `rng.Next(46) + 2` | `rng.Next(N - 4) + 2` |

Not coordinates, leave alone: `45` in `VolcanoPlacement` (height), `Elevation = 45`, effect radii, heights such as `55`.

- [ ] **Step 1: Failing tests** (all on `Flat(150, (130,130), (100,100))`):
  - `CraterWorksFarOut`: `Blast.Crater` at (130,120), radius 5 → `Height[130,120] < 10`.
  - `NapalmBurnsFarOut`: `Specials.Apply` with the `WeaponEffect.Napalm` weapon at (130,120) → some fire cell within 5 of it.
  - `TeleportFarOutKeepsTankAlive`: teleporter to (130,60) → tank 1 `Hull == 100`, `|X-130| <= 2`, `|Y-60| <= 2`.
  - `AirStrikeHitsFarTarget`: click (120,120) → some cell with `x,y > 100` is below 10.
  - `ShellFliesPast50`: `Ballistics.Fly` from (60,60,11), power 40, bearing 0, elevation 45 → `!OffMap`, `Impact.X > 70`.
  - `ClassicEdgeStillOffMap`: same shot on `Flat(50, (30,30), (10,10))` from (45,25) → `OffMap`.
- [ ] **Step 2:** Run; expected: the five 150-map tests FAIL.
- [ ] **Step 3: Implement** per the table. Check with `grep -rnE "\b(25|45|46|47|48|49|50)\b" src/Artillery.Core --include=*.cs` and account for every remaining hit outside `TerrainGenerator`, `LandscapeCatalog`, `ItemCatalog`, `TankPlacement` (Task 6).
- [ ] **Step 4:** All tests pass, guard included.
- [ ] **Step 5: Commit** `feat: sim works on maps of any size`

### Task 4: Range scaling and sub-steps

**Files:** Modify `Physics/Ballistics.cs`. Test `BigMapTests.cs`.

**Interfaces:** `Fly`'s signature is unchanged; AI and engine get the scaling for free.

- [ ] **Step 1: Failing tests:**

```csharp
static double Range(int n, bool air, bool wind)   // Flat(n,(5,5),(5,40)); s.Settings.AirResistance = air; if wind: Settings.Wind, WindStrength 10, WindBearing 90.
                                                  // Fly from (5,25,11), LaunchVelocity(tank, 45, 0, 45); return (Impact.X - 5), and expose Impact.Y - 25 as drift.
[Theory, InlineData(100, 2.0), InlineData(150, 3.0)]
public void RangeScalesWithMap(int n, double k)   // air false and true: Assert.InRange(Range(n)/Range(50), k * 0.97, k * 1.03)
[Fact] public void WindDriftScalesWithMap()       // |drift150| / |drift50| in 2.85..3.15
[Fact] public void FastShellDoesNotSkipRidge()
{   // Flat(150): for off = 0.0, 0.1, ... 1.4: Height[40, y] = 15 for all y;
    // Fly from (10 + off, 25, 11), power 100, bearing 0, elevation 5 -> Assert.True(Impact.X < 41.5)
}
[Fact] public void SmartCruiseReachesDistantTank()  // Flat(150,(10,10),(130,130)), casing SmartCruise, power 50, bearing toward target -> impact within 3 cells of tank 2
```

- [ ] **Step 2:** Run; expected: range, drift and ridge tests FAIL.
- [ ] **Step 3: Implement.** With `k = w.Scale`: after the `LaunchScale`/booster line, `vx *= k; vy *= k` (not `vz`, not smart cruise's `sc`, and not when `sds`: the spec keeps satellite launch unchanged); `wind` becomes `(wind.X * k, wind.Y * k)`. When `k > 1`, casing is not Tunneling, Rolling, Cruise or SmartCruise, and not `sds`: right after the position update, sample the segment from the previous position at `ceil(max(|vx|,|vy|) / 0.45)` equal steps; at the first sample with `HeightAt + 0.1 >= z`, move `x, y, z` there (the existing hit logic then fires).
- [ ] **Step 4:** All tests pass, guard included.
- [ ] **Step 5: Commit** `feat: shot range scales with map size`

### Task 5: Generator

**Files:** Create `World/GeneratedMap.cs`, `World/MapGenerator.cs`, `tests/.../MapGeneratorTests.cs`. Modify `World/LandscapeDef.cs` (add `bool Generated`).

**Interfaces (Produces):**

```csharp
public enum Biome { Hills, Desert, Arctic, Archipelago, Canyon, Volcanic, Lunar, City }
public enum MapSlider { Relief, Roughness, Water, Features, Vegetation }
public sealed record GeneratedMap(Biome Biome, int Size, int Relief, int Roughness, int Water, int Features, int Vegetation)
{
    public static GeneratedMap Default(Biome biome, int size = 100);
    public int Get(MapSlider s); public GeneratedMap With(MapSlider s, int value);
    public GeneratedMap Clamped();                         // Size -> 150 if >= 125 else 100; sliders 0..10; unknown biome -> Hills
    public string Encode();                                // "Hills,100,5,4,2,3,5"
    public static bool TryParse(string text, out GeneratedMap map);   // false on wrong field count, non-number, unknown biome; values Clamped
}
public static class MapGenerator
{
    public static bool Uses(Biome biome, MapSlider slider);
    /// Resizes world, sets Landscape/Gravity/AirResistance, fills heights, effects, props. Returns the number of features placed.
    public static int Generate(WorldState world, GeneratedMap spec, TpRandom rng);
}
```

**Values:**
- Base: layered value noise on a lattice of `rng` values (3-4 octaves; only `+ - * /` and `Math.Sqrt`, so peers agree bit for bit). Relief scales amplitude, Roughness the weight of the fine octaves. Heights stay in `0..100`.
- Water 0 means no water. Otherwise `WaterLevel` is the height quantile for a flooded share of `slider * 7 %`.
- Guarantee: at least 15 % of cells in `5..N-5` are dry (`h >= WaterLevel + 5` when there is water) with no effect; lower the water level or raise land until true.
- Border: ring at `1` and `N` is set to 0 after generation, as classic.
- Prop counts proportional to `N*N * Vegetation`.

| Biome | PaletteScheme | Shaping | Features = | Specials | Unused sliders |
|---|---|---|---|---|---|
| Hills | 6 | smooth hills | rivers (0..3) | Tree, TreeDark | – |
| Desert | 14 | dune ridges | pyramids (0..8) | Palm, Bush | – |
| Arctic | 11 | plateaus | ice channels (0..5) | `MeltsTerrain` | Vegetation |
| Archipelago | 12 | islands in sea | islands (`4 + 2*slider`) | Tree, TreeDark | – |
| Canyon | 4 | high mesas | gorges (`1 + slider/2`) | Palm | – |
| Volcanic | 13 | ash plains, cones | volcanoes (`1 + slider/2`) | lava effect 22 in vents; Water renders as lava | Vegetation |
| Lunar | 1 | plain | craters (`5 + 4*slider`), scaled by area | gravity 0.008, air 0.9999 | Water, Vegetation |
| City | 1 | street grid | built blocks (density) | `Light = 0.1`, Relief = building height | Water, Vegetation, Roughness |

Other biomes use default gravity and air.

- [ ] **Step 1: Failing tests** (`[MemberData]` over 8 biomes x sizes 100, 150):
  - `DeterministicAndSane`: two runs with seed 777 give equal heights, props, effects; `Play == Size`; `Landscape.Generated`; border all 0; heights `0..100`.
  - `DifferentSeedsDiffer`.
  - `AlwaysHasDrySpawnGround`: for Water in {default, 10} and Relief in {0, 10}: dry share (definition above) `>= 0.15`.
  - `SlidersChangeWhatTheyName`: for each biome and each used slider, value 9 vs value 1 at seed 3 strictly increases: Relief → height standard deviation; Roughness → mean absolute neighbour difference; Water → share of cells `<= WaterLevel`; Features → returned count; Vegetation → prop cells.
  - `EncodeRoundTrips`, and `TryParseRejectsGarbage`: `""`, `"Moon,100,1,1,1,1,1"`, `"Hills,x,1,1,1,1,1"` return false; `"Hills,70,99,1,1,1,1"` returns true with Size 100, Relief 10.
- [ ] **Step 2:** Run; expected: compile errors.
- [ ] **Step 3: Implement.** Per-biome slider defaults are your choice; keep each biome visibly distinct in shape, not only colour.
- [ ] **Step 4:** All tests pass.
- [ ] **Step 5: Commit** `feat: add procedural map generator`

### Task 6: Match integration, placement, settings codec

**Files:** Modify `Match/MatchSettings.cs`, `Match/MatchEngine.cs` (`BeginRoundSetup`), `World/TankPlacement.cs`, `game/scripts/Net/NetSession.cs:390-419`. Test `BigMapTests.cs`.

**Interfaces:**
- Consumes `GeneratedMap`, `MapGenerator.Generate`.
- Produces `MatchSettings.Generated` (`GeneratedMap?`, null = classic).
- `NetSession.Encode` appends field index 10: `Generated?.Encode() ?? ""`. `Decode`: non-empty field 10 that fails `TryParse` → return null.

Placement for `N > 50`: position `rng.Next(N - 10) + 5`; initial spacing `min(base * k, (N-10) * (players == 2 ? 0.7 : 0.5))` where base is the existing 45/40/35. On `Landscape.Generated` only: cells with any effect are rejected; if 1000 attempts fail, take the dry, effect-free cell in `5..N-5` farthest from placed tanks (scan order, no RNG). `N = 50` classic path is untouched.

- [ ] **Step 1: Failing tests:**
  - `GeneratedMatchUsesGenerator`: settings with `Generated = GeneratedMap.Default(Biome.Hills, 150)` → after `StartMatch`, `World.Play == 150`; `LandscapeUsage` all 0; second round's heights differ from the first.
  - `TanksSpawnDryAndApart`: every biome, both sizes, 4 players, seeds 1..10, Water 10 → each tank in `5..N-5`, ground `>= WaterLevel + 5` if water, no effect under it, pairwise distance `>= 15`.
  - `PlacementFallbackFindsDryCell`: a generated-flag world where only a 10x10 patch is dry → both tanks on the patch.
- [ ] **Step 2:** Run; expected: compile errors (`Generated`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Tests and `dotnet build Artillery3D.slnx` pass. The codec lives in the Godot project, so it is checked by Task 9's online run; `TryParse` itself is covered in Task 5.
- [ ] **Step 5: Commit** `feat: play matches on generated maps`

### Task 7: AI on big maps

**Files:** Modify `Ai/AiPlayer.cs`. Test `BigMapTests.cs`.

All of it only when `k > 1`, with no extra `rng` calls on the classic path:
- attempts limit `(int)(200 * k)`; `tol` capped at 7;
- after a miss, add to `bearing` the wrapped difference `Bearing(to target) - Bearing(to impact)` and keep it for the next attempt (do not reset it to the direct bearing);
- after `ApplyNoise`: `power = p0 + (power - p0) / k`, `bearing = b0 + (bearing - b0) / k` (values before noise); the gravity-shield bearing offset is divided by `k` too;
- `ChooseWeapon` receives `Pas.Round(dist / k)`.

- [ ] **Step 1: Failing tests:**
  - `DolphinHitsAcrossHugeMapInWind`: `Flat(150,(10,10),(130,120))`, shooter Dolphin, air on, wind strength 10 across the line of fire; fly the chosen shot → impact within 8 cells of tank 2, for seeds 1..5.
  - `BigMapSoak`: four AI skills, `Generated` = Hills 100, Archipelago 150 (Water 8), City 150; Rounds 2, MaxShots 25, StartCash 10000, air and wind on. Match reaches `MatchOver`; some tank takes damage in every round; no tank is teleported onto water. Test finishes under 60 s.
- [ ] **Step 2:** Run; expected: `DolphinHits...` FAILS.
- [ ] **Step 3: Implement.** If a computer turn at 150 takes over 1 s, report it rather than lowering the attempt limit silently.
- [ ] **Step 4:** All tests pass, guard included.
- [ ] **Step 5: Commit** `feat: AI aims correctly on big maps`

### Task 8: Battle view

**Files:** Modify `game/scripts/World/WorldMath.cs`, `TerrainView.cs`, `Camera/CameraRig.cs`, `Battle/BattleScene.cs`, `Main.cs`.

**Interfaces:**
- `WorldMath.Center` becomes `{ get; private set; }`; `WorldMath.SetMapSize(int play)` sets `(play + 1) / 2f`. `TerrainView.Build` calls it first.
- `CameraRig.MapScale` (float, default 1), set by `BattleScene` after `Build`.
- `Main` option `--map=<GeneratedMap.Encode()>`: sets `Generated` in the `--shot` and `--autoplay` settings.

Values: `TerrainView` uses `1..N` everywhere (grid, mesh, skirt, water box, props, `SampleHeight`; reallocate the grid when `N` changes). Pick clamps to `1..N`, ray length `400 * k`; camera `Far 600 * k`; max zoom `160 * k`; shadow distance `160 * k`; Plan distance `60 * k`; Side/Iso distance `preset * (1 + (k-1)/2)`. When `k > 1`: focus = current tank at the start of each turn; Plan view focuses the map centre. `k = 1` looks as today.

- [ ] **Step 1: Implement**, plus a `GD.Print` of the terrain rebuild time in `--shot`/`--autoplay` runs.
- [ ] **Step 2:** `dotnet build Artillery3D.slnx` and `tools/smoke.ps1`: `SMOKE OK`.
- [ ] **Step 3: Screenshots** into the session scratchpad, run for `Hills,150,5,4,3,3,5`, `City,100,5,0,0,5,0` and with no `--map`:
  `<godot console exe> --path game -- --shot=<scratchpad>/a.png --after=3 --map=... [--view=plan]`.
  Look at each image: whole map in Plan view, terrain centred, tanks on the ground, water inside the slab; the classic one matches a shot taken from `master`.
- [ ] **Step 4:** Autoplay a Huge match (`--autoplay --map=...`): ends with `AUTOPLAY DONE`, no `ERROR` lines. Rebuild time under 50 ms; if over, split the ground mesh into 50x50 chunks, rebuild, and measure again.
- [ ] **Step 5: Commit** `feat: show big maps in battle`

### Task 9: Setup screen, online, docs

**Files:** Create `game/scripts/Ui/MapGeneratorPanel.cs`. Modify `Ui/SetupScreen.cs`, `Ui/MultiplayerScreen.cs:258`, `Main.cs` (`MpTestLobby`), `README.md`, `docs/GAME-MECHANICS.md` (§8: short "Generated maps" subsection linking the spec).

**Interfaces:** `MapGeneratorPanel : VBoxContainer` with `GeneratedMap Value { get; set; }`, `event Action? Changed`, `event Action? NewPreviewRequested`.

Layout (spec "Setup screen"): tab buttons `Classic landscapes` | `Map generator` at the top of the right column; the classic tab is today's panel unchanged. Generator tab: `Biome` toggle buttons (4 per row), `Size` `Large 100x100` / `Huge 150x150`, sliders `Relief`, `Roughness`, `Water`, `Features`, `Vegetation` (0..10, disabled and dimmed when `!MapGenerator.Uses`), `Reset biome`, `New preview`. Choosing a biome loads its defaults and keeps the size. `Changed` fires on biome/size click and slider release (`DragEnded`; keyboard changes too).

`SetupScreen`: preview regenerates on `Changed`; `New preview` changes only the preview seed; label `preview: Hills 100x100`; preview camera distance and zoom limits scale with `k`. `Collect` sets `Generated` only when the generator tab is active. Config keys in section `match`: `map_source` (`classic`/`generated`), `map_spec` (`Encode()`); missing or unparsable → classic. `Reset` returns to the classic tab and `Default(Hills)`. Lobby summary: `Air resistance on · Hills 100x100` when generated.

- [ ] **Step 1: Implement.** Follow the existing code-built style (`UiKit`, tabs in `SetupScreen.cs`).
- [ ] **Step 2:** Build and smoke test pass. Screenshot with `--mpscreen=setup --mpshot=<scratchpad>/setup.png` (check `Main.MpShot` for the exact form): nothing clipped at the default window size on both tabs.
- [ ] **Step 3: Manual check:** pick each biome, move sliders, Save, Reset, Load, Start; switch back to classic and start; put `map_spec="x"` in the config and open Setup (no error, classic tab).
- [ ] **Step 4: Online check** using the headless two-process test in `docs/MULTIPLAYER.md`, once classic and once with `MpTestLobby`'s settings given `Generated` when `--map` is passed: no desync reported on either peer.
- [ ] **Step 5:** Full `dotnet test`; guard green.
- [ ] **Step 6: Commit** `feat: map generator in game setup and online play`
