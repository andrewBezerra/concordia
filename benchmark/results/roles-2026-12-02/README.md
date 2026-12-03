# Tokens per role, concordia variant on large tasks (2026-12-02)

Command: `dotnet run benchmark/runner/run.cs -- --variants concordia --tasks L01,L02 --runs 3 --shared-config --claude-args "--setting-sources project,local" --roles`

6 runs (L01 x3, L02 x3), same environment as `../baseline-2026-12-02/` (Claude Code 2.1.292, owner's login, user-level settings kept out, concordia loaded from this repository with a non-AOT hook binary). All 6 passed every hidden test, visible test and source check.

- `table.md`: medians per role, top tools, the three biggest consumers.
- `runs.jsonl`: one line per run, with `roles` and `roleCheck` (see `benchmark/README.md`). `results.csv` and `summary.md` are the runner's usual outputs.
- The raw `stream-json` streams and session transcripts of each run were kept locally (`benchmark/results/<timestamp>/raw/`) and are not committed: transcripts can contain private instructions and tool output.
- Regenerate the table body: `dotnet run benchmark/runner/run.cs -- --roles-table benchmark/results/roles-2026-12-02/runs.jsonl`.
