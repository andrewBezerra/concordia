# Time, tokens and cost per stage, 2026-12-03

Command: `dotnet run benchmark/runner/run.cs -- --stages <claude config dir>/projects benchmark/results/stages-2026-12-03`

No new AI runs: this reads the session transcripts that Claude Code kept for the 48 benchmark runs of `../baseline-2026-12-02/`, `../roles-2026-12-02/` and `../hard-2026-12-03/`, and splits each run into stages. All 48 were read.

- `table.md`: medians per stage for each variant and task size, token, cost and time shares, the extra cost of concordia over baseline split by stage, gate retries and wall time.
- `runs.jsonl`: one line per run (task, variant, run, batch, wall time, cost, gate counts and one entry per stage). No transcript text.
- Regenerate the table from `runs.jsonl`: `dotnet run benchmark/runner/run.cs -- --stages-table benchmark/results/stages-2026-12-03/runs.jsonl`.
- The raw transcripts are not committed: they can contain private instructions and tool output.

## How a run is split

- Wall time of the run is the first to the last timestamp across the main transcript and every subagent transcript, not `duration_s`. It is a little below the `totalDuration` that Claude Code reports (`reportedSeconds` in `runs.jsonl`; startup is not in the transcript timestamps).
- A turn is one assistant message (its content blocks share an id) plus the tool results it received. Tokens come from the message's `usage`, the last line of a message winning, as in `RoleUsage.cs`. A subagent's whole transcript goes to the stage of its type.
- Cost per stage is each model's `cost-state` cost split by price-weighted tokens (the allocation `--roles` uses), so it is not a measurement.
- Concordia stages of main turns: `triage` (everything before the first Agent call or edit), `planner`, `test-author` and `reviewers` (the turn that starts the subagent, plus the subagent's own transcript), `implementation` (other turns before review), `review-pack` and `review-merge` (turns that run those commands), `fixes after review` (turns after the merge until the report), `final report` (the text-only turn before a Stop), `gate`.
- `gate` is the time of the Stop hook (the hook's own `durationMs` when recorded, otherwise the time since the end of the last turn or subagent), plus the turns after a blocked Stop until the next Stop, which are the cost of the retry. The hook itself costs no tokens.
- Baseline stages of main turns: `edit` (Edit/Write, or a shell command that writes a file), `test/build` (a shell command running `dotnet`), `explore` (Read/Grep/Glob, other shell commands and subagents), `respond` (text only).

## Caveats

- A stage's wall time is the union of its intervals: each main-session turn counts from the end of the previous turn to its own end (a foreground subagent runs inside the turn that waits for it, so it is counted once), and each subagent counts from its first to its last timestamp. A background subagent runs concurrently with the main session, so stage walls can add up to more than the run's wall time; the extra-cost table has a row for this.
- Idle time after an allowed Stop (the session woken later by a background task) is charged to the next turn, usually `final report`, not to `background wait`. A few runs have a `final report` of several minutes for this reason.
- `fixes after review` starts at the `review-merge` command. Edits after reviewers that ran without a merge stay in `implementation`, so that row understates the fixes.
- Concordia on L01 and L02 ran in two batches (6 runs in `baseline-2026-12-02`, 6 in `roles-2026-12-02`). All 12 are included, so large concordia has 18 runs and large baseline 12.
- In 46 of 48 runs the stage token sums match Claude Code's `modelUsage` within 5%. Two runs hold fewer tokens in their transcripts than reported (S03 concordia 3, 27.9%; L01 concordia 1 of the second batch, 6.4%); their stage numbers are low by that gap.
- Which stage a turn belongs to is a heuristic on tool names and commands (for example a shell heredoc counts as an edit), not a label Claude Code wrote.
- n = 9 per variant for small tasks and 12 to 18 for large ones: medians are indicative. Same environment as the earlier results (owner's login, the owner's global `CLAUDE.md` applied to both variants).
