# Terrain generator and big maps: design

## Intent
A procedural terrain generator with parameters that produce different biomes, inspired by the 27 classic
landscapes, on maps of 2x or 3x the current side length. It is reachable from the existing Game Setup screen.

Requested by the user: the generator, parameters/biomes, "at least 2x" and "up to 3x" the current size, a good
fit in the existing UI, a separate branch. Chosen by the user: shot range scales with the map.
Everything else below is a proposal for the user to correct.

## Goals
- Generated maps with a playable side of 100 (2x) or 150 (3x) cells.
- Eight biomes, each adjustable with a few sliders, with a live preview.
- A match on a big map plays like a classic one: same power/angle feel, all tanks reachable, AI can hit.
- Deterministic: same settings and seed give the same map on every peer.

## Non-goals
- Changing the classic 27 landscapes or how they play.
- Mixing classic and generated maps in one match rotation.
- Tank driving, minimap, hand-editing maps, typing or locking a seed, new props, textures or weapons.

## Anti-goals (failure even if it "works")
- A classic match behaves differently than before (terrain, shots, AI, RNG sequence).
- Big maps where tanks cannot reach each other, or the AI practically never hits.
- Biomes that differ only in colour.

## Constraints
- Project rules in `AGENTS.md`: Core has no Godot reference, all randomness via `TpRandom`, xUnit tests,
  `dotnet build Artillery3D.slnx` and `dotnet test tests/Artillery.Core.Tests` green.
- `Heightmap`, `CellMap` and `MatchSettings` are shared contracts. Making the map size a per-instance value
  is a deliberate change to them.
- Branch `feature/terrain-generator`, based on `feature/wind-indicators`.

## Approaches

**Range on big maps**
1. *Range scales with map (chosen by the user).* Whole map is used. Blast radius stays in cells, so aiming is harder.
2. Range unchanged, tanks spawn close. Physics untouched, but most of the map is scenery.
3. Range unchanged, tanks spawn far. Often nobody can hit anybody.

