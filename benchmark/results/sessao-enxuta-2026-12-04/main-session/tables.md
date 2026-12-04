# Main-session tables (generated)

Primary set: 12 concordia runs (batch 20261204-022219) and 12 baseline runs. All batches: 79 runs.

## Per run (main session only)

| Task | Variant | Run | Turns | Main cost | Cache read | Cache write | Input | Output | Ctx first/median/max | dotnet calls/failed | Thin turns | Subagents |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 1 | 15 | $0.84 | $0.17 | $0.22 | $0.000 | $0.45 | 30k/46k/60k | 4/3 | 8 | - |
| L01 | baseline | 2 | 11 | $0.59 | $0.11 | $0.17 | $0.000 | $0.31 | 30k/38k/50k | 2/0 | 6 | - |
| L01 | baseline | 3 | 10 | $0.61 | $0.10 | $0.17 | $0.000 | $0.34 | 30k/41k/51k | 2/0 | 5 | - |
| L01 | concordia | 1 | 15 | $0.76 | $0.20 | $0.25 | $0.000 | $0.31 | 35k/57k/67k | 1/1 | 9 | $0.55 |
| L01 | concordia | 2 | 17 | $0.91 | $0.23 | $0.28 | $0.000 | $0.40 | 35k/50k/73k | 2/1 | 11 | $0.54 |
| L01 | concordia | 3 | 22 | $0.97 | $0.31 | $0.30 | $0.000 | $0.36 | 35k/55k/77k | 3/1 | 16 | $0.53 |
| L02 | baseline | 1 | 12 | $1.03 | $0.14 | $0.24 | $0.000 | $0.65 | 30k/48k/65k | 2/1 | 2 | - |
| L02 | baseline | 2 | 8 | $0.91 | $0.08 | $0.22 | $0.000 | $0.60 | 30k/46k/61k | 3/1 | 3 | - |
| L02 | baseline | 3 | 10 | $0.82 | $0.11 | $0.21 | $0.000 | $0.51 | 30k/44k/59k | 2/0 | 3 | - |
| L02 | concordia | 1 | 14 | $0.94 | $0.21 | $0.29 | $0.000 | $0.44 | 35k/69k/76k | 4/2 | 7 | $0.77 |
| L02 | concordia | 2 | 13 | $0.84 | $0.18 | $0.27 | $0.000 | $0.40 | 35k/63k/70k | 2/0 | 6 | $0.71 |
| L02 | concordia | 3 | 16 | $1.07 | $0.27 | $0.35 | $0.000 | $0.45 | 35k/80k/87k | 1/0 | 9 | $0.67 |
| L03 | baseline | 1 | 10 | $0.72 | $0.11 | $0.20 | $0.000 | $0.41 | 30k/45k/56k | 4/1 | 3 | - |
| L03 | baseline | 2 | 12 | $0.95 | $0.13 | $0.22 | $0.000 | $0.60 | 30k/45k/61k | 4/1 | 4 | - |
| L03 | baseline | 3 | 8 | $0.61 | $0.08 | $0.18 | $0.000 | $0.36 | 30k/42k/52k | 2/0 | 3 | - |
| L03 | concordia | 1 | 11 | $0.66 | $0.13 | $0.22 | $0.000 | $0.31 | 35k/55k/60k | 2/0 | 6 | $0.49 |
| L03 | concordia | 2 | 13 | $0.65 | $0.16 | $0.21 | $0.000 | $0.28 | 35k/53k/59k | 5/2 | 8 | $0.44 |
| L03 | concordia | 3 | 15 | $0.74 | $0.19 | $0.24 | $0.000 | $0.31 | 35k/53k/64k | 3/0 | 10 | $0.48 |
| L04 | baseline | 1 | 14 | $0.93 | $0.16 | $0.22 | $0.000 | $0.54 | 31k/48k/61k | 3/1 | 5 | - |
| L04 | baseline | 2 | 9 | $0.78 | $0.09 | $0.21 | $0.000 | $0.48 | 31k/43k/58k | 1/1 | 3 | - |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.000 | $0.55 | 31k/46k/61k | 3/1 | 4 | - |
| L04 | concordia | 1 | 11 | $0.69 | $0.15 | $0.25 | $0.000 | $0.30 | 35k/61k/66k | 2/0 | 6 | $0.75 |
| L04 | concordia | 2 | 11 | $0.77 | $0.14 | $0.24 | $0.000 | $0.38 | 35k/55k/65k | 3/1 | 6 | $0.51 |
| L04 | concordia | 3 | 13 | $0.68 | $0.16 | $0.22 | $0.000 | $0.30 | 35k/56k/61k | 3/0 | 7 | $0.68 |

