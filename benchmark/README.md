# Concordia benchmark

A reproducible way to answer one question: **does an orchestration setup make Claude Code deliver
correct code more often, and at what cost?** It compares Claude Code without plugins, with
Concordia and with Superpowers on the same tasks, small and large.

## How it works

1. `app/` is a small ASP.NET Core API (VetAgenda: veterinary appointments) with a test suite and
   one real bug.
2. Each task in `tasks/` has a prompt (`task.md`) and **hidden acceptance tests** (`hidden/`) that
   only talk to the API over HTTP, so they work with any implementation.
3. For every task × variant × run, the runner copies `app/` into a fresh git repository and runs
   `claude -p` with the prompt. Then it runs the agent's own test suite as the agent left it, replaces
   the `tests/` folder with the original one from `app/`, copies the hidden tests in, and runs the
   hidden and the original tests against the agent's production code.
4. A run **succeeds** when every hidden test, every original pre-existing test and every source check
   of the task passes.

**The agent's tests.** Restoring `tests/` removes whatever the agent changed or added there, so:

- Deleting or weakening a pre-existing test cannot hide a regression: the original test runs anyway,
  and the run fails if the behavior broke. Removing a test whose behavior still works does not fail
  the run, because that behavior is still verified.
- Tests the agent added count only through its own suite: the `own_suite_passed` and
  `own_suite_total` columns of `results.csv`. They are reported and never affect success, so every
  variant is judged by the same tests, and writing more tests neither helps nor hurts a run. The
  count includes the pre-existing tests the agent kept. If that suite does not build, both columns
  are `0`.

| Task | Size | Kind | What it asks |
| --- | --- | --- | --- |
| S01 | small | feature | Reject appointments in the past, using `IClock` |
| S02 | small | fix | Double booking across midnight (the planted bug) |
| S03 | small | feature | Daily agenda endpoint |
| L01 | large | feature | SQLite storage through EF Core (new dependency, schema), then cancellation with a late-cancellation fee |
| L02 | large | feature | Working hours changed through an API-key protected endpoint, scheduling rule and availability endpoint |
| L03 | large | feature | Recurring appointment series (all or nothing, midnight-spanning conflicts) and a daily limit that also changes single bookings |
| L04 | large | feature | Cancellation and a waitlist that fills freed slots (FIFO with skipping, case-insensitive duplicates, error mapping) |
| H01 | large | feature | A pet cannot be booked in two places (overlap plus a 15-minute gap between veterinarians, across midnight) |
| H02 | large | feature | Owner cancellation with a management code that must not leak, and a lockout after 5 wrong codes |
| H03 | large | feature | No-show tracking and an owner block whose numbers are only in `docs/clinic-policies.md` (task overlay) |

