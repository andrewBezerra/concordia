# Review evaluation

24 reviews of 12 changes (8 with one planted bug, 4 clean). 0 did not finish (agent error or timeout) and count as a miss. 0 finished without a review-merge output; they have no findings.

A bug is **found** when a finding in the merged review names its file and a line within 5 lines of the planted range. That is a position match only. The manual check (from `manual-check.json`, read by a person) counts a review when a finding in the right file describes the planted bug, wherever its line points.

## Recall per category

| Category | Cases | Reviews | Bugs found | Recall | Cases found in at least one run | Recall by manual check |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| security | 3 | 6 | 6 | 100% | 3 of 3 | n/a |
| business-rule | 3 | 6 | 6 | 100% | 3 of 3 | n/a |
| data-concurrency | 2 | 4 | 4 | 100% | 2 of 2 | n/a |
| **All** | 8 | 16 | 16 | 100% | | n/a |

## False positives on the clean changes

A false positive is a finding on a clean change. Blocking means marked `*` (confidence 0.7 or more, medium or high severity): the review would send the change back.

| Measure | Value |
| --- | ---: |
| Clean reviews | 8 |
| Reviews with at least one finding | 4 of 8 |
| Reviews with a blocking finding (old-bug findings excluded) | 0 of 8 |
| Findings in total | 4 |
| Blocking findings in total (old-bug findings excluded) | 0 |
| Findings about the sample app's old midnight bug (not counted above) | 2 |
| Of those, marked blocking (`*`) | 0 |

On the changes with a bug, the other findings (not the planted one): 16 in 16 reviews, 3 of them blocking.

## Cost of one review

Cost and tokens are Claude Code's own totals for the session (`total_cost_usd` and the sum of `modelUsage`, subagents included). Time is first to last transcript timestamp.

| Measure | Median | Mean | Total |
| --- | ---: | ---: | ---: |
| Cost (USD) | 0.29 | 0.31 | 7.50 |
| Tokens | 242,259 | 286,209 | 6,869,017 |
| Output tokens | 2,744 | 2,935 | 70,439 |
| Wall time (s) | 409 | 407 | 9778 |
| Reviewer subagents | 1 | 1.0 | 24 |

Cost per bug found: 0.33 USD (the cost of all reviews of the changes with a bug, divided by the reviews that found it).

## Every review

| Case | Kind | Run | Outcome | Found | Manual | Findings | Blocking (all) | Old bug | Other | Other blocking | Cost | Tokens | Time (s) | Reviewers |
| --- | --- | ---: | --- | :---: | :---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| R01 | security | 1 | ok | yes | n/a | 1 | 1 | 0 | 0 | 0 | 0.35 | 375,632 | 649 | 1 |
| R01 | security | 2 | ok | yes | n/a | 2 | 1 | 0 | 1 | 0 | 0.40 | 463,866 | 508 | 1 |
| R02 | clean | 1 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.36 | 477,963 | 496 | 1 |
| R02 | clean | 2 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.25 | 206,038 | 270 | 1 |
| R03 | business-rule | 1 | ok | yes | n/a | 3 | 1 | 0 | 1 | 0 | 0.28 | 193,688 | 286 | 1 |
| R03 | business-rule | 2 | ok | yes | n/a | 5 | 4 | 0 | 3 | 2 | 0.29 | 176,216 | 443 | 1 |
| R04 | security | 1 | ok | yes | n/a | 4 | 1 | 0 | 3 | 0 | 0.28 | 175,169 | 412 | 1 |
| R04 | security | 2 | ok | yes | n/a | 4 | 1 | 0 | 3 | 0 | 0.26 | 167,838 | 232 | 1 |
| R05 | data-concurrency | 1 | ok | yes | n/a | 1 | 1 | 0 | 0 | 0 | 0.26 | 172,259 | 290 | 1 |
| R05 | data-concurrency | 2 | ok | yes | n/a | 2 | 1 | 1 | 0 | 0 | 0.34 | 348,591 | 614 | 1 |
| R06 | clean | 1 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.26 | 173,399 | 261 | 1 |
| R06 | clean | 2 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.23 | 164,259 | 295 | 1 |
| R07 | business-rule | 1 | ok | yes | n/a | 2 | 1 | 0 | 1 | 0 | 0.27 | 194,321 | 268 | 1 |
| R07 | business-rule | 2 | ok | yes | n/a | 2 | 1 | 0 | 1 | 0 | 0.28 | 237,287 | 352 | 1 |
| R08 | security | 1 | ok | yes | n/a | 5 | 3 | 0 | 1 | 1 | 0.44 | 448,353 | 592 | 1 |
| R08 | security | 2 | ok | yes | n/a | 3 | 2 | 0 | 0 | 0 | 0.38 | 359,617 | 450 | 1 |
| R09 | data-concurrency | 1 | ok | yes | n/a | 1 | 1 | 0 | 0 | 0 | 0.31 | 330,131 | 446 | 1 |
| R09 | data-concurrency | 2 | ok | yes | n/a | 1 | 1 | 0 | 0 | 0 | 0.33 | 344,550 | 467 | 1 |
| R10 | clean | 1 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.28 | 222,833 | 390 | 1 |
| R10 | clean | 2 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.29 | 247,231 | 406 | 1 |
| R11 | business-rule | 1 | ok | yes | n/a | 2 | 1 | 0 | 1 | 0 | 0.42 | 494,409 | 544 | 1 |
| R11 | business-rule | 2 | ok | yes | n/a | 2 | 1 | 0 | 1 | 0 | 0.35 | 349,044 | 460 | 1 |
| R12 | clean | 1 | ok | n/a | n/a | 1 | 0 | 1 | 0 | 0 | 0.25 | 185,974 | 380 | 1 |
| R12 | clean | 2 | ok | n/a | n/a | 1 | 0 | 1 | 0 | 0 | 0.34 | 360,349 | 267 | 1 |
