# One Sonnet reviewer, 2026-12-03

Change under test: `review-pack` numbers diff lines with real file line numbers and carries 15 lines of context around each hunk; the
`reviewer` agent runs on Sonnet and covers every lens the pack selects in one pass; the `feature` skill starts one reviewer for medium and
large changes. Plugin 0.4.0.

```
dotnet run benchmark/runner/run.cs -- --review-eval --runs 2 --jobs 3 --shared-config --claude-args "--setting-sources project,local" --out benchmark/results/reviewer-unico-2026-12-03/review-eval
dotnet run benchmark/runner/run.cs -- --variants concordia --tasks L01,L02,L03,L04 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"
```

The second command ignores `--out`; its output was moved to `large/`. `large/raw` (session transcripts) is not committed.

## Pass bar

| Item | Bar | Result | Met |
| --- | --- | --- | --- |
| Manual recall (finding describes the planted bug) | 16/16 | 16/16 | yes |
| Position recall (file, line within 5 of the planted range) | >= 10/16 | 16/16 (was 10/16) | yes |
| Blocking findings on clean cases (old midnight bug excluded) | <= prior (0) | 0 of 8 reviews, 0 findings | yes |
| L01-L04 pass rate | 12/12 | 12/12 | yes |
| Median cost of a review (review-eval) | lower | 0.29 USD vs 0.38 (-24%) | yes |
| Median cost of a large task | lower | 1.46 USD vs 2.26 (-35%) | yes |

## Comparison

| Measure | Before (Opus, one reviewer per lens on large) | After |
| --- | ---: | ---: |
| review-eval, position recall | 10 of 16 (63%) | 16 of 16 (100%) |
| review-eval, manual recall | 16 of 16 | 16 of 16 |
| review-eval, clean reviews with a finding / total findings | 6 of 8 / 15 | 4 of 8 / 6 |
| review-eval, blocking findings on clean changes | 0 | 0 |
| review-eval, other findings on changes with a bug (blocking) | 29 (11) | 12 (1) |
| review-eval, median cost per review | 0.38 USD | 0.29 USD |
| review-eval, median tokens per review | 214,352 | 188,900 |
| review-eval, median time per review | 290 s | 226 s |
| L01-L04 concordia, passes | 18/18 (baseline-, roles- and hard- runs) | 12/12 |
| L01-L04 concordia, median cost | 2.26 USD (n = 18) | 1.46 USD (n = 12) |
| L01-L04 concordia, median tokens | 1,626,888 | 1,231,678 |
| Reviewer subagents per large run | 4 to 6 (roles runs) | 1 |
| Reviewer cost per large run (allocated, median) | 0.75 USD (n = 6) | 0.12 USD (n = 12) |
| Reviewer tool calls per large run (median) | 11, 6.5 of them Read, 162 KB read | 1 Read, 52 KB (the pack) |

Per task, median cost: L01 1.36 (was 2.25), L02 1.60 (2.42), L03 1.71 (2.26), L04 1.16 (2.21).

## Not verified

- The manual check was done by the agent that ran the benchmark, reading the finding titles; nobody else repeated it.
- The "before" large numbers mix three batches and two bases (n = 18); only the roles batch (n = 6) has per-role data. Part of the drop in a large
  task's cost is not the reviewer (the test-author and planner vary between runs); the reviewer's own share fell from about 0.75 to 0.12 USD.
- `duration_s` and `turns` of concordia runs cover only the last segment (see `../hard-2026-12-03/README.md`), so wall time of large runs is not compared.
- 2 runs per review case and 3 per large task: medians are indicative. One model family, one login (the owner's, with the global `CLAUDE.md`).
- Sonnet was not compared with Opus in isolation: the pack change (numbers, context) and the model change are measured together.
- Recall is on 8 planted bugs of this sample app; it does not show how Sonnet does on subtler bugs.
- The hook binary was a self-contained non-AOT build of this branch (no AOT toolchain on the machine).
