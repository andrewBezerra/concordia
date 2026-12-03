# Time, tokens and cost per stage

Medians over runs of the same task size and variant; a stage a run did not enter counts as 0 in that run's values, and `Runs` says how many runs entered it. Wall time comes from the transcripts' timestamps (not `duration_s`). A main-session turn's wall time is the time since the previous turn ended; a subagent's is . Background subagents run while the main session works or waits, so stage walls can add up to more than the run's wall time (the `background wait` line is main-session idle time inside a Stop). Cost per stage is each model's reported cost split by price-weighted tokens, an allocation and not a measurement. Share columns are the median of each run's share of that run's total.

## Small tasks (S01 to S03)

| Variant | Runs | Median wall (s) | Median tokens | Median cost (USD) |
| --- | ---: | ---: | ---: | ---: |
| concordia | 9 | 207 | 269,419 | 0.38 |
| baseline | 9 | 144 | 214,399 | 0.29 |

### Concordia

| Stage | Median wall (s) | Time share | Median tokens | Token share | Input | Output | Cache read | Cache write | Median cost (USD) | Cost share | Median turns | Median tool calls | Runs |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| triage | 49 | 22% | 68,044 | 25% | 4 | 475 | 48,444 | 19,057 | 0.16 | 39% | 2 | 2 | 9/9 |
| test-author | 0 | 0% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 3/9 |
| implementation | 84 | 23% | 80,663 | 15% | 4 | 1,589 | 73,526 | 3,670 | 0.09 | 13% | 2 | 3 | 9/9 |
| review-pack | 25 | 4% | 38,165 | 6% | 2 | 190 | 35,999 | 1,209 | 0.03 | 4% | 1 | 1 | 6/9 |
| reviewers | 26 | 7% | 81,275 | 17% | 8 | 1,663 | 67,662 | 11,942 | 0.11 | 19% | 4 | 3 | 6/9 |
| review-merge | 0 | 0% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 3/9 |
| fixes after review | 0 | 0% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 2/9 |
| gate | 43 | 19% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 9/9 |
| final report | 8 | 3% | 41,824 | 16% | 2 | 740 | 40,159 | 1,100 | 0.04 | 9% | 1 | 0 | 9/9 |
| background wait (idle main session inside a Stop) | 0 | 0% | | | | | | | | | | | |

### Baseline

| Stage | Median wall (s) | Time share | Median tokens | Token share | Input | Output | Cache read | Cache write | Median cost (USD) | Cost share | Median turns | Median tool calls | Runs |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| explore | 47 | 42% | 63,644 | 44% | 4 | 490 | 45,408 | 17,895 | 0.15 | 53% | 2 | 2 | 9/9 |
| edit | 69 | 49% | 39,993 | 27% | 2 | 1,900 | 33,968 | 2,950 | 0.09 | 29% | 1 | 2 | 9/9 |
| test/build | 0 | 0% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 4/9 |
| respond | 7 | 6% | 40,076 | 19% | 2 | 702 | 37,747 | 758 | 0.04 | 10% | 1 | 0 | 9/9 |
| background wait (idle main session inside a Stop) | 0 | 0% | | | | | | | | | | | |

### Extra cost of concordia over baseline, by stage

Pure additions are the stages a plain session has no counterpart for. The main-work row compares triage, implementation, fixes and final report with the whole baseline run. Medians do not add up exactly, and stages that ran concurrently overlap in wall time, so the last row before the total is the difference between the two medians of the run totals minus the rows above it.

| Part | Cost (USD) | Tokens | Wall (s) |
| --- | ---: | ---: | ---: |
| + planner | 0.00 | 0 | 0 |
| + test-author | 0.00 | 0 | 0 |
| + review-pack | +0.03 | +38,165 | +25 |
| + reviewers | +0.11 | +81,275 | +26 |
| + review-merge | 0.00 | 0 | 0 |
| + gate | 0.00 | 0 | +43 |
| main work (triage + implementation + fixes + final report) minus baseline run | +0.01 | -8,717 | +10 |
| rounding of medians, and overlap of concurrent stages | -0.07 | -55,703 | -41 |
| **total extra** | **+0.08** | **+55,020** | **+63** |

### Gate (Stop hook), concordia runs

| Measure | Value |
| --- | ---: |
| Runs | 9 |
| Median Stop hook runs per run | 1 |
| Median blocked Stops per run | 0 |
| Runs with at least one block (retry) | 0/9 |
| Total blocked Stops | 0 |
| Median time in the gate (s) | 42.9 |

## Large tasks (L01 to L04)

| Variant | Runs | Median wall (s) | Median tokens | Median cost (USD) |
| --- | ---: | ---: | ---: | ---: |
| concordia | 18 | 574 | 1,626,744 | 2.26 |
| baseline | 12 | 282 | 476,812 | 0.85 |

