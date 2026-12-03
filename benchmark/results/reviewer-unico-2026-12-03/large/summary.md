# Benchmark summary

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | concordia | 12 | 100% | 100% | 1.43 | 236 | 10.6 | 1231678 | 1.46 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | concordia | 3 | 100% | 100% | 1.27 | 445 | 19.3 | 1144778 | 1.36 |
| L02 | concordia | 3 | 100% | 100% | 1.57 | 153 | 8.7 | 1396238 | 1.60 |
| L03 | concordia | 3 | 100% | 100% | 1.73 | 65 | 3.0 | 1763091 | 1.71 |
| L04 | concordia | 3 | 100% | 100% | 1.16 | 281 | 11.3 | 863548 | 1.16 |
