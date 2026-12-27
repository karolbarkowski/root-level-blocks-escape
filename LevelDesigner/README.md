# Level designer (prototype)

Designs whole levels (outline, gates, blocks, types and specials) by searching directly for how the entire solution plays. `LevelGenerator` instead fills a fixed layout and optimises the moves before the first exit.

```powershell
dotnet build LevelDesigner -c Release
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll design --out designed --count 60 --shapes all --campaign true --seed 21 --seconds 4 --min-score 96
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll measure Game/BlocksEscape/Assets/Levels
```

- `--shapes all` includes the shapes of five cells and more (plus, U, 2×3, 3×3, ...), whose models are `BIG_SHAPES` in `Game/BlocksEscape/Blender/animals.py`; `--shapes game` leaves them out.
- `--campaign true` follows the game's six sections: no specials, then arrows, frozen, layers and hay bales one section at a time, then all of them. Without it, specials are spread by difficulty.
- The game's 3,000 levels are a `--style neat --campaign true` run (see below) with 28 of the hand-drawn boards placed where their difficulty fits, and 29 weak or clashing levels swapped for ones from extra runs. To replace them, swap the `.json` files in `Game/BlocksEscape/Assets/Levels`; Unity repacks them on import. The scene's `LevelMap` sets the levels per location and how many of each are free, which `FreeLevels` in `UnlockTestMenu.cs` repeats.
- Output is ordinary `block-puzzle/v2` JSON with a solution replayed by `BlockPuzzle.Core`, ordered from easy to hard. Runs are time-limited, so a seed doesn't reproduce a set exactly.

## Gate rules

`Rules.cs` holds two rules every level must meet; `measure` lists the levels that break them.

1. No block starts at a gate it can leave through (a tap would be enough). Sleeping blocks count too.
2. Every gate is exactly as wide as the widest block that can leave through it, so there are no oversized or unusable gates, and no two gates of one type side by side.

The search narrows, regrows and closes gates while it moves the blocks (`Opening.cs`), so a level is designed around its final gates.

## Levels drawn by hand

`handmade/levels.txt` has 65 boards drawn as text, designed without the search. `compose` checks them (gate rules, known shapes, solvable) and writes level files; it never changes a drawing. The notation is explained in `Compose.cs`.

```powershell
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll compose LevelDesigner/handmade/levels.txt --out handmade-out --first 61
```

Add `--moves true` to see the solutions.

## The hand-drawn style

`--style neat` generates boards in the style of the hand-drawn ones: tidy symmetrical outlines, one gate per type, mirrored blocks that want mirrored exits, two-layer blocks, and often a hay bale in the middle.

```powershell
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll design --out neat --count 30 --shapes all --style neat --seed 101 --seconds 7 --states 40000 --min-score 90 --from 16 --to 70
```

`--from` and `--to` are the setup moves (moves that only clear the way) of the first and last level.

No two levels of one run share a pen, not even mirrored or upside down, while the unused pens last. `NeatBoards.Pens` builds them all (4,797; the `pens` command counts them).

With `--campaign true` the run is the whole game: ten locations, waves of ten levels with a breather after each peak, and `--to` as the setup moves of the hardest levels. Two-layer blocks come first (level 11), then hay bales, sleeping blocks and arrows with locations 2, 3 and 4. `--every`, `--start` and `--end` generate only part of it, as a sample:

```powershell
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll design --out sample --count 3000 --campaign true --shapes all --style neat --seed 7 --seconds 5 --states 40000 --min-score 88 --to 50 --every 97
```

## Why it is fast

Removing or peeling a block only frees space and advances the freeze counter, and any other move can be undone. So taking an exit is never a mistake, and a level is solvable exactly when "find the nearest exit, take it, repeat" clears it. `PhaseSolver` does that; the setup moves needed before each exit are the level's rhythm (`phaseDepths`). Its solutions are valid but not shortest (about 25% longer in an 18-level sample).

## Files

- `PhaseSolver.cs`: solver and rhythm. `Measure.cs`: the same numbers for existing levels.
- `Boards.cs`: symmetric outlines and wide gates. `Shapes.cs`: block shapes.
- `Designer.cs`: recipes (centrepiece, mirror, pinwheel, chunky, jigsaw, lanes) and the annealing search with its score.
- `Opening.cs`: gate widths during the search. `Rules.cs`: the gate rules. `Compose.cs`: boards drawn as text.
- `Produce.cs`: difficulty ramp and output.
- `preview/`: playable page comparing sets; `python build.py <game-shapes folder> <all-shapes folder>` rebuilds it.