### Concordia

| Stage | Median wall (s) | Time share | Median tokens | Token share | Input | Output | Cache read | Cache write | Median cost (USD) | Cost share | Median turns | Median tool calls | Runs |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| triage | 50 | 8% | 74,370 | 4% | 4 | 513 | 50,094 | 23,860 | 0.20 | 9% | 2 | 2 | 18/18 |
| planner | 78 | 11% | 80,576 | 4% | 6 | 6,056 | 54,762 | 19,892 | 0.24 | 10% | 3 | 3 | 13/18 |
| test-author | 151 | 28% | 208,625 | 12% | 15 | 13,108 | 157,946 | 33,909 | 0.28 | 12% | 7.5 | 11 | 18/18 |
| implementation | 180 | 31% | 393,366 | 23% | 14 | 7,894 | 368,702 | 16,100 | 0.38 | 18% | 7 | 8 | 18/18 |
| review-pack | 13 | 2% | 60,360 | 4% | 2 | 240 | 58,015 | 1,649 | 0.04 | 2% | 1 | 1 | 13/18 |
| reviewers | 47 | 8% | 354,978 | 22% | 25 | 8,179 | 232,510 | 121,326 | 0.75 | 34% | 12.5 | 12.5 | 18/18 |
| review-merge | 22 | 4% | 75,315 | 5% | 4 | 1,263 | 69,279 | 3,390 | 0.07 | 3% | 1 | 1 | 17/18 |
| fixes after review | 40 | 7% | 84,684 | 6% | 2 | 1,186 | 80,662 | 3,014 | 0.08 | 4% | 1 | 2 | 15/18 |
| gate | 95 | 17% | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0% | 0 | 0 | 18/18 |
| final report | 13 | 2% | 143,953 | 9% | 4 | 1,100 | 139,124 | 4,030 | 0.10 | 4% | 2 | 0 | 18/18 |
| background wait (idle main session inside a Stop) | 0 | 0% | | | | | | | | | | | |

### Baseline

| Stage | Median wall (s) | Time share | Median tokens | Token share | Input | Output | Cache read | Cache write | Median cost (USD) | Cost share | Median turns | Median tool calls | Runs |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| explore | 55 | 24% | 125,482 | 27% | 6 | 895 | 99,828 | 24,666 | 0.24 | 29% | 3 | 3 | 12/12 |
| edit | 168 | 62% | 239,324 | 51% | 10 | 16,036 | 212,814 | 10,976 | 0.46 | 55% | 5 | 7.5 | 12/12 |
| test/build | 37 | 13% | 58,082 | 14% | 2 | 438 | 52,029 | 5,806 | 0.08 | 11% | 1 | 1 | 11/12 |
| respond | 10 | 4% | 61,244 | 12% | 2 | 1,059 | 56,783 | 928 | 0.05 | 6% | 1 | 0 | 12/12 |
| background wait (idle main session inside a Stop) | 0 | 0% | | | | | | | | | | | |

### Extra cost of concordia over baseline, by stage

Pure additions are the stages a plain session has no counterpart for. The main-work row compares triage, implementation, fixes and final report with the whole baseline run. Medians do not add up exactly, and stages that ran concurrently overlap in wall time, so the last row before the total is the difference between the two medians of the run totals minus the rows above it.

| Part | Cost (USD) | Tokens | Wall (s) |
| --- | ---: | ---: | ---: |
| + planner | +0.24 | +80,577 | +78 |
| + test-author | +0.28 | +208,625 | +151 |
| + review-pack | +0.04 | +60,360 | +13 |
| + reviewers | +0.75 | +354,979 | +47 |
| + review-merge | +0.07 | +75,315 | +22 |
| + gate | 0.00 | 0 | +95 |
| main work (triage + implementation + fixes + final report) minus baseline run | -0.07 | +282,926 | +52 |
| rounding of medians, and overlap of concurrent stages | +0.10 | +87,152 | -167 |
| **total extra** | **+1.41** | **+1,149,932** | **+291** |

### Gate (Stop hook), concordia runs

| Measure | Value |
| --- | ---: |
| Runs | 18 |
| Median Stop hook runs per run | 2 |
| Median blocked Stops per run | 0 |
| Runs with at least one block (retry) | 5/18 |
| Total blocked Stops | 5 |
| Median time in the gate (s) | 83 |
| Median cost of the retry turns, runs with a block (USD) | 0.65 |

## Runs that could not be parsed

None: all 48 run folders were read.

The stage token sums match Claude Code's reported `modelUsage` within 5% in 46 of 48 runs (largest gap 27.9%). The others have fewer tokens in the transcripts than reported in some category: S03 concordia 3 (batch 20261202-222807, 27.9%); L01 concordia 1 (batch 20261203-024245, 6.4%).
