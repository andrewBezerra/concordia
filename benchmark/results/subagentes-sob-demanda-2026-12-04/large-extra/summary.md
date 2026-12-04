# Benchmark summary

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | concordia | 12 | 92% | 89% | 1.09 | 381 | 10.8 | 965929 | 1.12 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | concordia | 3 | 100% | 100% | 1.07 | 1008 | 22.7 | 903769 | 1.04 |
| L02 | concordia | 3 | 100% | 100% | 1.27 | 191 | 12.0 | 1026409 | 1.23 |
| L03 | concordia | 3 | 100% | 100% | 1.24 | 172 | 5.7 | 1032562 | 1.19 |
| L04 | concordia | 3 | 67% | 67% | 0.78 | 151 | 2.7 | 931118 | 1.04 |
