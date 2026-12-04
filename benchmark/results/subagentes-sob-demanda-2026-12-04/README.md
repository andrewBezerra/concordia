# Subagents only when they pay for themselves, 2026-12-04

Change under test (plugin 0.4.4, on top of 0.4.3), from the cost split in `../sessao-enxuta-2026-12-04/README.md` (subagents about $0.54 of a $1.41 large task):

1. **Planner only when it helps.** `skills/feature/SKILL.md`, Large step 1: start the planner only for an ambiguous request, a migration of data that already exists, or a change that spans more than one project or service. Otherwise the session writes a plan of at most 5 lines in its triage message and goes on, without waiting for approval.
2. **Review sized by risk.** `review-pack` prints `"reviewer": "none" | "full"` (and a `- Reviewer:` line in the pack). `none` only when no lens is selected, no escalation, at most 60 changed lines and one project; the skill then starts no reviewer subagent. Any selected lens (path or signal) keeps the full single reviewer. Unit tests in `LensTriageTests` and `GateIntegrationTests`.

```
dotnet run benchmark/runner/run.cs -- --review-eval --runs 2 --jobs 3 --shared-config --claude-args "--setting-sources project,local" --out benchmark/results/subagentes-sob-demanda-2026-12-04/review-eval
dotnet run benchmark/runner/run.cs -- --variants concordia --tasks L01,L02,L03,L04 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"   # -> large/
dotnet run benchmark/runner/run.cs -- --variants concordia --tasks S01,S02,S03 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"      # -> small/
python benchmark/scripts/main-session.py <claude config dir>/projects benchmark/results/subagentes-sob-demanda-2026-12-04/main-session
```

The runner ignores `--out` for tasks; its output was moved to `large/` and `small/`. `large-extra/` is a second, accidental full L01-L04 batch (the first launch command of mine ran as well as the one I meant to run); it is reported, not hidden, but the bar uses `large/`. Raw transcripts are not committed. Paths are scrubbed to `user`.

## Pass bar

| Item | Bar | Result | Met |
| --- | --- | --- | --- |
| review-eval, planted bugs found | 16/16 | 16/16 by position; 16/16 by manual check | yes |
| review-eval, blocking findings on clean cases | not above 0.4.0 (0) | 0 of 8 reviews (0.4.0: 0) | yes |
| L01-L04 pass rate | 12/12 | 12/12 (`large/`) | yes |
| S01-S03 pass rate | 9/9 | 9/9 by the runner's success flag; one run (S01 run 1) is flagged `agent_error` although every test passed | yes, with that caveat |
| Median large-task cost lower than 0.4.3 by more than the noise | below $1.41 by more than noise | $1.14 against $1.41 (-$0.27, -19%) | yes |

### How noise was judged

- Spread of 0.4.3 itself: 12 runs from $1.09 to $1.73, standard deviation $0.20. The change in the median is 1.3 standard deviations of that spread.
- Two independent 0.4.4 batches agree: `large/` median $1.14, `large-extra/` (passing runs) $1.13, all 24 runs $1.13. The difference between batches ($0.01 to $0.02) is far below the gain. Same estimator, 0.4.0 against 0.4.3: $1.42 against $1.41, so the pricing method does not move the median.
- Permutation test of the median difference (100,000 shuffles, `large/` against the 0.4.3 batch): p = 0.001. n = 12 per side, so this is indicative, not a proof.
- Per task the medians are not all down: L01 $1.45 to $1.07, L02 $1.71 to $1.27, L04 $1.37 to $1.10, but **L03 $1.15 to $1.32** (L03 had no planner in 0.4.3 either, so nothing was saved there; three runs per task).

## Why it got cheaper (what the transcripts show)

