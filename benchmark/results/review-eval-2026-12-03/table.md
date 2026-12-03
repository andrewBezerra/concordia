# Review evaluation

24 reviews of 12 changes (8 with one planted bug, 4 clean). 0 did not finish (agent error or timeout) and count as a miss. 0 finished without a review-merge output; they have no findings.

A bug is **found** when a finding in the merged review names its file and a line within 5 lines of the planted range. That is a position match only. The manual check (from `manual-check.json`, read by a person) counts a review when a finding in the right file describes the planted bug, wherever its line points.

## Recall per category

| Category | Cases | Reviews | Bugs found | Recall | Cases found in at least one run | Recall by manual check |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| security | 3 | 6 | 5 | 83% | 3 of 3 | 6 of 6 (100%) |
| business-rule | 3 | 6 | 3 | 50% | 2 of 3 | 6 of 6 (100%) |
| data-concurrency | 2 | 4 | 2 | 50% | 2 of 2 | 4 of 4 (100%) |
| **All** | 8 | 16 | 10 | 63% | | 16 of 16 (100%) |

## False positives on the clean changes

A false positive is a finding on a clean change. Blocking means marked `*` (confidence 0.7 or more, medium or high severity): the review would send the change back.

| Measure | Value |
| --- | ---: |
| Clean reviews | 8 |
| Reviews with at least one finding | 6 of 8 |
| Reviews with a blocking finding (old-bug findings excluded) | 0 of 8 |
| Findings in total | 15 |
| Blocking findings in total (old-bug findings excluded) | 0 |
| Findings about the sample app's old midnight bug (not counted above) | 3 |
| Of those, marked blocking (`*`) | 3 |

On the changes with a bug, the other findings (not the planted one): 29 in 16 reviews, 11 of them blocking.

## Cost of one review

Cost and tokens are Claude Code's own totals for the session (`total_cost_usd` and the sum of `modelUsage`, subagents included). Time is first to last transcript timestamp.

| Measure | Median | Mean | Total |
| --- | ---: | ---: | ---: |
| Cost (USD) | 0.38 | 0.44 | 10.47 |
| Tokens | 214,352 | 247,650 | 5,943,595 |
| Output tokens | 4,649 | 5,631 | 135,147 |
| Wall time (s) | 290 | 299 | 7167 |
| Reviewer subagents | 1 | 1.2 | 29 |

Cost per bug found: 0.70 USD (the cost of all reviews of the changes with a bug, divided by the reviews that found it).

## Every review

| Case | Kind | Run | Outcome | Found | Manual | Findings | Blocking (all) | Old bug | Other | Other blocking | Cost | Tokens | Time (s) | Reviewers |
| --- | --- | ---: | --- | :---: | :---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| R01 | security | 1 | ok | yes | yes | 4 | 2 | 0 | 3 | 1 | 0.62 | 359,052 | 510 | 2 |
| R01 | security | 2 | ok | yes | yes | 2 | 1 | 0 | 1 | 0 | 0.36 | 194,925 | 311 | 1 |
| R02 | clean | 1 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.35 | 209,000 | 307 | 1 |
| R02 | clean | 2 | ok | n/a | n/a | 5 | 1 | 1 | 4 | 0 | 0.87 | 551,052 | 482 | 3 |
| R03 | business-rule | 1 | ok | yes | yes | 3 | 2 | 0 | 1 | 0 | 0.62 | 369,000 | 326 | 2 |
| R03 | business-rule | 2 | ok | yes | yes | 4 | 2 | 0 | 2 | 0 | 0.43 | 219,455 | 287 | 1 |
| R04 | security | 1 | ok | yes | yes | 6 | 5 | 0 | 3 | 2 | 0.65 | 352,531 | 280 | 2 |
| R04 | security | 2 | ok | no | yes | 3 | 2 | 0 | 3 | 2 | 0.37 | 192,514 | 211 | 1 |
| R05 | data-concurrency | 1 | ok | yes | yes | 3 | 1 | 1 | 1 | 0 | 0.37 | 206,192 | 307 | 1 |
| R05 | data-concurrency | 2 | ok | no | yes | 4 | 1 | 1 | 3 | 1 | 0.43 | 216,380 | 316 | 1 |
| R06 | clean | 1 | ok | n/a | n/a | 2 | 0 | 0 | 2 | 0 | 0.37 | 212,795 | 293 | 1 |
| R06 | clean | 2 | ok | n/a | n/a | 2 | 0 | 0 | 2 | 0 | 0.45 | 350,830 | 452 | 1 |
| R07 | business-rule | 1 | ok | no | yes | 2 | 1 | 0 | 2 | 1 | 0.39 | 219,475 | 242 | 1 |
| R07 | business-rule | 2 | ok | no | yes | 2 | 1 | 0 | 2 | 1 | 0.37 | 215,910 | 264 | 1 |
| R08 | security | 1 | ok | yes | yes | 4 | 3 | 0 | 1 | 0 | 0.42 | 238,245 | 252 | 1 |
| R08 | security | 2 | ok | yes | yes | 5 | 4 | 0 | 1 | 1 | 0.43 | 201,699 | 212 | 1 |
| R09 | data-concurrency | 1 | ok | yes | yes | 2 | 2 | 0 | 1 | 1 | 0.36 | 188,738 | 268 | 1 |
| R09 | data-concurrency | 2 | ok | no | yes | 3 | 1 | 0 | 3 | 1 | 0.39 | 193,296 | 298 | 1 |
| R10 | clean | 1 | ok | n/a | n/a | 3 | 0 | 0 | 3 | 0 | 0.42 | 224,234 | 334 | 1 |
| R10 | clean | 2 | ok | n/a | n/a | 3 | 0 | 0 | 3 | 0 | 0.38 | 198,039 | 307 | 1 |
| R11 | business-rule | 1 | ok | yes | yes | 2 | 1 | 0 | 0 | 0 | 0.38 | 248,537 | 257 | 1 |
| R11 | business-rule | 2 | ok | no | yes | 3 | 1 | 1 | 2 | 0 | 0.37 | 192,886 | 187 | 1 |
| R12 | clean | 1 | ok | n/a | n/a | 1 | 1 | 1 | 0 | 0 | 0.32 | 184,793 | 204 | 1 |
| R12 | clean | 2 | ok | n/a | n/a | 1 | 1 | 1 | 0 | 0 | 0.34 | 204,017 | 258 | 1 |
