# Benchmark summary

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | baseline | 6 | 100% | 100% | 0.81 | 362 | 13.0 | 468077 | 0.85 |
| large | concordia | 6 | 100% | 100% | 2.09 | 252 | 12.8 | 243823 | 2.03 |
| small | baseline | 9 | 100% | 100% | 0.31 | 144 | 6.2 | 214399 | 0.29 |
| small | concordia | 9 | 100% | 100% | 0.51 | 369 | 9.7 | 269419 | 0.38 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 3 | 100% | 100% | 0.70 | 424 | 13.0 | 462079 | 0.63 |
| L01 | concordia | 3 | 100% | 100% | 2.34 | 418 | 22.3 | 991990 | 2.33 |
| L02 | baseline | 3 | 100% | 100% | 0.93 | 299 | 13.0 | 474075 | 0.92 |
| L02 | concordia | 3 | 100% | 100% | 1.84 | 85 | 3.3 | 203372 | 1.84 |
| S01 | baseline | 3 | 100% | 100% | 0.25 | 92 | 4.3 | 140239 | 0.26 |
| S01 | concordia | 3 | 100% | 100% | 0.32 | 194 | 6.7 | 269419 | 0.32 |
| S02 | baseline | 3 | 100% | 100% | 0.30 | 162 | 8.0 | 214619 | 0.29 |
| S02 | concordia | 3 | 100% | 100% | 0.39 | 208 | 8.0 | 219916 | 0.38 |
| S03 | baseline | 3 | 100% | 100% | 0.38 | 177 | 6.3 | 271860 | 0.40 |
| S03 | concordia | 3 | 100% | 100% | 0.82 | 706 | 14.3 | 486486 | 0.81 |
