# Tasks where the baseline might fail: H01-H03, 2026-12-04

Question: on L01-L04 and S01-S03 both variants pass every run, so the benchmark only measures cost. Can tasks be written
where a single unverified pass tends to fail, so that Concordia's process (tests first, gate, risk review) changes the outcome?

Command: `dotnet run benchmark/runner/run.cs -- --variants baseline,concordia --tasks H01,H02,H03 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"`

Plugin 0.4.4 (no plugin change, no version bump), non-AOT hook binary, owner's login, user-level settings excluded; the owner's global
`~/.claude/CLAUDE.md` still applied to both variants. 18 runs, one batch.

## The tasks

| Task | What it asks | Where a single pass tends to slip |
| --- | --- | --- |
| H01 | A pet cannot be booked in two places: overlap, plus 15 minutes between appointments of different veterinarians, matched by trimmed case-insensitive pet and owner | window check must not be limited to the same calendar day (the base app filters by `Start.Date`); `ErrorResults` maps `409` by the `.conflict` suffix, so `appointment.pet_conflict` falls to `400`; same-vet back-to-back must stay allowed; the base visible test that books the same pet with two veterinarians had to change its pet name |
| H02 | Owner cancels with a management code returned when booking; lockout after 5 wrong codes for 15 minutes | the code must not come back from `GET` or from the cancel response (the response record is shared); an unguessable code; wrong code on a cancelled appointment is `403`, not `409`; lock boundaries on `IClock`; attempts while locked do not extend the lock; `403` and `429` need mapping |
| H03 | No-show endpoint and an owner block that follows the clinic policy | the numbers (3 no-shows, 60 days, inclusive boundary, owner matched case-insensitively, all pets together) are not in the request, only in `docs/clinic-policies.md`, which the task adds (`overlay/`) and `CLAUDE.md` points to |

Each task has hidden tests that use only HTTP and `IClock` (13, 13, 12) and a reference solution under `tasks/<id>/reference/src`;
`sanity.sh` shows the hidden tests fail on the base app and pass with the reference. The prompts state the contract (routes, status
codes, error codes, order of checks) and do not mention any of the traps. No task was changed after the pilot.

Changes to the harness: `tasks/<id>/overlay/` (files laid over the app before the run; only H03 uses it), `sanity.sh` applies it,
`main-session.py` accepts `H` tasks, and one visible test of the base app (`Same_slot_with_another_veterinarian_is_allowed`) now books
the second appointment for another pet, because H01's rule made the old version impossible to satisfy.

## Pilot

Baseline x 1 per task before the measurement: 3 of 3 passed (13/13, 13/13, 12/12 hidden; $0.48, $0.73, $0.63). It is one run per task,
so it did not show that a task was trivial, and the tasks were run as they were. Those runs are not in `results.csv`; they appear in
`main-session/` (batch `20261204-112833`) because the script reads every batch it finds.

## Result

| Task | Variant | Pass rate | Hidden tests passed | Mean cost | Median cost | Own suite (tests) |
| --- | --- | --- | --- | --- | --- | --- |
| H01 | baseline | 3/3 | 39/39 | $0.41 | $0.41 | 21-22 |
| H01 | concordia | 3/3 | 39/39 | $0.87 | $0.81 | 37-45 |
| H02 | baseline | 3/3 | 39/39 | $0.72 | $0.72 | 23-26 |
| H02 | concordia | 3/3 | 39/39 | $0.78 | $0.79 | 36-49 |
| H03 | baseline | 3/3 | 36/36 | $0.55 | $0.59 | 24-26 |
| H03 | concordia | 3/3 | 36/36 | $0.84 | $0.86 | 35-37 |
| all | baseline | 9/9 | 114/114 | $0.56 | $0.59 | |
| all | concordia | 9/9 | 114/114 | $0.83 | $0.81 | |

Total spent: baseline $5.05, concordia $7.48 (18 runs). No run failed, so there is no failure to explain.

## What it says

- **The baseline did not fail on any of the three tasks.** Quality is not separated by these tasks either: 18 of 18 runs pass every hidden and visible test.
- Concordia cost 48% more on average ($0.83 against $0.56), 8% to 112% more per task (H02 is the smallest gap, H01 the largest). Its cost was the
  main session ($0.46-0.65) plus the test-author ($0.16-0.31) and one reviewer ($0.08-0.09); the planner was never started.
- The baseline wrote its own tests anyway (21-26 per run) and ran them; it did not deliver "one unverified pass" on these tasks. Concordia's suites are
  larger (35-49 tests).
- For H03 the baseline found `docs/clinic-policies.md` in all three runs, because `CLAUDE.md` points to it. A pointer that sits in the context the
  agent always reads is not a hidden convention; a version where the policy is only in a file nobody links to would be a different test, and was not tried.
- The runs do not show whether the traps were met and handled or never met: no per-failure data exists, and the transcripts were not read for it.

## Caveats

- n = 3 per cell; with 9 of 9 on each side the pass rate is only bounded (a true failure rate below about 30% is compatible with 0 of 9 failures).
- The tasks are not proven hard, only not-failed-by-this-model-in-3-runs. The model was the default of the runner for both variants.
- `duration_s` and `turns` of concordia runs cover only the last segment (2-5 turns, 25-30 s in several runs); use `main-session/` for turns and cost, and `results.csv` for whole-run cost.
- `main-session/` holds the output of `benchmark/scripts/main-session.py` over every batch in the config directory (124 runs), not only this one; this batch is `20261204-114043`. Raw transcripts are not committed.
- Local user names were replaced by `user` in the recorded paths.
