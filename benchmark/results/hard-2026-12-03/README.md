# Hard tasks L03 and L04, 2026-12-03

Command: `dotnet run benchmark/runner/run.cs -- --variants baseline,concordia --tasks L03,L04 --runs 3 --shared-config --claude-args "--setting-sources project,local"`

12 runs, same environment as `../baseline-2026-12-02/` (owner's login, user-level settings excluded, concordia loaded from this repository with a non-AOT hook binary; the owner's global `~/.claude/CLAUDE.md` still applied to both variants).

## Result
Every run passed (baseline 6/6, concordia 6/6). L03 and L04 do not separate the variants on quality, so they are kept as a regression guard, not as a discriminating benchmark. The tasks were not hardened or rerun.

## Caveats
- Tokens are the sum of `modelUsage` (main session plus subagents); `table.md` uses `results.csv`. The median tokens in `summary.md` come from the same file.
- `duration_s` and `turns` of the concordia runs cover only the last segment of the run, not the wall time (some report 46 s and 3 turns). Do not use them; cost and tokens are complete.
- n = 3 per task: medians are indicative.
- Local user names were replaced by `user` in the recorded paths.
