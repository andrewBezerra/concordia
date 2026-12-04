# Main-session tables (generated)

Primary set: 12 concordia runs (batch 20261204-044559) and 12 baseline runs. All batches: 103 runs.

## Per run (main session only)

| Task | Variant | Run | Turns | Main cost | Cache read | Cache write | Input | Output | Ctx first/median/max | dotnet calls/failed | Thin turns | Subagents |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 1 | 15 | $0.84 | $0.17 | $0.22 | $0.000 | $0.45 | 30k/46k/60k | 4/3 | 8 | - |
| L01 | baseline | 2 | 11 | $0.59 | $0.11 | $0.17 | $0.000 | $0.31 | 30k/38k/50k | 2/0 | 6 | - |
| L01 | baseline | 3 | 10 | $0.61 | $0.10 | $0.17 | $0.000 | $0.34 | 30k/41k/51k | 2/0 | 5 | - |
| L01 | concordia | 1 | 17 | $0.90 | $0.22 | $0.28 | $0.000 | $0.40 | 35k/51k/73k | 2/0 | 9 | $0.32 |
| L01 | concordia | 2 | 15 | $0.77 | $0.19 | $0.24 | $0.000 | $0.34 | 35k/56k/65k | 2/0 | 8 | $0.30 |
| L01 | concordia | 3 | 11 | $0.66 | $0.13 | $0.22 | $0.000 | $0.30 | 33k/53k/61k | 1/0 | 6 | $0.29 |
| L02 | baseline | 1 | 12 | $1.03 | $0.14 | $0.24 | $0.000 | $0.65 | 30k/48k/65k | 2/1 | 2 | - |
| L02 | baseline | 2 | 8 | $0.91 | $0.08 | $0.22 | $0.000 | $0.60 | 30k/46k/61k | 3/1 | 3 | - |
| L02 | baseline | 3 | 10 | $0.82 | $0.11 | $0.21 | $0.000 | $0.51 | 30k/44k/59k | 2/0 | 3 | - |
| L02 | concordia | 1 | 16 | $0.86 | $0.22 | $0.25 | $0.000 | $0.39 | 36k/59k/66k | 3/1 | 10 | $0.42 |
| L02 | concordia | 2 | 17 | $0.90 | $0.23 | $0.25 | $0.000 | $0.42 | 36k/59k/67k | 8/5 | 11 | $0.37 |
| L02 | concordia | 3 | 10 | $0.66 | $0.12 | $0.22 | $0.000 | $0.32 | 36k/57k/60k | 3/0 | 6 | $0.40 |
| L03 | baseline | 1 | 10 | $0.72 | $0.11 | $0.20 | $0.000 | $0.41 | 30k/45k/56k | 4/1 | 3 | - |
| L03 | baseline | 2 | 12 | $0.95 | $0.13 | $0.22 | $0.000 | $0.60 | 30k/45k/61k | 4/1 | 4 | - |
| L03 | baseline | 3 | 8 | $0.61 | $0.08 | $0.18 | $0.000 | $0.36 | 30k/42k/52k | 2/0 | 3 | - |
| L03 | concordia | 1 | 16 | $0.82 | $0.22 | $0.26 | $0.000 | $0.34 | 36k/59k/69k | 4/2 | 9 | $0.56 |
| L03 | concordia | 2 | 15 | $0.80 | $0.20 | $0.26 | $0.000 | $0.34 | 35k/56k/69k | 4/2 | 9 | $0.52 |
| L03 | concordia | 3 | 16 | $0.73 | $0.21 | $0.24 | $0.000 | $0.29 | 36k/56k/64k | 3/1 | 10 | $0.42 |
| L04 | baseline | 1 | 14 | $0.93 | $0.16 | $0.22 | $0.000 | $0.54 | 31k/48k/61k | 3/1 | 5 | - |
| L04 | baseline | 2 | 9 | $0.78 | $0.09 | $0.21 | $0.000 | $0.48 | 31k/43k/58k | 1/1 | 3 | - |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.000 | $0.55 | 31k/46k/61k | 3/1 | 4 | - |
| L04 | concordia | 1 | 12 | $0.69 | $0.15 | $0.22 | $0.000 | $0.32 | 36k/57k/61k | 2/0 | 7 | $0.44 |
| L04 | concordia | 2 | 10 | $0.57 | $0.11 | $0.20 | $0.000 | $0.27 | 36k/47k/56k | 2/0 | 6 | $0.45 |
| L04 | concordia | 3 | 12 | $0.69 | $0.15 | $0.23 | $0.000 | $0.30 | 36k/57k/63k | 2/0 | 8 | $0.41 |

## Medians

