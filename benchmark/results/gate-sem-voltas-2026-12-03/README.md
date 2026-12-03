# Gate without detours, 2026-12-03

Change under test (plugin 0.4.1): the Stop gate does not run while background subagents are still running (read from the session transcript);
the Stop after the last one reports runs the whole gate as before. Build, tests, removal checks and the attempt cap are untouched.

```
dotnet run benchmark/runner/run.cs -- --variants concordia --tasks L01,L02,L03,L04 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"
```

The output folder was renamed to this one. The raw transcripts are not committed. Gate numbers (stops, blocks, seconds) come from `--stages` over the transcripts.

## Diagnosis: why the gate blocked (30 concordia large runs, 5 batches)

10 of the 30 runs had a blocked Stop (5 of 18 in the stages batches, 5 of 12 in `../reviewer-unico-2026-12-03`), 10 blocked Stops in all. Every one has the same cause:

| Cause | Blocked Stops | Of those |
| --- | ---: | --- |
| Tests failed (`Failed ...` lines in the message) | 10 | all 10 were tests the test-author had just written, red on purpose (feature not built yet: 404, 405, missing key) |
| Build failed | 0 | |
| Formatter diff | 0 | the gate already formats before building, so it cannot block |
| Flaky or pre-existing failure | 0 | |
| Test removal, locked files, timeout, invalid config | 0 | |

What happened each time: the main session started the planner and the test-author in the background and ended its turn to wait ("I'll continue when they finish"). That turn end is a Stop. The
test-author had already put red tests on disk, so the gate built, ran the tests (30 to 60 s), blocked with the failing test names, and woke the session, which answered some form of "expected, the
feature does not exist yet, I'll implement now". In at least 2 of the 10 the test-author was still writing, so the main session started on production code while the tests were still changing. The
message itself was already short (failing names, the first error and the first source frame, at most 30 lines), so message size was not the problem.

Cost of the retry: the stages tool charges the turns from the block to the next Stop to the gate, median 0.58 USD (0.38 to 0.83, n = 10), 6 to 15 turns. Most of that is the implementation the
session had to do anyway after the test-author finished; what the block adds is the gate run (30 to 60 s), one extra wake-up and the failure text in context. So the avoidable cost is
smaller than the 0.65 USD the stage numbers suggest, and it was not measured separately.

The candidates that the data does not support were not built: telling the skill to run format/build/tests before stopping (the red state is intended), auto-applying the formatter (never the cause), shortening the message (already short), running affected tests first (the failing run is the point).

## Fix

`PendingAgents` reads `transcript_path`: an agent launched with `async_launched` and without a `<task-notification>` that says completed, failed or killed is pending, for at most 30 minutes after its launch
(so an agent that died cannot switch the gate off for good). While one is pending the Stop returns without formatting, building or testing and without clearing the edited files, so the next Stop verifies them.
An unreadable transcript means the gate runs. Tests: `PendingAgentsTests` (12), including one that shows red tests are let through while an agent is pending and blocked once it has reported.

## Result

| Measure | 0.4.0 (`reviewer-unico`) | 0.4.1 |
| --- | ---: | ---: |
| L01-L04 passes | 12/12 | 12/12 |
| Runs with a blocked Stop | 5 of 12 | 0 of 12 |
| Blocked Stops | 5 | 0 |
| Stop hook runs | 31 | 30 |
| Median time in the gate per run (s) | 61.5 | 45.0 |
| Median cost per run (USD) | 1.46 | 1.49 |
| Median wall time (s, first to last transcript timestamp) | 446 | 510 |

Per task, median cost: L01 1.27, L02 1.68, L03 1.55, L04 1.27 (0.4.0: 1.36, 1.60, 1.71, 1.16).

## Pass bar

| Item | Bar | Result | Met |
| --- | --- | --- | --- |
| L01-L04 pass rate | 12/12 | 12/12 | yes |
| Gate blocks fewer | fewer than 5 | 0 | yes |
| Median cost of a large task | below 1.46 USD | 1.49 USD (+2%) | **no** |

The bar was not met: the cost did not fall. The blocks are gone and the gate time fell by about a quarter, but the median cost is inside the spread between runs (0.99 to 1.76 USD), so this
batch shows no saving and no loss. The likely reason is the one in the diagnosis: the work after a block is work the session does anyway.

## Not verified

- n = 12 against n = 12, one login, one machine: a 0.03 USD difference in the median cannot be told from noise.
- The wall time went up (446 to 510 s). Not investigated; it may be noise, or the session now waits for the test-author instead of starting early. The `duration_s` and `turns` columns cover only the last segment.
- The avoidable cost of a block (gate run plus one wake-up) was not measured on its own; only the whole span to the next Stop was.
- Whether the real Stop hook input carries `transcript_path` at the time of the Stop was seen working here (0 blocks of this cause in 12 runs), but the transcript is read while the session writes it; a launch not yet flushed would only make the gate run, as before.
- The hook binary was a self-contained non-AOT build of this branch (no AOT toolchain on the machine).
