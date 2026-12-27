# Level designer (prototype)

Designs whole levels (outline, gates, blocks, types and specials) by searching directly for how the entire solution plays. `LevelGenerator` instead fills a fixed layout and optimises the moves before the first exit.

```powershell
dotnet build LevelDesigner -c Release
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll design --out designed --count 60 --shapes all --campaign true --seed 21 --seconds 4 --min-score 96
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll measure Game/BlocksEscape/Assets/Levels
```

- `--shapes all` includes the shapes of five cells and more (plus, U, 2×3, 3×3, ...), whose models are `BIG_SHAPES` in `Game/BlocksEscape/Blender/animals.py`; `--shapes game` leaves them out.
- `--campaign true` follows the game's six sections: no specials, then arrows, frozen, layers and hay bales one section at a time, then all of them. Without it, specials are spread by difficulty.
- Levels 1-60 of the game came from the command above, 61-120 are drawn by hand (see below). To replace them, swap the `.json` files in `Game/BlocksEscape/Assets/Levels`; Unity repacks them on import. The scene's `LevelMap` sets the levels per field (10 suits up to 1,000 levels, 30 up to 3,000; fields grow by themselves when more don't fit) and how many levels are free, which `FreeLevels` in `UnlockTestMenu.cs` repeats.
- Output is ordinary `block-puzzle/v2` JSON with a solution replayed by `BlockPuzzle.Core`, ordered from easy to hard. Runs are time-limited, so a seed doesn't reproduce a set exactly.

## Gate rules

`Rules.cs` holds two rules every level must meet; `measure` lists the levels that break them.

1. No block starts at a gate it can leave through (a tap would be enough). Sleeping blocks count too.
2. Every gate is exactly as wide as the widest block that can leave through it, so there are no oversized or unusable gates, and no two gates of one type side by side.

The search narrows, regrows and closes gates while it moves the blocks (`Opening.cs`), so a level is designed around its final gates.

## Levels drawn by hand

`handmade/levels.txt` has 60 boards drawn as text, designed without the search. `compose` checks them (gate rules, known shapes, solvable) and writes level files; it never changes a drawing. The notation is explained in `Compose.cs`.

```powershell
dotnet LevelDesigner/bin/Release/net10.0/LevelDesigner.dll compose LevelDesigner/handmade/levels.txt --out handmade-out --first 61
```

Add `--moves true` to see the solutions.

## Why it is fast

Removing or peeling a block only frees space and advances the freeze counter, and any other move can be undone. So taking an exit is never a mistake, and a level is solvable exactly when "find the nearest exit, take it, repeat" clears it. `PhaseSolver` does that; the setup moves needed before each exit are the level's rhythm (`phaseDepths`). Its solutions are valid but not shortest (about 25% longer in an 18-level sample).

## Files

- `PhaseSolver.cs`: solver and rhythm. `Measure.cs`: the same numbers for existing levels.
- `Boards.cs`: symmetric outlines and wide gates. `Shapes.cs`: block shapes.
- `Designer.cs`: recipes (centrepiece, mirror, pinwheel, chunky, jigsaw, lanes) and the annealing search with its score.
- `Opening.cs`: gate widths during the search. `Rules.cs`: the gate rules. `Compose.cs`: boards drawn as text.
- `Produce.cs`: difficulty ramp and output.
- `preview/`: playable page comparing sets; `python build.py <game-shapes folder> <all-shapes folder>` rebuilds it.