**Map size** (builder's side, one sensible way): the heightmap carries its size. Stretching a 50x50 grid would add no detail.

**Generator** (our call)
1. *New noise-based generator next to the classic one (picked).* Works at any size, parameters map directly to the output, classic maps untouched.
2. Parametrise the classic recipes. Familiar look, but they are full of hard-coded 50s, and changing them risks the classic maps.

## Design

### Map size
- `Heightmap` and `CellMap` get a playable size `N` (50, 100, 150); storage stays `-5..N+5`.
- All hard-coded bounds derive from `N` (49 = N-1, 48 = N-2, 47 = N-3, coordinate 45 = N-5, centre cell
  25 = N/2, view centre 25.5 = (N+1)/2) in physics, blasts, effects, specials, deaths, AI, tank placement and view.
  Each literal is checked by meaning: the volcano placement's 45 is a height and stays. With `N = 50` results are
  identical to today.
- Range factor `k = N / 50`.

### Physics and rules
- Horizontal launch speed and wind acceleration are multiplied by `k`. Vertical speed, gravity and air drag are
  unchanged, so flight time and arc height stay the same and horizontal range grows by exactly `k`.
- Fast shells test terrain at sub-steps (about every 0.45 cell) so they do not pass through ridges. Only when `k > 1`.
- Satellite launch, flamethrower, blast radii and damage are unchanged.
- Casings with their own horizontal behaviour keep their rules. Cruise and rolling travel farther through the faster
  launch. Smart cruise sets its own speed and does not; it is slow but has enough flight steps, and a test confirms
  it reaches distant targets.
- Tank placement: the spawn area is derived from `N` and the minimum spacing grows with it, limited to what the area
  can hold. On generated maps only: no spawning in water or on lava, with a guaranteed dry fallback if random tries
  fail. Classic placement is unchanged.

### AI
- Aim error (bearing offsets and power deviation) is divided by `k`, so the miss distance in cells stays like classic.
- The search gets more attempts (`200 * k`), but its hit tolerance (which grows while searching) is capped so extra
  attempts do not make it sloppier. On big maps the search may also correct bearing, because wind drift grows with `k`.
  Weapon-choice distance thresholds compare `distance / k`. All of this applies only when `k > 1`, so classic matches
  draw the same random numbers as today.
- A computer turn on a 150 map should decide in under 1 s.

### Generator (`World/MapGenerator.cs`)
Input: a `GeneratedMap` record (biome, size, relief, roughness, water, features, vegetation) and a `TpRandom`.
Output: heights, effects, props, and a `LandscapeDef` (palette, light, gravity, air, water level, melting).
Base shape is layered value noise; each biome adds its own shaping. Border ring is handled as classic does.
Each round draws a new map from the match RNG.

| Biome | Inspired by | Shape | "Features" slider means | Specials |
|---|---|---|---|---|
| Hills | Rolling Hills, River Valley | soft hills, a river if water > 0 | number of rivers/valleys | trees |
| Desert | Desert Island, Pyramids | dunes | number of pyramids | palms, bushes |
| Arctic | Glacier, Frozen River | plateaus and ice channels | number of channels | fire melts terrain, water |
| Archipelago | Archipelago | islands in sea | number of islands | water, trees |
| Canyon | Canyon, Plateaus | high mesas, deep gorges | number of gorges | palms |
| Volcanic | Volcano, Lava Sea | cones and ash plains | number of volcanoes | lava in vents, red palette |
| Lunar | Lunar Craters, Red Planet | cratered plain | number of craters | low gravity, no water, no props |
| City | City Blocks | street grid with blocks | building density | dark light, no water |

Sliders are 0..10 with per-biome defaults: **Relief** (flat to mountainous), **Roughness** (smooth to jagged),
**Water** (none to mostly sea), **Features**, **Vegetation**. A slider that means nothing for a biome is greyed out.
Water is capped so that enough dry, flat spawn ground always exists. Prop counts are per area.

### Setup screen
The right-hand panel gets a two-way switch above the current landscape grid. The preview below is shared.

```
 [ Classic landscapes ] [ Map generator ]
 +--------------------------------------------------------+
 | Biome  (Hills)(Desert)(Arctic)(Archipelago)            |
 |        (Canyon)(Volcanic)(Lunar)(City)                 |
 | Size   (Large 100x100) (Huge 150x150)                  |
 | Relief     ---o------    Water      -o--------          |
 | Roughness  ----o-----    Features   ---o------          |
 | Vegetation -----o----    [Reset biome] [New preview]    |
 +--------------------------------------------------------+
 | preview: Hills 100x100                     (3D, orbit)  |
 +--------------------------------------------------------+
```
- Classic tab is today's screen, unchanged. The active tab decides which kind of map the match uses.
- Choosing a biome loads its slider defaults. The preview refreshes when a value changes (on slider release).
- The preview is an example; each round gets a fresh map with the same parameters.
- Left column, Save/Load/Reset and Start stay. Save/Load and Reset include the generator values.

### Online play
`MatchSettings.Generated` (null = classic) is appended to the settings encoding. The lobby summary shows
biome and size instead of the landscape count. Peers need the same build, as today.

### Battle view
- Terrain mesh, skirt, water, props, picking and the sim-to-world centre follow `N`.
- Camera distances, zoom limits and shadow distance scale with `k`. On big maps the camera focuses the current
  tank at the start of its turn; zooming out and the Plan view show the whole map (needed for target clicking).
- Terrain rebuild after an explosion should stay under 50 ms at 150; split the mesh into chunks if it does not.

### Tests
- Classic guard, written **before** any change: hashes of heights for all 27 landscapes at fixed seeds and the
  outcome of a fixed AI-vs-AI match. They must stay identical.
- Generator: deterministic; every biome at both sizes has the right size, a valid border, heights in range and
  enough dry spawn ground; each slider changes the measure it names.
- Range on 100 and 150 is 2x and 3x of 50 (within 3%); a fast shell does not pass through a wall.
- AI soak on big maps with wind on: rounds end and shots hit. Settings encode/decode round trip.
- Manual run: preview, a match on each size, screenshot check.

## Left to the builder
Noise implementation, exact slider-to-number mapping, biome defaults and palettes (reuse existing schemes where
possible), how `N` reaches `WorldMath`, widget styling.
