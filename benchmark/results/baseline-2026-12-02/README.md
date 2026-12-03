# Token baseline, 2026-12-02 (B0c)

Command: `dotnet run benchmark/runner/run.cs -- --variants baseline,concordia --tasks S01,S02,S03,L01,L02 --runs 3 --shared-config --claude-args "--setting-sources project,local"`

30 runs, Claude Code 2.1.292, default model (Opus 5.5, with Sonnet 5.5 for subagents), concordia variant loaded from this repository (`--plugin-dir`, hook binary built non-AOT because this machine has no MSVC linker).

## Caveats
- Run with the owner's login (`--shared-config`). `--setting-sources project,local` kept the user-level settings out, so the installed plugins (concordia 0.3.8, claude-security, andrej-karpathy-skills, csharp-lsp) were NOT loaded and the installed concordia did not double-load. The owner's global `~/.claude/CLAUDE.md` still applied to both variants (it is not a settings source), so "baseline" is not vanilla Claude Code.
- The valid use of these numbers is a before/after comparison of the concordia variant under this same environment, not an absolute comparison with vanilla Claude Code.
- Tokens are the sum of `modelUsage` (main session plus subagents). The top-level `usage` field of Claude Code's JSON covers only the main session, so the runner was changed to prefer `modelUsage`. `results.csv` and `runs.jsonl` here were rewritten after the run with those sums; `summary.md` was produced by the runner before the fix, so its median-token column is main-session only. Use `table.md`.
- `duration_s` and `turns` come from the result line and, for runs that used subagents, look like the final segment only (some concordia runs report 2 turns and 36 s). Do not read them as wall time; cost and tokens are complete.
- n = 3 per task: medians are indicative.

See `table.md` for the medians.
