# Why the main session costs more, and varies more, on large tasks (2026-12-03)

Analysis only: no plugin change, no new benchmark run. It reads the session transcripts Claude Code kept for the large-task runs (L01 to L04) and looks at the **main session** alone (the model that runs `/concordia:feature`, not the planner, test-author and reviewer subagents).

- `tables.md`: every table below plus the per-run table of all 24 runs of the primary set (generated).
- `runs.jsonl`: one line per run of **all 66** large-task runs found (6 batches), with per-turn cost, context, phase label and tool counts. No transcript text, no paths.
- Regenerate: `python benchmark/scripts/main-session.py <claude config dir>/projects benchmark/results/sessao-principal-2026-12-03`. The raw transcripts are not committed.

## How it was measured

- A turn is one assistant message id (the last line of the message wins, as in `RoleUsage.cs`). Cost is tokens times a list price fitted to the `modelUsage` of the earlier results (Opus 5.5 main model: output 25, cache read 0.257, cache write 4.84 USD per million tokens; Sonnet 5.5: 10, 0.2, 2.5). The estimate of the **whole** session (main + subagents) is within 1.3% (median) and 4.7% (max) of the `cost-state` Claude Code wrote, over 66 runs. The per-role allocation in `runs.jsonl` of the earlier results is a different method (price-weighted tokens), so main costs here differ by about 3% from it (L01 run 1: 1.59 here, 1.65 there).
- Primary set: the 12 concordia runs of the newest batch (`20261203-221016`, the one with the light test-author) and the 12 baseline runs (batches `20261202-222807` for L01 and L02, `20261203-112821` for L03 and L04; 3 runs per task). The 5 earlier concordia batches are only in the by-batch table.
- Phase of a turn is a heuristic on tool names and commands (for baseline, `triage` is the exploration before the first edit). A "thin turn" is a turn with under 500 output tokens that edits nothing.
- Same environment as the other results: the owner's global `CLAUDE.md` applies to both variants (for example the NuGet latest-version rule, which costs 0.5 to 0.6 lookups per run in both).

## What the data says

**The main session is not where most of the gap is.** In the primary set the Concordia run costs a median of $1.42 (whole run) against $0.85 for baseline. The main session is $1.02 against $0.83 (mean $1.04 against $0.81, +$0.24); the subagents are a median $0.46. So the main session explains about a third of the $0.57 gap, and the three subagents about two thirds. The "optimized" reviewer, gate and test-author did not remove the subagent cost: it is still $0.46 per task. The by-batch table shows the main session did not move across the optimizations ($0.90 to $1.13 in every batch); only the subagent part fell, from $1.04 to $1.26 down to $0.46 to $0.51.

**Where the extra main-session $0.24 comes from: tokens, not text.** Output tokens are the same (18.7k against 19.3k per run): Concordia does not write more code in the main session. What doubles is the number of turns (19.9 against 10.8) and with it the cache reads (1.13M against 0.45M tokens, +$0.18) and cache writes (+$0.06). The cost of a run follows its turn count almost exactly: over the 12 concordia runs, turns against main cost has r = 0.95, about $0.039 per turn. Tool output is not the cause: the main session receives 37.6 KB of tool results per run against 19.9 KB, about 4k extra tokens.

Context size per turn: first turn 35k (30k baseline, the skill and session context add about 5k), median 60k (45k), maximum 73k (60k).

Exact reconciliation of the +$0.24 (mean per run, USD): the phases only Concordia has cost 0.122 (briefing) + 0.039 (wait/poll) + 0.148 (review) + 0.039 (fix after review) = 0.348; Concordia explores less before editing (-0.092), runs fewer fat build/test turns (-0.034), implements about the same (+0.020) and reports about the same (-0.006). Total +0.236.

## The causes, ranked by cost per task

Costs are the mean main-session cost per run in the 12 concordia runs of the primary set. Causes 1 to 3 and 5 split the Concordia-only phases above; cause 4 explains the spread between runs, not the mean.

### 1. Review handling in the main session: $0.19 (review $0.148 + fixes $0.039)

