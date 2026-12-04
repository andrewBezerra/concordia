# Main-session tables (generated)

Primary set: 12 concordia runs (batch 20261203-221016) and 12 baseline runs. All batches: 66 runs.

## Per run (main session only)

| Task | Variant | Run | Turns | Main cost | Cache read | Cache write | Input | Output | Ctx first/median/max | dotnet calls/failed | Thin turns | Subagents |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 1 | 15 | $0.84 | $0.17 | $0.22 | $0.000 | $0.45 | 30k/46k/60k | 4/3 | 8 | - |
| L01 | baseline | 2 | 11 | $0.59 | $0.11 | $0.17 | $0.000 | $0.31 | 30k/38k/50k | 2/0 | 6 | - |
| L01 | baseline | 3 | 10 | $0.61 | $0.10 | $0.17 | $0.000 | $0.34 | 30k/41k/51k | 2/0 | 5 | - |
| L01 | concordia | 1 | 31 | $1.59 | $0.51 | $0.35 | $0.000 | $0.73 | 34k/72k/89k | 6/4 | 16 | $0.50 |
| L01 | concordia | 2 | 24 | $1.21 | $0.36 | $0.31 | $0.000 | $0.55 | 34k/64k/79k | 4/2 | 14 | $0.45 |
| L01 | concordia | 3 | 12 | $0.73 | $0.15 | $0.24 | $0.000 | $0.34 | 34k/52k/65k | 2/1 | 4 | $0.45 |
| L02 | baseline | 1 | 12 | $1.03 | $0.14 | $0.24 | $0.000 | $0.65 | 30k/48k/65k | 2/1 | 2 | - |
| L02 | baseline | 2 | 8 | $0.91 | $0.08 | $0.22 | $0.000 | $0.60 | 30k/46k/61k | 3/1 | 3 | - |
| L02 | baseline | 3 | 10 | $0.82 | $0.11 | $0.21 | $0.000 | $0.51 | 30k/44k/59k | 2/0 | 3 | - |
| L02 | concordia | 1 | 20 | $1.06 | $0.31 | $0.30 | $0.000 | $0.45 | 35k/66k/78k | 3/2 | 10 | $0.30 |
| L02 | concordia | 2 | 14 | $0.93 | $0.19 | $0.27 | $0.000 | $0.48 | 35k/57k/71k | 2/1 | 7 | $0.48 |
| L02 | concordia | 3 | 21 | $1.04 | $0.31 | $0.29 | $0.000 | $0.45 | 35k/62k/74k | 2/1 | 11 | $0.56 |
| L03 | baseline | 1 | 10 | $0.72 | $0.11 | $0.20 | $0.000 | $0.41 | 30k/45k/56k | 4/1 | 3 | - |
| L03 | baseline | 2 | 12 | $0.95 | $0.13 | $0.22 | $0.000 | $0.60 | 30k/45k/61k | 4/1 | 4 | - |
| L03 | baseline | 3 | 8 | $0.61 | $0.08 | $0.18 | $0.000 | $0.36 | 30k/42k/52k | 2/0 | 3 | - |
| L03 | concordia | 1 | 26 | $1.20 | $0.41 | $0.33 | $0.000 | $0.46 | 35k/67k/83k | 6/3 | 16 | $0.46 |
| L03 | concordia | 2 | 21 | $0.96 | $0.29 | $0.27 | $0.000 | $0.41 | 35k/55k/70k | 5/3 | 11 | $0.47 |
| L03 | concordia | 3 | 23 | $1.16 | $0.37 | $0.32 | $0.000 | $0.47 | 35k/69k/82k | 6/1 | 11 | $0.53 |
| L04 | baseline | 1 | 14 | $0.93 | $0.16 | $0.22 | $0.000 | $0.54 | 31k/48k/61k | 3/1 | 5 | - |
| L04 | baseline | 2 | 9 | $0.78 | $0.09 | $0.21 | $0.000 | $0.48 | 31k/43k/58k | 1/1 | 3 | - |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.000 | $0.55 | 31k/46k/61k | 3/1 | 4 | - |
| L04 | concordia | 1 | 13 | $0.81 | $0.17 | $0.24 | $0.000 | $0.40 | 35k/57k/64k | 2/1 | 7 | $0.32 |
| L04 | concordia | 2 | 18 | $1.00 | $0.24 | $0.26 | $0.000 | $0.50 | 35k/55k/69k | 5/1 | 7 | $0.30 |
| L04 | concordia | 3 | 16 | $0.80 | $0.20 | $0.23 | $0.000 | $0.38 | 35k/52k/62k | 3/0 | 7 | $0.34 |

## Medians

