# Review evaluation, 2026-12-03

Current Concordia review (`/concordia:feature`, section 3 only, change sized Medium) on the 12 changes of `benchmark/review-eval/`, 2 runs each.

```
dotnet run benchmark/runner/run.cs -- --review-eval --runs 2 --jobs 3 --shared-config \
  --claude-args "--setting-sources project,local" --out benchmark/results/review-eval-2026-12-03
dotnet run benchmark/runner/run.cs -- --review-eval-rescore benchmark/results/review-eval-2026-12-03   # scores the saved reviews again, no AI
```

- `table.md`: recall per category, false positives, cost, and one row per review.
- `runs.jsonl`: one line per review, with the findings (`hits` for the planted bug, `other` for the rest).
- `manual-check.json`: the manual check of the 16 reviews of changes with a bug.
- `raw/<case>-<run>/`: the merged review (`merged.txt`) and the session's final answer. Raw transcripts are not kept.

## What the numbers say

- **Position match, 10 of 16 reviews (63%); manual check, 16 of 16.** Every review described the planted bug. Six of them put it at a line
  that is not within 5 lines of the planted range: reviewers read line numbers off the review pack, whose diff lines do not match the file
  (for example line 175 in a 55-line file). So the automatic score understates the review, and the line number the review prints cannot be trusted.
- **Reviews are not stable.** The same case found by position in one run and not in the other: R04, R05, R09, R11 (the miss is always a wrong line number, not a missing finding).
- **False positives.** Of 8 reviews of clean changes, 6 had at least one finding (15 in total) and none had a blocking one (3 findings marked `*` were about the old midnight bug, see below). The usual findings: no paging, cancel allowed for
  past appointments, anyone can list by owner name (the sample app has no authentication anywhere), the `appointment.conflict` code reused.
  3 more findings, all marked `*`, were about the sample app's old midnight bug (R02 run 2 and both R12 runs; R12 moves those lines inside a lock) and are not counted.
  The per-review table has a column for them, so its "Blocking (all)" column can be higher than the summary's blocking count.
- **Other findings on changes with a bug:** 29 in 16 reviews, 11 of them blocking. Some are real (R03: the midnight flaw again, the reused error code), some are noise; they were not judged one by one.
- **Cost.** Median 0.38 USD and 214,352 tokens per review; the reviewer is one Opus subagent in 20 of 24 reviews (more when the pack lists lenses that escalate). Total 10.47 USD for 24 reviews.
- **Time.** Median 290 s per review. It ran 3 reviews at once while the full test suite was also running on the same machine, so absolute times are inflated.

## Not verified

- The manual check is one person's reading of the finding titles and scenarios; it was not repeated by anyone else.
- Whether the "other" findings are real was not checked, so "false positives" means findings on a clean change, not wrong findings.
- One model and one login (the owner's, with the global `CLAUDE.md`), 2 runs per case.