## Medians

| Task | Variant | Runs | Turns | Main cost | Cache read | Cache write | Output | Ctx first | Ctx median | Ctx max | Subagents | Whole run |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 3 | 11 | $0.61 | $0.11 | $0.17 | $0.34 | 30k | 41k | 51k | - | $0.63 |
| L01 | concordia | 3 | 17 | $0.91 | $0.23 | $0.28 | $0.36 | 35k | 55k | 73k | $0.54 | $1.45 |
| L02 | baseline | 3 | 10 | $0.91 | $0.11 | $0.22 | $0.60 | 30k | 46k | 61k | - | $0.92 |
| L02 | concordia | 3 | 14 | $0.94 | $0.21 | $0.29 | $0.44 | 35k | 69k | 76k | $0.71 | $1.71 |
| L03 | baseline | 3 | 10 | $0.72 | $0.11 | $0.20 | $0.41 | 30k | 45k | 56k | - | $0.75 |
| L03 | concordia | 3 | 13 | $0.66 | $0.16 | $0.22 | $0.31 | 35k | 53k | 60k | $0.48 | $1.15 |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.54 | 31k | 46k | 61k | - | $0.89 |
| L04 | concordia | 3 | 11 | $0.69 | $0.15 | $0.24 | $0.30 | 35k | 56k | 65k | $0.68 | $1.37 |
| all | baseline | 12 | 10 | $0.83 | $0.11 | $0.22 | $0.49 | 30.0k | 45.0k | 60.0k | - | $0.85 |
| all | concordia | 12 | 14 | $0.76 | $0.18 | $0.25 | $0.34 | 35.0k | 56.0k | 67.0k | $0.54 | $1.41 |

## Mean tokens and phases per run

| Variant | Runs | Cache read tokens | Cache write tokens | Output tokens | Turns | Main cost | Thin turns $ (n) | dotnet calls/failed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | 12 | 0.45M | 43k | 19.3k | 10.8 | $0.806 | $0.19 (4.1) | 2.7/0.8 |
| concordia | 12 | 0.75M | 54k | 14.1k | 14.2 | $0.807 | $0.29 (8.4) | 2.6/0.7 |

Phase per turn is a heuristic on tool names and commands. For baseline, `triage` is the exploration before the first edit. Mean over runs.

| Phase | Base turns | Base $ | Base time | Concordia turns | Concordia $ | Concordia time |
| --- | --- | --- | --- | --- | --- | --- |
| triage | 4.2 | $0.227 | 110s | 0.5 | $0.056 | 0s |
| briefing | 0.0 | $0.000 | 0s | 1.7 | $0.121 | 48s |
| wait/poll | 0.0 | $0.000 | 0s | 1.4 | $0.034 | 21s |
| implement | 3.3 | $0.338 | 106s | 4.0 | $0.355 | 142s |
| build/test | 2.2 | $0.191 | 62s | 2.1 | $0.091 | 101s |
| review | 0.0 | $0.000 | 0s | 3.2 | $0.089 | 108s |
| fix after review | 0.0 | $0.000 | 0s | 0.4 | $0.016 | 5s |
| final report | 1.0 | $0.051 | 22s | 1.0 | $0.044 | 22s |

## Tool calls and bytes returned (mean per run)

| Tool | Base calls | Base bytes | Concordia calls | Concordia bytes |
| --- | --- | --- | --- | --- |
| Agent | 0.0 | 0 | 2.8 | 5569 |
| Bash | 7.9 | 18470 | 7.8 | 19642 |
| Edit | 2.1 | 382 | 6.2 | 1455 |
| PowerShell | 0.2 | 180 | 0.0 | 0 |
| Read | 1.2 | 381 | 6.1 | 7935 |
| TaskStop | 0.0 | 0 | 0.1 | 16 |
| ToolSearch | 0.0 | 0 | 0.1 | 0 |
| Write | 1.9 | 459 | 2.8 | 666 |

## Review handling in concordia runs

| Group | Runs | Review phase $ | Fix phase $ | Turns | Main cost | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| accepted first time | 12 | $0.089 | $0.016 | 14.2 | $0.81 | $0.59 |

Read of a file already printed by a shell command: 0.67 per concordia run, 1.25 per baseline run. Red check by `git stash`: 2 of 12 concordia runs. NuGet version lookups: 0.67 per concordia run, 0.58 per baseline run.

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

Calibration: whole-session estimate vs `cost-state`, 79 runs, median error 1.6%, max 5.5%.
