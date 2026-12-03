# Benchmark summary

> Time and turns of the concordia rows cover only the last segment of the run; do not compare them. See README.md.

Success = every hidden acceptance test, every original pre-existing test and every source check passes. Tests the agent added appear only in the `own_suite` columns of `results.csv` and do not affect success.

| Size | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| large | baseline | 6 | 100% | 100% | 0.83 | 247 | 15.7 | 483833 | 0.84 |
| large | concordia | 6 | 100% | 100% | 2.28 | 190 | 8.7 | 1626889 | 2.24 |

## Per task

| Task | Variant | Runs | Success rate | Hidden tests passed | Mean cost (USD) | Mean time (s) | Mean turns | Median tokens | Median cost (USD) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L03 | baseline | 3 | 100% | 100% | 0.78 | 244 | 11.0 | 479550 | 0.75 |
| L03 | concordia | 3 | 100% | 100% | 2.28 | 128 | 5.0 | 1653847 | 2.26 |
| L04 | baseline | 3 | 100% | 100% | 0.87 | 250 | 20.3 | 488116 | 0.89 |
| L04 | concordia | 3 | 100% | 100% | 2.28 | 252 | 12.3 | 1552612 | 2.21 |