Per run the main session spends 3.9 turns on review: `review-pack`, the Agent launch, **retyping the reviewer's JSON into a file** (the skill says "save verbatim", so the model re-emits 650 to 1,240 output tokens), `review-merge`, and then the fixes. In 4 of 12 runs `review-merge` rejected the answer (`INVALID` / "lens is missing"), because the main session's brief replaced the reviewer's own answer format (L01 run 2, L02 runs 1 and 3, L03 run 3; in L02 run 3 the transcript says "My brief replaced the reviewer's own answer format; that was my mistake"). Those runs spend $0.223 in the review phase against $0.110 when the merge accepts the answer first time (+$0.11 each, +$0.04 per task on average), and they pay a second reviewer pass in the subagent cost ($0.46 against $0.42 per run).

### 2. Briefing: $0.12 (1.3 turns, 3.2k output tokens per run)

Before launching the subagents the main session writes `request.md` (2.4k to 2.6k output tokens in the runs I read: a rewrite of the user's own request) and then two briefs of about 1.7k tokens together. Output costs $25 per million, so this is about $0.08 of the $0.12, spent on text that already exists in the prompt. Briefing is 1 to 2 turns at 35 to 44k context.

### 3. Waiting and polling: $0.04 on average, up to $0.15

1.5 turns per run, tiny ones. The worst case is L03 run 1: after launching the agents it ran `echo waiting`, then `true`, then `ToolSearch select:Monitor`, a failing `until grep` loop on the progress file, the `Monitor` itself and an empty turn: six turns at 46k to 51k context, $0.146, and none of it moved the work forward. L03 runs 2 and 3 spend $0.08 each in the same way. Nothing in the skill says what to do while the agents run.

### 4. Many small steps, which is what makes the spread (L01 run 1: 31 turns, $1.59; L01 run 3: 12 turns, $0.73)

Cost per turn is almost constant ($0.039), so the spread is the spread in turns. The 31-turn run (the "52 turns, $2.09" run; the 52 is the `turns` field of the benchmark result, which I could not reproduce from the main transcript: it holds 31 model responses) shows what adds turns:

- 16 thin turns, $0.60 of its $1.59 (median run: 10 thin turns).
- 13 implementation turns ($0.68): a heredoc edit script that failed in Git Bash and had to be redone through a scratch file, seven separate `Read` calls of files it had printed with `cat` two turns before (the `Write` tool requires a prior `Read`; small in bytes and not specific to Concordia: baseline averages the same 1.25 such reads per run), and files written one or three at a time instead of in one turn.
- The main session also added its own tests (`PersistenceTests.cs`, a concurrency test) and then verified them by undoing the fix: it removed the lock and ran the suite three times (about 190 s), restored it, and after the review did the same for the concurrency token (3 more runs, 75 s). About five turns, roughly $0.15 to $0.20 (estimate from the turn costs). The skill does not ask for this.
- 6 `dotnet` runs, 4 of them red, against 3.8 and 1.7 for the average concordia run (2.7 and 0.8 for baseline). Some red runs are on purpose (the tests-first red check).
- Output of 29.2k tokens against a median 18.7k ($0.73 of the $1.59).

The other expensive run, L03 run 1 ($1.20, 26 turns), spends 6 of them polling (cause 3) and 14 on implementation.

### 5. Fixed prefix: about $0.02

The first turn already carries 35k tokens against 30k for baseline (the 1,220 word skill, the session-start context and the Concordia tool descriptions). Over 20 turns, 5k extra tokens at cache-read price is $0.025. Small, but it is paid on every turn of every run.

## Fixes, ranked by saving

Savings are per task, main session only, and **overlap**: the main session has only $0.24 to give back over baseline, so together they cannot exceed about $0.15 to $0.20 per run (Concordia $1.42 to about $1.25). Closing the other $0.4 means the subagents, which this analysis did not open.

| # | Fix to the skill or hooks | Targets | Expected saving per task | Certainty |
| --- | --- | --- | --- | --- |
| 1 | **Review without retyping and without a custom format.** In `feature/SKILL.md` section 3, the reviewer brief is "pack path + lens list" and nothing about the answer format (the agent definition owns it). Add a `review-merge --last` (or a SubagentStop hook that saves the reviewer's answer to the scratch file) so the main session no longer re-emits the JSON, and make `review-merge` accept a bare `{"findings": [...]}` (Postel). | Cause 1 | $0.09 to $0.12: the retype turn ($0.05 to $0.06), plus the rejection (+$0.04 on average, 4 of 12 runs) and its second reviewer pass | [Provável]: the rejection count and its cost are measured; the saving of the retype turn is estimated from turn costs, not tried |
| 2 | **Batch the small steps.** One rule in the skill: chain build, test and output filter in one `Bash` call; print every file you need in one call; write all new files of a step in one turn; do not run the tests more than once per change. | Cause 4 and the thin turns (10.1 against 4.1) | $0.06 to $0.12 (2 to 3 turns at $0.039) | [Provável]: the turn price and the turn gap are measured; how many turns the rule removes is not |
| 3 | **Brief from a file written by a hook.** A SessionStart/UserPromptSubmit hook saves the user's request to the scratch folder; the skill's brief becomes "read `<path>`; do X; answer format" in under 80 words. No `request.md` rewrite. | Cause 2 | $0.07 to $0.08 (the rewrite is 2.4k to 2.6k output tokens, $0.06, plus half of the two briefs) | [Provável]: the output tokens are measured; whether the planner and the test-author do as well with a shorter brief is not (the quality gate of the benchmark would have to confirm it) |
| 4 | **Say what to do while the agents run**: do independent work, or end the turn; never poll, `sleep`, `echo`, load `Monitor` or read the progress file (the completion notice wakes the session). | Cause 3 | $0.04 on average, $0.15 in the worst runs | [Provável]: the cost of the polling turns is measured; that ending the turn does not trip the Stop gate is not (the gate runs on every stop) |
| 5 | **Trust the test-author's red run.** The skill step "run those tests yourself and confirm they fail" repeats a run the test-author already made. Have it report the failing summary and let the main session run the suite once, after implementing. Drops the `git stash` dance (3 of 12 runs). | Cause 4 | $0.03 to $0.06 | [Chute]: I did not isolate the cost of the red check from the other test runs |
| 6 | **Shrink the fixed prefix.** Keep `feature/SKILL.md` to the triage table and the three pipelines, and move review and briefing detail to a file read only when that step starts. | Cause 5 | $0.01 to $0.02 | [Chute]: the extra 5k tokens are measured, how many of them the skill owns is not |

## What was not verified

- Prices are fitted, not published: the whole-run estimate is within 4.7% of `cost-state`, but the split between cache read and cache write is only as good as the fit (residual up to $0.08 on a single model-run for Opus).
- No fix was tried. Every saving above is arithmetic on measured turn costs, not a re-run; none has been checked against the quality gate (hidden tests, source checks).
- The number of turns the batching rule removes, and whether ending the turn while agents run is safe with the Stop gate, are assumptions.
- The "52 turns" figure could not be reproduced from the main transcript (31 model responses); I did not look for where the benchmark counts it.
- The subagent cost is `cost-state` minus the main estimate, so it assumes `cost-state` is the sum of all agents.
- n = 12 per variant (3 per task): the medians are indicative. The phase labels are a heuristic; a turn that both edits and runs the tests counts as an edit.
- Only large tasks (L01 to L04) and only the newest concordia batch for the cause ranking; the earlier batches ran other plugin versions.

## Tables

Per-run table: see `tables.md`.

### Medians

| Task | Variant | Runs | Turns | Main cost | Cache read | Cache write | Output | Ctx first | Ctx median | Ctx max | Subagents | Whole run |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | baseline | 3 | 11 | $0.61 | $0.11 | $0.17 | $0.34 | 30k | 41k | 51k | - | $0.63 |
| L01 | concordia | 3 | 24 | $1.21 | $0.36 | $0.31 | $0.55 | 34k | 64k | 79k | $0.45 | $1.66 |
| L02 | baseline | 3 | 10 | $0.91 | $0.11 | $0.22 | $0.60 | 30k | 46k | 61k | - | $0.92 |
| L02 | concordia | 3 | 20 | $1.04 | $0.31 | $0.29 | $0.45 | 35k | 62k | 74k | $0.48 | $1.41 |
| L03 | baseline | 3 | 10 | $0.72 | $0.11 | $0.20 | $0.41 | 30k | 45k | 56k | - | $0.75 |
| L03 | concordia | 3 | 23 | $1.16 | $0.37 | $0.32 | $0.46 | 35k | 67k | 82k | $0.47 | $1.66 |
| L04 | baseline | 3 | 10 | $0.88 | $0.11 | $0.22 | $0.54 | 31k | 46k | 61k | - | $0.89 |
| L04 | concordia | 3 | 16 | $0.81 | $0.20 | $0.24 | $0.40 | 35k | 55k | 64k | $0.32 | $1.14 |
| all | baseline | 12 | 10 | $0.83 | $0.11 | $0.22 | $0.49 | 30.0k | 45.0k | 60.0k | - | $0.85 |
| all | concordia | 12 | 20 | $1.02 | $0.30 | $0.28 | $0.45 | 35.0k | 60.0k | 73.0k | $0.46 | $1.42 |

### Mean tokens and phases per run

| Variant | Runs | Cache read tokens | Cache write tokens | Output tokens | Turns | Main cost | Thin turns $ (n) | dotnet calls/failed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | 12 | 0.45M | 43k | 19.3k | 10.8 | $0.806 | $0.19 (4.1) | 2.7/0.8 |
| concordia | 12 | 1.13M | 59k | 18.7k | 19.9 | $1.042 | $0.39 (10.1) | 3.8/1.7 |

Phase per turn is a heuristic on tool names and commands. For baseline, `triage` is the exploration before the first edit. Mean over runs.

| Phase | Base turns | Base $ | Base time | Concordia turns | Concordia $ | Concordia time |
| --- | --- | --- | --- | --- | --- | --- |
| triage | 4.2 | $0.227 | 110s | 1.9 | $0.135 | 31s |
| briefing | 0.0 | $0.000 | 0s | 1.3 | $0.122 | 56s |
| wait/poll | 0.0 | $0.000 | 0s | 1.5 | $0.039 | 21s |
| implement | 3.3 | $0.338 | 106s | 6.3 | $0.358 | 180s |
| build/test | 2.2 | $0.191 | 62s | 2.9 | $0.157 | 136s |
| review | 0.0 | $0.000 | 0s | 3.9 | $0.148 | 112s |
| fix after review | 0.0 | $0.000 | 0s | 1.0 | $0.039 | 24s |
| final report | 1.0 | $0.051 | 22s | 1.0 | $0.045 | 30s |

### Tool calls and bytes returned (mean per run)

| Tool | Base calls | Base bytes | Concordia calls | Concordia bytes |
| --- | --- | --- | --- | --- |
| Agent | 0.0 | 0 | 2.9 | 5073 |
| Bash | 7.9 | 18470 | 13.1 | 30210 |
| Edit | 2.1 | 382 | 3.1 | 634 |
| Monitor | 0.0 | 0 | 0.1 | 26 |
| PowerShell | 0.2 | 180 | 0.0 | 0 |
| Read | 1.2 | 381 | 1.2 | 990 |
| SendMessage | 0.0 | 0 | 0.2 | 41 |
| ToolSearch | 0.0 | 0 | 0.4 | 0 |
| Write | 1.9 | 459 | 2.5 | 606 |

### Review handling in concordia runs

| Group | Runs | Review phase $ | Fix phase $ | Turns | Main cost | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| merge rejected the reviewer answer | 4 | $0.223 | $0.049 | 22.0 | $1.12 | $0.46 |
| accepted first time | 8 | $0.110 | $0.034 | 18.9 | $1.00 | $0.42 |

Read of a file already printed by a shell command: 1.25 per concordia run, 1.25 per baseline run. Red check by `git stash`: 3 of 12 concordia runs. NuGet version lookups: 0.50 per concordia run, 0.58 per baseline run.

### By batch (all batches, medians)

| Batch | Variant | Runs | Turns | Main cost | Whole run | Subagents |
| --- | --- | --- | --- | --- | --- | --- |
| 20261202-222807 | baseline | 6 | 10.5 | $0.83 | $0.85 | $0.01 |
| 20261202-222807 | concordia | 6 | 18.0 | $1.04 | $2.03 | $1.04 |
| 20261203-024245 | concordia | 6 | 20.5 | $1.13 | $2.36 | $1.26 |
| 20261203-112821 | baseline | 6 | 10.0 | $0.83 | $0.84 | $0.01 |
| 20261203-112821 | concordia | 6 | 18.5 | $1.06 | $2.24 | $1.22 |
| 20261203-165554 | concordia | 12 | 16.5 | $0.90 | $1.46 | $0.51 |
| 20261203-195224 | concordia | 12 | 20.5 | $1.01 | $1.49 | $0.50 |
| 20261203-221016 | concordia | 12 | 20.5 | $1.02 | $1.42 | $0.46 |

Calibration: whole-session estimate vs `cost-state`, 66 runs, median error 1.3%, max 4.7%.