| Task | Variant | Runs | Turns | Main cost | Cache read | Cache write | Output | Ctx first | Ctx median | Ctx max | Subagents | Whole run |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 3 | 11 | $0.61 | $0.11 | $0.17 | $0.34 | 30k | 41k | 51k | - | $0.63 |
| L01 | concordia | 3 | 24 | $1.21 | $0.36 | $0.31 | $0.55 | 34k | 64k | 79k | $0.45 | $1.66 |
| L02 | baseline | 3 | 10 | $0.91 | $0.11 | $0.22 | $0.60 | 30k | 46k | 61k | - | $0.92 |
| L02 | concordia | 3 | 20 | $1.04 | $0.31 | $0.29 | $0.45 | 35k | 62k | 74k | $0.48 | $1.41 |
| L03 | baseline | 3 | 10 | $0.72 | $0.11 | $0.20 | $0.41 | 30k | 45k | 56k | - | $0.75 |
| L03 | concordia | 3 | 23 | $1.16 | $0.37 | $0.32 | $0.46 | 35k | 67k | 82k | $0.47 | $1.66 |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.54 | 31k | 46k | 61k | - | $0.89 |
| L04 | concordia | 3 | 16 | $0.81 | $0.20 | $0.24 | $0.40 | 35k | 55k | 64k | $0.32 | $1.14 |
| all | baseline | 12 | 10 | $0.83 | $0.11 | $0.22 | $0.49 | 30.0k | 45.0k | 60.0k | - | $0.85 |
| all | concordia | 12 | 20 | $1.02 | $0.30 | $0.28 | $0.45 | 35.0k | 60.0k | 73.0k | $0.46 | $1.42 |

## Mean tokens and phases per run

| Variant | Runs | Cache read tokens | Cache write tokens | Output tokens | Turns | Main cost | Thin turns $ (n) | dotnet calls/failed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | 12 | 0.45M | 43k | 19.3k | 10.8 | $0.806 | $0.19 (4.1) | 2.7/0.8 |
| concordia | 12 | 1.13M | 59k | 18.7k | 19.9 | $1.042 | $0.39 (10.1) | 3.8/1.7 |

Phase per turn is a heuristic on tool names and commands. For baseline, `triage` is the exploration before the first edit. Mean over runs.

| Phase | Base turns | Base $ | Base time | Concordia turns | Concordia $ | Concordia time |
| --- | --- | --- | --- | --- | --- | --- |
| triage | 4.2 | $0.227 | 110s | 1.9 | $0.135 | 31s |
| briefing | 0.0 | $0.000 | 0s | 1.3 | $0.122 | 56s |
| wait/poll | 0.0 | $0.000 | 0s | 1.5 | $0.039 | 21s |
| implement | 3.3 | $0.338 | 106s | 6.3 | $0.358 | 180s |
| build/test | 2.2 | $0.191 | 62s | 2.9 | $0.157 | 136s |
| review | 0.0 | $0.000 | 0s | 3.9 | $0.148 | 112s |
| fix after review | 0.0 | $0.000 | 0s | 1.0 | $0.039 | 24s |
| final report | 1.0 | $0.051 | 22s | 1.0 | $0.045 | 30s |

## Tool calls and bytes returned (mean per run)

| Tool | Base calls | Base bytes | Concordia calls | Concordia bytes |
| --- | --- | --- | --- | --- |
| Agent | 0.0 | 0 | 2.9 | 5073 |
| Bash | 7.9 | 18470 | 13.1 | 30210 |
| Edit | 2.1 | 382 | 3.1 | 634 |
| Monitor | 0.0 | 0 | 0.1 | 26 |
| PowerShell | 0.2 | 180 | 0.0 | 0 |
| Read | 1.2 | 381 | 1.2 | 990 |
| SendMessage | 0.0 | 0 | 0.2 | 41 |
| ToolSearch | 0.0 | 0 | 0.4 | 0 |
| Write | 1.9 | 459 | 2.5 | 606 |

## Review handling in concordia runs

| Group | Runs | Review phase $ | Fix phase $ | Turns | Main cost | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| merge rejected the reviewer answer | 4 | $0.223 | $0.049 | 22.0 | $1.12 | $0.46 |
| accepted first time | 8 | $0.110 | $0.034 | 18.9 | $1.00 | $0.42 |

Read of a file already printed by a shell command: 1.25 per concordia run, 1.25 per baseline run. Red check by `git stash`: 3 of 12 concordia runs. NuGet version lookups: 0.50 per concordia run, 0.58 per baseline run.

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

Calibration: whole-session estimate vs `cost-state`, 66 runs, median error 1.3%, max 4.7%.