- **Planner**: in 0.4.3 it ran in 8 of 12 large runs, about $0.20 each, and in 8 of 8 its plan said "Open questions: none" (it settled small ambiguities by itself, and checked NuGet, which the session also did). Over the 30 large runs with per-role data from all earlier batches (22 with a planner, 8 without) all 30 passed, so the data shows no run where the planner changed whether the task passed. It does not show whether it helps on a really ambiguous request: the benchmark tasks state the full contract, and that was not measured. In 0.4.4 no run, in either batch (24 of 24), started a planner (L01 adds a schema but in a new store, so it does not meet the migration rule).
- Subagent cost (median, estimated by role): 0.4.3 $0.54, 0.4.4 $0.36 (`large/`) and $0.33 (`large-extra/`). Main session median $0.76 (0.4.3), $0.75 and $0.72 (0.4.4, `main-session.py`): it did not get cheaper, and it did not get dearer.
- **Reviewer skip: never fired.** `review-pack` was run, with no AI, on the 12 `review-eval` changes: all 12 print `reviewer: full`. The `dotnet` preset selects the domain lens for anything in `Domain/` or `*Service.cs` and security for `Endpoints/` and `Program.cs`, so every realistic change to the sample app gets a lens. Item 2 therefore saved nothing in these measurements; it also cannot lose a planted bug here. The whole saving of 0.4.4 comes from item 1.
- Turns (`main-session/tables.md`, all 103 runs): median main-session turns 15.0 (`large/`) and 12.5 (`large-extra/`) against 13.5 for 0.4.3. The runner's `turns` and `durationSeconds` cover only the last segment, so use the script.

## review-eval (24 reviews, `review-eval/`), against 0.4.0 (`../reviewer-unico-2026-12-03`)

| Measure | 0.4.0 | 0.4.4 |
| --- | ---: | ---: |
| Planted bug found by position | 16 of 16 | 16 of 16 |
| Found by manual check | 16 of 16 | 16 of 16 |
| Clean reviews with a finding / findings | 4 of 8 / 6 | 4 of 8 / 4 |
| Blocking findings on clean changes | 0 | 0 |
| Other findings on changes with a bug (blocking) | 12 (1) | 16 (3) |
| Median cost per review | $0.29 | $0.29 |

No review was skipped (`reviewer: none` never applied), so no case with a planted bug could be missed through the new rule. The manual check (`manual-check.json`) is the benchmark agent's reading of the finding titles; nobody repeated it. The "other" findings on bug cases went from 12 to 16 (blocking 1 to 3); they were not judged one by one.

## Small and large tasks

| Task | 0.4.4 median cost | Success |
| --- | ---: | --- |
| S01 | $0.30 | 3/3 (run 1 flagged `agent_error`, 12 turns, 433 s, every test green) |
| S02 | $0.36 | 3/3 |
| S03 | $0.69 | 3/3 |
| L01-L04 (`large/`) | $1.14 | 12/12 |
| L01-L04 (`large-extra/`) | $1.13 (passing runs) | 11/12: L04 run 2 `agent_error` after 2 turns and 3 output tokens, $0.17 (session died; cause not investigated) |

There is no 0.4.3 small-task run to compare with. The only earlier small result with Concordia is `../baseline-2026-12-02` (medians S01 $0.32, S02 $0.38, S03 $0.81), so any difference to it mixes every change since. Small tasks use the Small pipeline, which has no planner and no reviewer, so no effect was expected and none is claimed.

## Not verified

- A really ambiguous or cross-project request: no benchmark task meets those rules. The data says the planner is not needed on clear-contract tasks; it does not say the rule is right where it still runs.
- The reviewer skip: covered by unit tests and by `review-pack` on the 12 cases, never by an AI run that actually skipped. What a session does with `reviewer: none` is untested.
- No 0.4.3 small-task baseline; S01 run 1's `agent_error` was not investigated.
- One reader for the manual check; 2 runs per review case; one model family and one login (with the owner's global `CLAUDE.md`).
- `review-eval`, `large/` and `large-extra/` overlapped on one machine, so wall time is not comparable; cost is.
- Costs by role are estimated (fitted list price, median error 2.0% against `cost-state` over 103 runs, max 38%).
- Only Windows, with a self-contained (non-AOT) hook binary.
