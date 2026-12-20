# Vanilla Research Tree 1.7.0 preview

Tested against RimWorld 1.7.5041 rev1065 in isolated quicktest colonies. The test pack loaded the release DLL and the separate LayoutProbe assembly. No existing colony was loaded.

## What changed on screen

The industrial era fits into one fewer column in the Russian sample. The minimum vertical clearance stayed at 32 UI units. Compare the same era boundary [before](../Screenshots/1.7.0/base.png) and [after](../Screenshots/1.7.0/finalru.png), or see the [English window](../Screenshots/1.7.0/finalen.png).

Both profiles passed the in-game checks for card bounds, era separators, horizontal scrolling, search, settings, requirement links and return to goal. The three tabs contained 121 main, 40 Anomaly and 20 Vanilla Expanded projects. The probe also exercised 24 synthetic graphs, including cycles, and checked compact packing, independent cards and shared trunks.

## Replaying a layout

Run the following from the repository root in PowerShell 7 with full Git history available. The optional log comes from a test profile with the probe loaded and `-quicktest -layoutprobe -layoutsample`. It supplies IDs, dimensions, layout hints, eras and links. Omit `-Log` to run only the seeded synthetic cases.

~~~powershell
$env:DOTNET_TieredCompilation = '0'
pwsh -NoProfile -File ./Tests/Benchmark.ps1 -Runs 41 -Log ./Player.log
~~~

Each version gets identical inputs, four warmups and 41 timed builds. Allocation is per build on the current thread. Timing covers the layout constructor only, excluding label measurement and rendering. The harness also reverses the input list and checks the new coordinates and routes.

| Input | Tree height | Crossings | Width | Median ms | Allocated KiB |
|---|---:|---:|---:|---:|---:|
| Russian, 121 | 798 | 29 → 21 | 6897 → 6526 | 0.36 → 0.20 | 335 → 95 |
| English, 121 | 525 | 28 → 25 | 8843 → 8519 | 0.35 → 0.16 | 378 → 107 |
| Synthetic, 200 | 798 | 101 → 82 | 11501 → 11133 | 0.81 → 0.63 | 790 → 236 |
| Synthetic, 600 | 798 | 455 → 407 | 30254 → 28711 | 3.06 → 2.71 | 2663 → 797 |
| Synthetic, 1000 | 798 | 964 → 911 | 49707 → 48399 | 6.31 → 6.11 | 5090 → 1685 |

Values compare commit `6e13589` with this preview. A crossing is a pair of unique adjacent segments whose vertical order reverses between columns. Ties at either end do not count. This measures the geometry, not individual rendered pixels. Width and height are in UI units. The layout favors fewer crossings over minimizing every bend. In the 1000-project case at height 798, total vertical travel increased from 334755 to 372499 units.
