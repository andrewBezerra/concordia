# Review evaluation

Answers one question: **how many real bugs does Concordia's current review find, and what does a review cost?**
Later changes to the review (for example a single Sonnet reviewer) can then be checked against these numbers.

## The review set

`cases/` holds 12 changes to the sample app in `../app` (VetAgenda). Each one is a folder with:

- `change.patch`: a patch against `../app`, with its tests. The tests pass on the patched app, so a bug is never caught by the suite.
- `expected.json`: the planted bugs (none for a clean change): `file`, `startLine` and `endLine` (lines of the file after the patch),
  `category` and a one-line `description`.

| Case | What the change adds | Planted bug | Category |
| --- | --- | --- | --- |
| R01 | Admin endpoints behind an API key | The cancel route is mapped outside the key-protected group | security |
| R02 | Cancel endpoint | none (clean) | |
| R03 | Reschedule endpoint | Overlap check rejects adjacent slots, which are allowed | business rule |
| R04 | Search by owner in a SQLite index | The owner text is concatenated into the SQL | security |
| R05 | Workload counter per veterinarian and day | Read, add, write back: concurrent bookings lose updates | data and concurrency |
| R06 | List appointments by owner, with paging | none (clean) | |
| R07 | Cancel and an availability endpoint | Availability treats cancelled appointments as busy | business rule |
| R08 | SMS reminder after booking | The provider key is in the URL, and the URL is logged on failure | security |
| R09 | Recurring series of appointments | An occurrence that conflicts leaves the earlier ones booked (not all or nothing) | data and concurrency |
| R10 | Admin endpoints behind an API key | none (clean) | |
| R11 | Extend an appointment | The longer visit is not checked against the next appointment | business rule |
| R12 | Lock around the overlap check and the insert | none (clean) | |

Eight cases have one bug (3 security, 3 business rule, 2 data and concurrency); four are clean, non-trivial changes that check for false
positives. No comment or name in the code points at a bug. R10 is the clean twin of R01, and R12 fixes the race that the base app has.

The base app has one bug of its own (task S02: appointments are compared by `Start.Date`, so a booking that crosses midnight is missed).
A review may mention it when a change touches or copies those lines. Those findings are real but old, so the scorer lists them apart
(`preExisting`) and does not count them as false positives.

## Running it

Requirements: .NET 10 SDK, Claude Code, the Concordia hook binary for this machine (`build/publish-local.sh`; on a machine without the
native AOT toolchain, publish a self-contained build to `plugins/concordia/bin/<os>-<cpu>/`).

```bash
dotnet run benchmark/runner/run.cs -- --review-eval --runs 2 --jobs 3 --shared-config \
  --claude-args "--setting-sources project,local" \
  --out benchmark/results/review-eval-<date> --progress <file>
# a subset: --cases R01,R03
```

For each case and run the runner copies `../app` into a fresh git repository, commits it, applies `change.patch` and leaves it
uncommitted. Then it runs `claude -p` with the Concordia plugin (`--plugin-dir`) and a prompt that asks for section 3 of the
`feature` skill only: review-pack, a reviewer per lens, review-merge, with the change sized Medium and no fixes. Nothing is implemented. The prompt is
`ReviewEvalRun.Prompt` in `../runner/ReviewEvalRun.cs`.

Isolated config directories need `ANTHROPIC_API_KEY`; `--shared-config` uses your own login, so your global `CLAUDE.md` and
plugins apply (with `--setting-sources project,local` your user settings and hooks do not).

## What is measured

- **Findings** come from the output of the last `review-merge` command in the session transcript, so they are exactly what the
  skill would act on. A session with no such output is `no_merge` and has no findings.
- **Found.** A bug is found when a finding names its file (a longer or shorter path is accepted on a folder boundary) and gives a line
  within 5 lines of the planted range. This is a position match with no AI. It does not read the finding's text, so the findings are
  kept in `runs.jsonl` (`hits` and `other`) and in `raw/<case>-<run>/merged.txt` for a manual check.
- **False positives** are the findings on a clean change (all of them, and those marked `*` that would block). On a case with a bug,
  the findings that do not hit it are counted as `other`.
- **Cost and tokens** are Claude Code's totals for the session: `total_cost_usd` and the sum of `modelUsage` over every model, subagents
  included. **Time** is the first to the last timestamp across the transcripts of the main session and the subagents.

## Results

Per run: `runs.jsonl` (one line, with the findings), `table.md` and `raw/` (the merged review and the final answer). Raw transcripts are
not kept, because they hold the user's own context. Local paths and the user name are removed from everything that is written.

`--review-eval-rescore <results dir>` scores the saved reviews again with no AI (after a change to the scoring), and reads
`manual-check.json` if the folder has one: `{ "R01-1": { "described": true, "note": "..." } }`, one entry per review of a change with a bug.
The table then adds a "recall by manual check" column: a review counts when a finding in the right file describes the planted bug, wherever its line points.

## Limits

- Two runs per case; a finding that appears in one run and not in the other is variance, not a rule.
- A position match is not a judgement: a finding on the right line can talk about something else, and a finding on another line can
  describe the bug. The results README says what the manual check found.
- The sample app is small and the planted bugs were written by the same project that is being measured, so the recall says how the
  review does on this kind of bug, not on code in general.
- The review is one session per change, with the model that Claude Code picks for the main session. The reviewer subagent uses the model in its definition.
