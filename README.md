# Concordia

**Agent orchestration for Claude Code that proves what it ships.**

<p align="center">
  <img src="docs/concordia-flow.svg" width="960"
       alt="How Concordia works: a feature request is triaged as large, tests are written first and fail, an edit to a committed migration is blocked, the gate finds a failing test and sends it back to the agent, the agent fixes it and the gate turns green, review lenses are chosen by rule, and the task is done.">
</p>

Most orchestration plugins ask the agent to test and review its work. Concordia makes it
unavoidable, keeps the process proportional to the task, and measures the result.

- **Verification gate enforced by hooks.** The agent cannot finish while the build or the tests
  are red. Errors come back summarized to a few lines, not as pages of logs.
- **Process sized to the task.** Small changes go straight to implementation plus a test. Medium
  changes get tests first and one reviewer. Large changes get a plan you approve, tests first and
  parallel reviewers.
- **Risk-based review, decided by a script.** A zero-token triage reads the diff and picks the
  review lenses (security, performance, domain) from paths and code signals. The reviewer can
  escalate to one more lens when it sees something outside its own.
- **Measured.** The repository includes a benchmark with small and large tasks and hidden acceptance
  tests that compares Claude Code alone, Concordia and Superpowers. Results are pending.
- **A panel beside the session.** Subagents with their real progress, the pull request's CI with links
  to what failed, the mean CI time with tips, and the tokens per prompt. It opens by itself.

