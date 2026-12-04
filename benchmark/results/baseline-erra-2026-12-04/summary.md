# Benchmark summary

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | baseline | 9 | 100% | 100% | 0.56 | 159 | 11.8 | 322747 | 0.59 |
| large | concordia | 9 | 100% | 100% | 0.83 | 82 | 5.0 | 701543 | 0.81 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| H01 | baseline | 3 | 100% | 100% | 0.41 | 128 | 6.7 | 235443 | 0.41 |
| H01 | concordia | 3 | 100% | 100% | 0.87 | 140 | 9.0 | 731728 | 0.81 |
| H02 | baseline | 3 | 100% | 100% | 0.72 | 194 | 21.0 | 512343 | 0.72 |
| H02 | concordia | 3 | 100% | 100% | 0.78 | 50 | 3.0 | 688836 | 0.79 |
| H03 | baseline | 3 | 100% | 100% | 0.55 | 154 | 7.7 | 296847 | 0.59 |
| H03 | concordia | 3 | 100% | 100% | 0.84 | 56 | 3.0 | 887364 | 0.86 |