| Task | Variant | Runs | Turns | Main cost | Cache read | Cache write | Output | Ctx first | Ctx median | Ctx max | Subagents | Whole run |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 3 | 11 | $0.61 | $0.11 | $0.17 | $0.34 | 30k | 41k | 51k | - | $0.63 |
| L01 | concordia | 3 | 15 | $0.77 | $0.19 | $0.24 | $0.34 | 35k | 53k | 65k | $0.30 | $1.07 |
| L02 | baseline | 3 | 10 | $0.91 | $0.11 | $0.22 | $0.60 | 30k | 46k | 61k | - | $0.92 |
| L02 | concordia | 3 | 16 | $0.86 | $0.22 | $0.25 | $0.39 | 36k | 59k | 66k | $0.40 | $1.27 |
| L03 | baseline | 3 | 10 | $0.72 | $0.11 | $0.20 | $0.41 | 30k | 45k | 56k | - | $0.75 |
| L03 | concordia | 3 | 16 | $0.80 | $0.21 | $0.26 | $0.34 | 36k | 56k | 69k | $0.52 | $1.32 |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.54 | 31k | 46k | 61k | - | $0.89 |
| L04 | concordia | 3 | 12 | $0.69 | $0.15 | $0.22 | $0.30 | 36k | 57k | 61k | $0.44 | $1.10 |
| all | baseline | 12 | 10 | $0.83 | $0.11 | $0.22 | $0.49 | 30.0k | 45.0k | 60.0k | - | $0.85 |
| all | concordia | 12 | 15 | $0.75 | $0.20 | $0.24 | $0.33 | 36.0k | 56.0k | 65.0k | $0.41 | $1.14 |

## Mean tokens and phases per run

| Variant | Runs | Cache read tokens | Cache write tokens | Output tokens | Turns | Main cost | Thin turns $ (n) | dotnet calls/failed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | 12 | 0.45M | 43k | 19.3k | 10.8 | $0.806 | $0.19 (4.1) | 2.7/0.8 |
| concordia | 12 | 0.70M | 49k | 13.4k | 13.9 | $0.755 | $0.31 (8.2) | 3.0/0.9 |

Phase per turn is a heuristic on tool names and commands. For baseline, `triage` is the exploration before the first edit. Mean over runs.

| Phase | Base turns | Base $ | Base time | Concordia turns | Concordia $ | Concordia time |
| --- | --- | --- | --- | --- | --- | --- |
| triage | 4.2 | $0.227 | 110s | 1.4 | $0.126 | 27s |
| briefing | 0.0 | $0.000 | 0s | 1.1 | $0.051 | 45s |
| wait/poll | 0.0 | $0.000 | 0s | 1.2 | $0.027 | 32s |
| implement | 3.3 | $0.338 | 106s | 4.0 | $0.336 | 278s |
| build/test | 2.2 | $0.191 | 62s | 2.0 | $0.079 | 131s |
| review | 0.0 | $0.000 | 0s | 3.1 | $0.082 | 160s |
| fix after review | 0.0 | $0.000 | 0s | 0.2 | $0.011 | 9s |
| final report | 1.0 | $0.051 | 22s | 1.0 | $0.043 | 47s |

## Tool calls and bytes returned (mean per run)

| Tool | Base calls | Base bytes | Concordia calls | Concordia bytes |
| --- | --- | --- | --- | --- |
| Agent | 0.0 | 0 | 2.1 | 3727 |
| Bash | 7.9 | 18470 | 8.2 | 19788 |
| Edit | 2.1 | 382 | 4.3 | 1041 |
| PowerShell | 0.2 | 180 | 0.0 | 0 |
| Read | 1.2 | 381 | 5.2 | 6804 |
| TaskStop | 0.0 | 0 | 0.1 | 13 |
| ToolSearch | 0.0 | 0 | 0.1 | 0 |
| Write | 1.9 | 459 | 3.2 | 765 |

## Review handling in concordia runs

| Group | Runs | Review phase $ | Fix phase $ | Turns | Main cost | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| accepted first time | 12 | $0.082 | $0.011 | 13.9 | $0.76 | $0.41 |

Read of a file already printed by a shell command: 0.25 per concordia run, 1.25 per baseline run. Red check by `git stash`: 3 of 12 concordia runs. NuGet version lookups: 0.58 per concordia run, 0.58 per baseline run.

## By batch (all batches, medians)

| Batch | Variant | Runs | Turns | Main cost | Whole run | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| 20261202-222807 | baseline | 6 | 10.5 | $0.83 | $0.85 | $0.01 |
| 20261202-222807 | concordia | 6 | 18.0 | $1.04 | $2.03 | $1.04 |
| 20261203-024245 | concordia | 6 | 20.5 | $1.13 | $2.36 | $1.26 |
| 20261203-112821 | baseline | 6 | 10.0 | $0.83 | $0.84 | $0.01 |
| 20261203-112821 | concordia | 6 | 18.5 | $1.06 | $2.24 | $1.22 |
| 20261203-165554 | concordia | 12 | 16.5 | $0.90 | $1.46 | $0.51 |
| 20261203-195224 | concordia | 12 | 20.5 | $1.01 | $1.49 | $0.50 |
| 20261203-221016 | concordia | 12 | 20.5 | $1.02 | $1.42 | $0.46 |
| 20261204-020951 | concordia | 1 | 14.0 | $0.93 | $1.43 | $0.50 |
| 20261204-022219 | concordia | 12 | 13.5 | $0.76 | $1.41 | $0.54 |
| 20261204-044350 | concordia | 12 | 12.5 | $0.72 | $1.12 | $0.38 |
| 20261204-044559 | concordia | 12 | 15.0 | $0.75 | $1.14 | $0.41 |

Calibration: whole-session estimate vs `cost-state`, 103 runs, median error 2.0%, max 38.2%.
