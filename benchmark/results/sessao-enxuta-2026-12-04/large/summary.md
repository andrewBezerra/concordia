# Benchmark summary

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | concordia | 12 | 100% | 100% | 1.40 | 212 | 10.3 | 1140182 | 1.41 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | concordia | 3 | 100% | 100% | 1.42 | 30 | 2.0 | 1190728 | 1.45 |
| L02 | concordia | 3 | 100% | 100% | 1.67 | 264 | 15.0 | 1258740 | 1.71 |
| L03 | concordia | 3 | 100% | 100% | 1.15 | 317 | 13.3 | 877266 | 1.15 |
| L04 | concordia | 3 | 100% | 100% | 1.36 | 240 | 11.0 | 1043757 | 1.37 |