The hooks are a single native binary (C#, Native AOT): a few milliseconds per call and nothing to
install besides Claude Code (2.1.287 or later for the panel; `gh` is optional, for its CI card). A .NET preset ships built in; other stacks work through `concordia.json`.

> Status: early (0.6). The benchmark numbers will be published in this README once collected.

## What's new in 0.6.3

- **Fixes from a real run ([#58](https://github.com/andrewBezerra/concordia/issues/58)).** `review-merge --last` finds a
  reviewer's answer handed back through the hand-back tool, also when the pack is in a linked worktree; and a request
  made in a session that starts outside a git repository is saved to `~/.claude/concordia/requests/`.
- **The cleanup reminder lives in your own folder.** The note that keeps the "background tasks still running" reminder
  from repeating moved from the shared temp folder to `~/.claude/concordia/cleanup/`, so on Linux and macOS another
  user cannot plant a file or a link there for the hook to write or delete.

## What's new in 0.6.2

- **The gate waits for background subagents.** A Stop while a subagent the session started is still running (the test
  author with its red tests, for example) is let through; the Stop after the last one reports runs the whole gate.

## What's new in 0.6.1

- **A leaner test author.** The test-author agent reads only the files its brief names plus one pattern test, writes
  first, runs only the new tests once, and groups same-behavior cases into one parameterized test. In the benchmark
  its median cost fell from 0.229 to 0.162 USD per task.

## What's new in 0.6

- **[Smaller agents at their desks.](#the-panel)** Each subagent in the panel is a 12×12 character (6 terminal rows, was
  8) with the tool of its trade: a moving line chart for the planner, a book turning its pages for the reviewer, a
  bubbling test tube for the test author, and a conductor with a baton for the main session.

## What's new in 0.5.1

- **[Finished worktrees are removed.](#finished-worktrees)** At the session's end, and with
  `concordia-hook cleanup worktrees [--dry-run]`, a worktree whose pull request is merged and that holds nothing new
  is removed. The branch stays. `cleanup.worktrees: false` turns it off.

## What's new in 0.5

- **[Leftover processes](#leftover-processes) are stopped.** What the session's commands leave running after they end
  (MSBuild nodes, test hosts, a stuck `podman`, the fsmonitor daemon of a worktree) is stopped when the agent stops and
  when the session ends. Dev servers are kept by default, and `cleanup.keep` says which others to keep.

## What's new in 0.3

- **[The panel](#the-panel)** opens by itself when a session starts, with four cards: Agents, Pending decisions, Pull request CI and
  Tokens per prompt. Close it and it stays closed until `/concordia-panel`.
- **Agents:** the count of finished subagents, then each one at work with its status, model and time, a percentage only when
  the agent reports one (failures stay for 10 minutes); `/concordia-agents` lists them all, and a screen shows what
  one said and the tools it called. An agent leaves the card when the engine announces its end (`SubagentStop`), not when the
  main session reads the notification.
- **Pull request CI:** the checks of the current branch, links to each failed job and to the checks page, the mean CI time
  per project, and tips drawn from the numbers of its runs.
- **Tokens per prompt:** the last prompt against the mean of the last 20, and what to change to spend less.
- **New commands:** `/concordia-panel`, `/concordia-ci`, `/concordia-tokens`, `/concordia-agents` and `/concordia-agent`.

Headless runs and the gate work as before, except that `claude -p` runs now also count in the token history.

## Install

```text
/plugin marketplace add andrewBezerra/concordia
/plugin install concordia@concordia
```

Then, in each repository:

```text
/concordia:init
```

## Use

| Command | What it does |
| --- | --- |
| `/concordia:feature <request>` | Triage (small, medium or large), then the matching pipeline: tests, implementation, review |
| `/concordia:issue <number>` | Read a GitHub issue, extract its acceptance criteria (or propose them and record them on the issue), then run the feature pipeline |
| `/concordia:fix <bug>` | Reproduce with a failing test, fix the root cause, prove it |
| `/concordia:init` | Write `concordia.json` for the detected stack and check the commands |
| `/concordia-panel` | Open the panel, and undo having closed it |
| `/concordia-ci` | The CI of the current branch's pull request, check by check |
| `/concordia-tokens [clear]` | The tokens of the last 20 prompts, the mean and what to change; `clear` resets it |
| `/concordia-agents` | The subagents and background sessions, with their progress |
| `/concordia-agent <id>` | One subagent's screen: what it said and the tools it called |

The gate works in every session, with or without these commands: whenever the agent changed code,
it must leave the build and tests green before it stops. Files that were already dirty when the
session started do not trigger it, as long as they stay as they were. Once the session changes
anything, the whole working tree is verified, your uncommitted work included.

The gate runs after the agent's final report, so the report only states what the agent ran itself.
A red gate blocks the report and sends the agent back, up to `gate.maxAttempts` times. The next red
stop is released, and stays released until the tree changes. A build or test command that exceeds
`gate.timeoutSeconds` skips the gate. Neither is a pass: no block does not mean green, and the
gate's own message says what happened. The gate also runs when the agent stops to ask you
something, and it cannot tell a question from a finished report. A question asked while the
session's own tests are red is blocked like any other stop, on purpose, so the agent should ask
before making tests red, or finish the step first.

## The panel

A pane with four cards, updating by itself: **Agents**, **Pending decisions**, **Pull request CI** and **Tokens per prompt**. It needs
Claude Code 2.1.287 or later, and works with or without a `concordia.json`. The status line shows CI and tokens together.

Headless runs (`claude -p`) get the commands only: no timers, no `gh` calls, no panel.

It opens by itself when a session starts, on a timer, so it never delays the first prompt. Claude Code only places a pane
nobody asked for from 144 terminal columns (110 once you have opened it yourself). Below that you get one short toast per
session saying to type `/concordia-panel`. Close the pane and it stays closed in later sessions, on every project,
until you type `/concordia-panel` again.

Those commands use a `concordia-` prefix rather than `/concordia:panel`: a command registered at run time can only have
letters, digits, `_` and `-` in its name.

**CI.** The card follows the current branch's pull request through the GitHub CLI, with a link to each failed job and then
to the checks page. Below it come your other open pull requests, in any repository, every 30 s: the five with the latest
activity and the state of their checks. Then the mean CI time of the current repository and tips drawn only from the numbers of its runs, and
the means of up to 3 other projects. A toast says when a running CI ends. It asks `gh` every 30 s, and every 5 minutes once
CI has finished or `gh` fails, keeping the last state on screen through a failure. `gh` is optional: without it, outside a repository, with no GitHub remote or when it is not
logged in, the card says what is missing and everything else keeps working.

**Pending decisions.** The decisions still to be made, read every 5 s from `~/.claude/concordia/pending-decisions.json`,
which whoever works with you keeps, across all your projects. What blocks comes first, in red, then what carries a risk,
in yellow. No file means nothing is pending.

```json
{ "decisions": [{ "title": "Name the decision", "blocks": "What waits for it", "risk": "What can go wrong", "url": "https://github.com/o/r/issues/1" }] }
```

Only `title` is required; `url` must be https, and is where the decision is described.

**Tokens.** Each prompt is counted with the subagents it opened. The weights compare prompts with each other; they are an
approximation of the price tables, not a bill. The history is kept across sessions and projects, in Claude Code's plugin store. Of each prompt's text, only the first 40
characters are stored, whitespace collapsed; those can still hold whatever you typed. `/concordia-tokens clear` deletes it.

**Agents.** Each subagent is a small pixel-art character (12×12, 12 columns by 6 rows on the terminal) at a desk beside its
facts, with the tool of its trade: the planner watches a line chart move on a monitor, the reviewer turns the pages of a
book, the test author has a bubbling test tube, and the main session, which any other agent type also gets, is a
conductor with a baton. A finished agent shows a green check, a failed one a red cross. On the terminal it is drawn in half blocks; in the
desktop app and the other surfaces, as an image that says its role and state. Below 60 usable columns it becomes a
two-character icon. Its state is always written in words too. The characters of the agents at work move, four frames a
second, only while the panel or `/concordia-agents` is on screen; turn that off with the plugin's `animate_sprites` option
(`/config`). Beside the time, the tokens the agent's turns spent so far, like `12k tok`.

**Agent progress.** The panel shows each subagent's status, model, time and tokens. A percentage appears only if the agent writes
one: **the panel never invents progress**, from the status or the elapsed time or anything else. To report progress, have
the agent write this file, and rewrite it after each finished item. A file older than the agent is ignored, as another
run's, and so is any file when the panel did not see the agent start:

```text
~/.claude/concordia/agent-progress/<slug>.json
{ "done": 34, "total": 89, "step": "S1192" }
```

`<slug>` is the description of the agent's call, without accents, in lowercase, with anything but letters and digits turned
into `-`: "Fix the Sonar findings" becomes `fix-the-sonar-findings.json`. `step` is optional. `feitos` and `etapa` are read
as `done` and `step`. Without a known total, write no file: the agent then shows its status and time, and no number.

## How it works

```text
SessionStart ─▶ one line of context (no skills preloaded)
Prompt       ─▶ a /concordia: command saves the user's request to a file, so briefs point to it
Subagent ends─▶ a reviewer's final answer is saved, so the session never retypes it
Edit / Write ─▶ pre-tool: block edits to committed protected files (e.g. applied migrations),
             │            to a committed concordia.json and to the gate's state
Shell        ─▶ pre-tool: block commands that visibly cite a committed concordia.json or the gate's state
             └▶ post-tool: remember the file (formatting happens once, at the end)
Agent stops  ─▶ stop gate: format edited files → build → test
                  background subagents still running (read from the transcript) → skipped; the stop
                          after the last one reports runs the whole gate
                  red   → errors summarized and sent back to the agent (up to 3 attempts),
                          then released until the tree changes
                  green → done; unchanged trees are never re-verified
                  tests removed or skipped → blocked first; only you can accept it
                  timed out → blocked once, saying nothing was verified; then warns, without re-running
                  build outputs locked by a process → blocked once, not counted as a failure; then warns,
                          and the next stop verifies again
             └▶ cleanup: stop the processes the session's commands left running (none while a background
                          task runs; dev servers and cleanup.keep are kept)
Session ends ─▶ cleanup: the same, plus the fsmonitor daemons the session started in this repository's worktrees
Review       ─▶ review-pack: diff + stats into one file, lenses chosen by rules
                  reviewer subagents read the pack and answer in JSON with confidence scores
                  `reviewer: none` (no risk lens, at most 60 changed lines, one project) skips the subagent
                  review-merge --last: merge the saved answers; dedupe, sort by severity, verdict
                  (invalid answers never approve; a bare {"findings": [...]} is valid)
```

Components:

| Piece | Kind | Role |
| --- | --- | --- |
| `feature`, `fix`, `init`, `issue` | Skills | Orchestration playbooks |
| `planner`, `test-author`, `reviewer` | Subagents | Plan, write failing tests, review one lens |
| `concordia-hook` | Native binary | Hooks, review pack, gate control |
| `hooks/panel` | Mod (TypeScript, run by Claude Code) | The panel, its commands and the status line |

## Configure

`concordia.json` at the repository root (or `.claude/concordia.json`) overrides the preset.
Every field is optional.

```jsonc
{
  "commands": {
    "format": "dotnet format --include {files} --verbosity quiet", // "" disables a step
    "build": "dotnet build App.slnx --nologo -v q -clp:ErrorsOnly",
    "test": "dotnet test App.slnx --nologo -v q --no-build --logger \"console;verbosity=minimal\""
  },
  "watch": ["**/*.cs", "**/*.csproj"],      // changes that require verification
  "protect": ["**/Migrations/**"],          // committed files here cannot be edited
  "lenses": {
    "security": { "paths": ["**/Auth/**"], "signals": ["FromSqlRaw"] }
  },
  "escalation": { "maxDiffLines": 400, "maxProjects": 3 },
  "gate": { "enabled": true, "maxAttempts": 3, "maxOutputLines": 30, "timeoutSeconds": 600 },
  "testGuard": {                            // each list replaces the preset's; [] turns that check off
    "paths": ["**/tests/**/*.cs"],          // the files that are scanned
    "markers": ["[Fact]", "[Theory]"],      // each occurrence counts as one test
    "skips": ["Skip ="]                     // each occurrence counts as one skip
  },
  "cleanup": {                              // leftover processes; see below
    "enabled": true,
    "keep": ["*dotnet* watch*", "*npm* run dev*"], // replaces the default list; [] keeps nothing
    "worktrees": true                       // remove worktrees whose pull request is merged; see below
  }
}
```

Turn the gate off for a moment by starting Claude Code with `CONCORDIA_GATE=off`, or per repository
with `concordia-hook gate off "reason"` (and `gate on` to restore it). `gate off` only works from an
interactive terminal, so the agent cannot run it through its Bash tool. Under mintty (Git Bash on
Windows) stdin is not a console, so use another terminal there.

A `concordia.json` that cannot be parsed blocks the agent once with the error. If the same error is
still there at the next stop, the gate lets it finish and warns that nothing was verified.

A build or test that runs past `timeoutSeconds` blocks the agent once, saying nothing was verified and
which step timed out. At the next stop on the same tree the gate lets it finish, warns you through
`systemMessage`, and does not run the step again. Changing a watched file or committing runs it again.
Timeouts count against `maxAttempts` like failures do, so a tree that keeps changing cannot block forever.

Claude Code kills the Stop hook after the `timeout` in `hooks.json`: 1860 s, which covers format, build
and test at the default 600 s each. If you raise `timeoutSeconds`, keep three times its value below that,
or the hook can be killed before it reports anything.

### What the agent cannot change

The gate's own inputs are protected from the agent's tools. `pre-tool` blocks:

- `Edit`, `Write`, `MultiEdit` and `NotebookEdit` on a committed `concordia.json` or
  `.claude/concordia.json`, and on a new root `concordia.json` that would override a committed
  `.claude/concordia.json`. Files that are not committed stay editable, because `/concordia:init` writes them.
- The same tools on anything under the state directory (`concordia` in the git directory).
- `Bash` and `PowerShell` commands that cite those paths, reading ones included (`cat concordia.json`,
  or the name in a commit message). The `Read` tool is not blocked, so the agent reads them that way.

**This is a brake, not access control.** It stops an agent that reaches for the obvious edit, and tells it
to ask you. The shell check only reads the command's text, so a script, a variable, a glob or a path
built at run time gets past it, and so does a build step the agent wrote. An uncommitted `concordia.json`
is not protected at all. Review changes to these files like any other change.

The gate also keeps the `concordia.json` it found at session start, and that version checks the whole
session, even if the file is edited or committed later. A stop that sees a different file says so, and
the new version applies to a new session, so change the gate's configuration between sessions. This
raises the bar but does not close it: the kept copy is in the state file. A session that started with no
`concordia.json` keeps the preset, so a file `/concordia:init` writes counts from the next session; in a
repository with no recognizable stack there is nothing to keep, and a new file counts at once.
A green result only counts for the config that produced it. `gate status` and `gate accept-test-removal` read the current file, not the kept copy.

### Removed or skipped tests

Removing or skipping a test blocks the agent, and only you can accept it. At each stop the gate
compares the session's starting point (its first HEAD plus the test files already dirty then) with
the tree, committed changes included. It blocks with the list of files when, across all changed test
files, there are fewer test markers or more skip markers. The .NET preset covers xUnit, NUnit and
MSTest in C# and F#, including skips written inside the attribute (`[Test, Ignore("x")]`,
`[TestCase(1, Ignore = "x")]`) and in the test body (`Assert.Skip(`, `Assert.SkipWhen(`,
`Assert.SkipUnless(`, `Assert.Ignore(`, `Assert.Inconclusive(`).

To accept, run `concordia-hook gate accept-test-removal` yourself. Like `gate off`, it needs an
interactive terminal, so the agent cannot run it through its Bash tool. The acceptance covers exactly
the current tree (the session's start plus the content of the changed watched and test files):
committing that tree keeps it, and any other change to those files needs a new acceptance. A change
to a file that is neither watched nor a test file does not.

After `maxAttempts` blocks the session may stop, so it cannot loop forever. That is **not** an
acceptance: every stop warns through `systemMessage` that the test removal is unaccepted, `gate status`
says so too, and the gate blocks again as soon as the tree changes. Restoring the tests clears all of it.

Each session keeps its own record, because each one measures from its own start. A session that began
after the removal sees no loss, and its clean stop leaves the other session's acceptance or warning alone.
An acceptance covers the sessions blocked so far; another session that started before the removal and
stops later is blocked in its turn, and needs its own.

This is a text check that counts substrings. It does not read test code, and it can be evaded:

- **It compares totals, on purpose.** That is what lets a test move or a file be renamed without
  blocking, but it also means a deleted test plus an unrelated new one does not block, and removing a
  skip in one place hides adding one in another.
- **It misses:** emptying a test body or weakening its assertions, `/* */` and `#if` around a test (only
  `//` lines are ignored), a skip through a custom attribute, a skip that returns early or uses
  `Assume.That(`, an attribute split over several lines so that its text no longer matches,
  `[MemberData]` rows, excluding tests in the test command or the project file, and files outside `paths`.
- **The agent can reach its own inputs:** `concordia.json` is in the working tree, and the gate's
  state, with its kept copy of that file, is in the git directory. The brake described in [What the agent cannot change](#what-the-agent-cannot-change)
  stops the obvious edits; an agent determined to do it can still get past it. The terminal check only tests
  that stdin is a console, so on Windows an agent can also get past it, and past `gate off`, by opening a
  new console window (`Start-Process` does it).
- **It does not run** when the gate is off, or in a repository with neither a build nor a test command.

It also blocks when nothing is wrong, and you accept those cases the same way: `Skip =` or `Ignore =` in
ordinary code such as a paging object under `tests/`, a test file with markers moved outside `paths`, and tests that
disappear because the session merged or pulled a change that removed them. A deleted file under `paths`
with no markers, such as a test helper, does not block.

### Leftover processes

Claude Code does not make sure that what a command starts ends with it. A build leaves MSBuild nodes, a killed test run
leaves its test host, `git` leaves an fsmonitor daemon per worktree (it survives `git worktree remove`), and a hung
command can run for hours. Concordia stops what the session left behind, and nothing else:

- **What counts as the session's.** At session start Concordia writes `CONCORDIA_SESSION=<session id>` to the file
  Claude Code sources before every Bash command, so each command and everything it starts carries it. Claude Code's
  PowerShell tool does not source that file, so on Windows the session is told to begin PowerShell commands that may
  leave processes running with `$env:CONCORDIA_SESSION='<id>';`. A process without the variable is never stopped.
- **How it is read.** Linux reads `/proc/<pid>/environ`, macOS `KERN_PROCARGS2`, Windows the process environment
  block. Only your own processes can be read. On Windows, Git Bash's own tools (`sleep`, `tail`, `timeout`) keep their
  environment where Windows does not show it, so they are not seen; the Windows programs they start (`dotnet`, `git`,
  `node`, `podman`) are.
- **When.** When the agent stops, if no background task is running; if one is, Concordia says so once for that set of
  tasks and stops nothing. When the session ends, whatever is left. A process that still descends from Claude Code (a
  running task, another hook) is Claude Code's, and is left alone.
- **fsmonitor daemons** are stopped through git (`git -C <worktree> fsmonitor--daemon stop`), at the session's end, only
  for this repository's worktrees and only when the daemon is one the session started. Git tells which process serves a
  worktree on Windows only, so on macOS they are left running.
- **Kept.** `cleanup.keep` lists patterns (`*` and `?`, any case) matched against the process name and its whole command
  line; a kept process keeps what it started. The default keeps dev servers and watchers a session starts on purpose:
  `*dotnet* watch*`, `*dotnet* run*`, `*npm* run dev*`, `*npm* start*`, `*pnpm* dev*`, `*yarn* dev*` and `*compose* up*`.
  Your list replaces it, so copy the entries you still want. `"enabled": false` turns the cleanup off.
- **Reported.** A stop that stopped something says what, by name and id. Every cleanup, the session end's included, is
  also written to `cleanup.log` in the state directory (`concordia` in the git directory).

### Finished worktrees

A worktree of the repository is removed only when all of this holds, and the reason for every one kept goes to
`cleanup.log`:

- **Merged.** `gh pr view <branch> --json state,headRefOid` says `MERGED`. Without `gh`, or when it fails or finds
  no pull request, nothing is removed.
- **Nothing new.** The pull request's `headRefOid` is the worktree's HEAD, so no commit came after the merge. (It is
  not an ancestry check: that gives wrong answers with squash merges.)
- **Clean.** `git status --porcelain` is empty.
- **Not in use.** It is not the main worktree, not locked, not the session's current directory, and no running
  process has its current directory inside it (Windows and Linux read it; where it cannot be read, a process whose
  command line names the worktree keeps it too).
- **Branch kept.** Branches are never deleted.

Then Concordia stops the worktree's fsmonitor daemon, runs `git worktree remove` (never `--force`) and
`git worktree prune`. It runs when the session ends and on demand with `concordia-hook cleanup worktrees`, which the
skills can call after a merge; `--dry-run` only reports. `cleanup.enabled: false` or `cleanup.worktrees: false` turns it
off.

## Build from source

Requirements: .NET 10 SDK and the Native AOT toolchain for your OS (clang and zlib on Linux,
Xcode command line tools on macOS, the C++ workload on Windows).

```bash
dotnet test Concordia.slnx
build/publish-local.sh            # or build/publish-local.ps1 on Windows
claude --plugin-dir plugins/concordia
```

CI builds the binary for Linux, macOS and Windows (x64 and arm64) and publishes the installable
plugin to the `dist` branch, which the marketplace points to.

## Benchmark

See [benchmark/README.md](benchmark/README.md).

## License

[MIT](LICENSE)