L03 and L04 were added because every run of the first five tasks passed, so the benchmark could not
show whether a token saving costs quality. Each has traps that a quick reading misses and a
reference solution in `tasks/<id>/reference/src` (files laid over the base app's `src`); `sanity.sh`
proves the hidden tests fail on the base app and pass with the reference.

H01-H03 were written to be tasks where one unverified pass tends to fail (edge cases over several methods, a security-sensitive change, a rule
whose numbers live in a doc). Each has hidden tests and a reference solution like L03 and L04. A task folder may hold an `overlay/` folder, laid
over the app before the run (H03 uses it for `docs/`). First results: `results/baseline-erra-2026-12-04/`, where both variants passed every run.

The agent never sees the hidden tests. Prompts state the full contract (routes, status codes,
error codes), so a failure means the implementation is wrong, not that the test guessed a name.

The large tasks are written to triage as Large under Concordia's `feature` skill: L01 adds a
dependency and a schema, L02 is security-sensitive, and both cross layers. Hidden tests use only HTTP
and `IClock`, so they cannot see that L01 stores appointments in SQLite, or that L02 reads the key
from configuration and compares it in constant time. A run that skipped those parts would pass the
tests while spending less.

**Source checks** cover that gap. `sourceChecks` in a task's `meta.json` lists text patterns that the
runner looks for in the agent's `src/` folder, the same for every variant. A failed check fails the
run, and the counts appear in the `source_checks_passed` and `source_checks_total` columns. They catch
a run that skipped the work, but a text match shows that the code is there, not that it runs, and an
agent that wanted to could satisfy one with dead code. L01's checks do not prove that appointments
reach the database, and L02's "never log them" is not checked at all. Only L01 and L02 have source
checks.

## Running it

Requirements: .NET 10 SDK, Claude Code, `ANTHROPIC_API_KEY`.

```bash
# Sanity check, no AI: base app is green, every task's hidden tests fail on it, and the source
# checks accept the required code and reject the shortcuts
benchmark/scripts/sanity.sh

# Build the Concordia hook for this machine (the concordia variant loads the plugin from this repo)
build/publish-local.sh

# Run: all tasks, three variants, three runs each
dotnet run benchmark/runner/run.cs -- --variants baseline,concordia,superpowers --runs 3

# A quick subset
dotnet run benchmark/runner/run.cs -- --variants baseline,concordia --tasks S02,L01
```

Results land in `benchmark/results/<timestamp>/`: `results.csv` (one row per run, including the
agent's own suite), `runs.jsonl` and `summary.md` (success rate, hidden tests passed, mean and median
cost, median tokens, time and turns per size and per task). Work folders
of failed runs are kept in the system temp folder for inspection.

**Run log (`runs.jsonl`).** One JSON line per run: `task`, `size`, `kind`, `variant`, `run`, `startedAt`,
`model` (when `--model` is given), `sessionId`, `outcome` (`pass`, `fail`, `agent_error` or `timeout`),
`passed`, hidden, visible and source-check counts, `durationSeconds`, `turns`, `costUsd`, `tokens`
(`input`, `output`, `cacheRead`, `cacheWrite`, `total`) and `byModel` (the same split per model, from
Claude Code's `modelUsage`, so subagents on another model show up). `results.csv` has the same totals in
`total_tokens`, `outcome` and `models`. Review rounds are not in the headless output of Claude Code, so they are
not recorded; tokens per agent are, with `--roles` (next paragraph). This is the benchmark's slice of the run log in issue #18.

**Tokens per role (`--roles`).** Runs `claude -p --output-format stream-json --verbose` and adds to each `runs.jsonl`
line `roles` (one entry per role: `main` or the subagent type, such as `concordia:planner`, with `input`, `output`,
`cacheRead`, `cacheWrite`, `total`, `costUsdEstimated` and `tools`: calls and result bytes per tool name) and
`roleCheck` (the role sum against `modelUsage`: `totalGapPercent`, `maxGapPercent`). The raw stream and the session
transcripts of the run are kept in `raw/<task>-<variant>-<run>/`. The stream alone is not enough: it carries no
subagent messages and its main-session output counts are placeholders, so the usage comes from the transcripts Claude
Code writes under `<config dir>/projects/` (a run with an isolated config dir reads that dir). Role cost is an
allocation of each model's reported cost by price-weighted tokens, not a measurement.

**Time per stage (`--stages`).** `dotnet run benchmark/runner/run.cs -- --stages <config dir>/projects <out dir>` reads
the transcripts of earlier runs (no AI) and writes `runs.jsonl` and `table.md` with wall time, tokens, allocated cost,
turns and tool calls per stage: triage, planner, test-author, implementation, review-pack, reviewers, review-merge,
fixes after review, gate and final report for concordia runs; explore, edit, test/build and respond for baseline runs.
`--stages-table <runs.jsonl>` renders the table again. See `results/stages-2026-12-03/README.md` for how turns are
assigned to stages and what the numbers cannot tell.

**Review evaluation (`--review-eval`).** Measures the review alone: 12 changes to the sample app, 8 with one planted bug and 4 clean, each reviewed
by a headless session that runs section 3 of the `feature` skill and nothing else. Reports recall per category, false positives and the cost of a review.
See `review-eval/README.md`; first results in `results/review-eval-2026-12-03/`.

**Cost and safety.** Each run is a full agent session. A complete run (5 tasks × 3 variants × 3 runs)
is 45 sessions. Runs use `--permission-mode bypassPermissions` inside throwaway copies, so run the
benchmark in a container or VM, never on a machine with credentials you care about.

## Fairness rules

- Every variant gets the same prompt text. Concordia's variant prefixes it with its own skill
  (`/concordia:feature` or `/concordia:fix`), because that is how the plugin is meant to be used;
  Superpowers activates its skills on its own.
- Runs are headless, and a process that waits for plan approval would stop there. The runner ends
  every prompt, for every variant and task, with the same sentence: "No human is available during
  this run and any plan counts as approved, so continue without waiting for approval."
- Each variant runs with its own `CLAUDE_CONFIG_DIR` (`benchmark/.config/<variant>/`), so plugins
  installed for one variant never leak into another. To prepare the Superpowers variant once:

  ```bash
  CLAUDE_CONFIG_DIR=benchmark/.config/superpowers claude
  # inside Claude Code:
  /plugin marketplace add obra/superpowers-marketplace
  /plugin install superpowers@superpowers-marketplace
  ```
- Use the same model for all variants (`--model`), and at least three runs: agent results vary
  between runs, and one run proves nothing.
- Publish the whole `results.csv`, not only the summary.
