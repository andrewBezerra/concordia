# Review evaluation

24 reviews of 12 changes (8 with one planted bug, 4 clean). 0 did not finish (agent error or timeout) and count as a miss. 0 finished without a review-merge output; they have no findings.

A bug is **found** when a finding in the merged review names its file and a line within 5 lines of the planted range. That is a position match only. The manual check (from `manual-check.json`, read by a person) counts a review when a finding in the right file describes the planted bug, wherever its line points.

## Recall per category

| Category | Cases | Reviews | Bugs found | Recall | Cases found in at least one run | Recall by manual check |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| security | 3 | 6 | 6 | 100% | 3 of 3 | 6 of 6 (100%) |
| business-rule | 3 | 6 | 6 | 100% | 3 of 3 | 6 of 6 (100%) |
| data-concurrency | 2 | 4 | 4 | 100% | 2 of 2 | 4 of 4 (100%) |
| **All** | 8 | 16 | 16 | 100% | | 16 of 16 (100%) |

## False positives on the clean changes

A false positive is a finding on a clean change. Blocking means marked `*` (confidence 0.7 or more, medium or high severity): the review would send the change back.

| Measure | Value |
| --- | ---: |
| Clean reviews | 8 |
| Reviews with at least one finding | 4 of 8 |
| Reviews with a blocking finding (old-bug findings excluded) | 0 of 8 |
| Findings in total | 6 |
| Blocking findings in total (old-bug findings excluded) | 0 |
| Findings about the sample app's old midnight bug (not counted above) | 0 |
| Of those, marked blocking (`*`) | 0 |

On the changes with a bug, the other findings (not the planted one): 12 in 16 reviews, 1 of them blocking.

## Cost of one review

Cost and tokens are Claude Code's own totals for the session (`total_cost_usd` and the sum of `modelUsage`, subagents included). Time is first to last transcript timestamp.

| Measure | Median | Mean | Total |
| --- | ---: | ---: | ---: |
| Cost (USD) | 0.29 | 0.29 | 6.93 |
| Tokens | 188,900 | 191,976 | 4,607,425 |
| Output tokens | 3,182 | 3,152 | 75,659 |
| Wall time (s) | 226 | 226 | 5434 |
| Reviewer subagents | 1 | 1.0 | 24 |

Cost per bug found: 0.30 USD (the cost of all reviews of the changes with a bug, divided by the reviews that found it).

## Every review

| Case | Kind | Run | Outcome | Found | Manual | Findings | Blocking (all) | Old bug | Other | Other blocking | Cost | Tokens | Time (s) | Reviewers |
| --- | --- | ---: | --- | :---: | :---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| R01 | security | 1 | ok | yes | yes | 2 | 1 | 0 | 1 | 0 | 0.30 | 198,155 | 226 | 1 |
| R01 | security | 2 | ok | yes | yes | 2 | 1 | 0 | 1 | 0 | 0.31 | 221,693 | 211 | 1 |
| R02 | clean | 1 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.29 | 243,316 | 243 | 1 |
| R02 | clean | 2 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.24 | 185,718 | 192 | 1 |
| R03 | business-rule | 1 | ok | yes | yes | 4 | 1 | 0 | 2 | 0 | 0.34 | 234,328 | 271 | 1 |
| R03 | business-rule | 2 | ok | yes | yes | 3 | 1 | 0 | 1 | 0 | 0.32 | 196,095 | 216 | 1 |
| R04 | security | 1 | ok | yes | yes | 3 | 1 | 0 | 2 | 0 | 0.30 | 174,956 | 248 | 1 |
| R04 | security | 2 | ok | yes | yes | 3 | 1 | 0 | 2 | 0 | 0.30 | 174,741 | 227 | 1 |
| R05 | data-concurrency | 1 | ok | yes | yes | 1 | 1 | 0 | 0 | 0 | 0.28 | 192,081 | 216 | 1 |
| R05 | data-concurrency | 2 | ok | yes | yes | 2 | 0 | 1 | 0 | 0 | 0.30 | 209,296 | 253 | 1 |
| R06 | clean | 1 | ok | n/a | n/a | 2 | 0 | 0 | 2 | 0 | 0.28 | 173,025 | 244 | 1 |
| R06 | clean | 2 | ok | n/a | n/a | 1 | 0 | 0 | 1 | 0 | 0.26 | 171,411 | 197 | 1 |
| R07 | business-rule | 1 | ok | yes | yes | 1 | 1 | 0 | 0 | 0 | 0.28 | 192,877 | 232 | 1 |
| R07 | business-rule | 2 | ok | yes | yes | 1 | 1 | 0 | 0 | 0 | 0.28 | 194,612 | 198 | 1 |
| R08 | security | 1 | ok | yes | yes | 3 | 2 | 0 | 0 | 0 | 0.30 | 170,198 | 217 | 1 |
| R08 | security | 2 | ok | yes | yes | 4 | 3 | 0 | 1 | 1 | 0.34 | 180,604 | 248 | 1 |
| R09 | data-concurrency | 1 | ok | yes | yes | 2 | 1 | 0 | 0 | 0 | 0.30 | 172,842 | 215 | 1 |
| R09 | data-concurrency | 2 | ok | yes | yes | 1 | 1 | 0 | 0 | 0 | 0.27 | 171,184 | 226 | 1 |
| R10 | clean | 1 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.26 | 195,505 | 226 | 1 |
| R10 | clean | 2 | ok | n/a | n/a | 2 | 0 | 0 | 2 | 0 | 0.31 | 223,945 | 246 | 1 |
| R11 | business-rule | 1 | ok | yes | yes | 2 | 1 | 0 | 1 | 0 | 0.29 | 192,788 | 224 | 1 |
| R11 | business-rule | 2 | ok | yes | yes | 2 | 1 | 0 | 1 | 0 | 0.28 | 172,796 | 260 | 1 |
| R12 | clean | 1 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.24 | 182,800 | 201 | 1 |
| R12 | clean | 2 | ok | n/a | n/a | 0 | 0 | 0 | 0 | 0 | 0.24 | 182,459 | 198 | 1 |
