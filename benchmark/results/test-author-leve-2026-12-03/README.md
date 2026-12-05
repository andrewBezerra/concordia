# A leaner test-author, 2026-12-03

Change under test: the `test-author` agent reads the files the brief names plus one existing test file and does not explore, writes the
tests first, then builds and runs only the new tests once (a second run only to fix a typo or a broken fixture), uses parameterized tests for
cases of the same behavior, and adds no worktree or extra "red check". The `feature` skill's brief to it lists the numbered criteria, the test
project and new file name, a pattern test file, the helper file and the production files that hold the contract. Plugin 0.4.2. The agent stays
on Sonnet and keeps its contract (failing tests only, never production code).

```
dotnet run benchmark/runner/run.cs -- --variants concordia --tasks L01,L02,L03,L04 --runs 3 --roles --shared-config --claude-args "--setting-sources project,local"
```

The runner ignores `--out`; its output was moved here. `raw/` (session transcripts) is not committed. The hook binary was a self-contained non-AOT
build of this branch (no AOT toolchain on the machine).

## Diagnosis (before the change)

Source: the 12 L01-L04 runs of `../reviewer-unico-2026-12-03/large` (plugin 0.4.0), per-role usage from `runs.jsonl` and the subagent transcripts.

| Question | Finding (median of 12) |
| --- | --- |
| Model | already Sonnet in all 12, so a model change was not available |
| Time | 154 s (79 to 383 s) |
| Cost (allocated) | 0.229 USD, mean 0.240, range 0.13 to 0.45 |
| Turns / tokens | 6 messages; 152,147 tokens, of which output 12,839 |
| Reads | 4 Read calls, 7.9 KB: the files named in the brief. It did not read the whole test project and did not explore |
| Brief from the main session | 256 to 398 words: numbered criteria, files to read, constraints, answer format. Already adequate |
| Build and test runs | median 2.5 per agent (1 to 8). The two costliest agents (0.45 and 0.35 USD; 280 and 383 s) ran 6 and 8 times, and one built a clean git worktree to confirm the red state |
| Other | a Python script to edit a file, and 4 to 9 Bash calls in the slow runs; the tests were written as separate `[Fact]`s even for same-behavior cases |

What the data supports: exploration is not the cost. The cost is the number of turns (each turn re-reads the conversation as cache read), the
repeated build and test runs, and the volume of test code it writes. So the change targets those, not the reads or the model.

## Pass bar

| Item | Bar | Result | Met |
| --- | --- | --- | --- |
| L01-L04 pass rate | 12/12 | 12/12 | yes |
| Test-author median cost | lower than 0.229 | 0.162 USD (-29%) | yes |
| Test-author median time | lower than 154 s | 119 s (-23%) | yes |
| Median cost of a large task | lower than 1.46 | 1.42 USD (-3%) | yes, but inside the noise (see below) |
| New tests fail before the implementation | yes | 4 of 4 checked (below) | yes, small sample |
| New tests cover the criteria | yes | 3 of 4 checked fully; 1 missed two edge cases | partly |

## Comparison

| Measure | 0.4.0 (reviewer-unico) | After |
| --- | ---: | ---: |
| L01-L04 passes | 12/12 | 12/12 |
| Test-author median cost | 0.229 USD | 0.162 USD |
| Test-author mean cost | 0.240 USD | 0.162 USD |
| Test-author median time | 154 s | 119 s |
| Test-author median tokens | 152,147 | 100,814 |
| Test-author median output tokens | 12,839 | 8,368 |
| Test-author median messages | 6 | 4.5 |
| dotnet test/build runs per test-author (median) | 2.5 (max 8) | 2 (max 2) |
| Test cases written (`[Fact]` + `[InlineData]` rows counted in the Write calls, median per run, approximate) | 46.5 | 35 |
| Large task, median cost | 1.46 USD | 1.42 USD |
| Large task, mean cost | 1.43 USD | 1.47 USD |
| Large task, median tokens | 1,231,678 | 1,427,832 |

## Hand check of the tests

For run 3 of each task (L01, L02, L03, L04) I rebuilt the test-author's files from its transcript (every `Write` and `Edit`) on the unmodified
sample app and ran `dotnet test`. All four compile and fail for the missing behavior: 16 of 18 (L01), 27 of 31 (L02), 39 of 41 (L03) and 43 of 43 (L04)
new cases fail; the ones that pass are guards of behavior that already exists (unknown id is 404, apps do not share data, an unknown vet is 404).
The 9 pre-existing tests pass in all four. I then compared test names with the numbered criteria of each brief:

- L01, L03, L04: every criterion has at least one test, including the traps (exact 24 h boundary, rounding, check order, occurrence number, a
  conflict running across midnight, FIFO with skipping, trimmed names).
- L02: two items of the brief have no test: "outside working hours wins over a conflict (422, not 409)" and availability with hours that are not a
  multiple of 30 minutes. The run still passed the hidden tests.

So the new tests are fewer (median about 35 cases against 46) and tighter, and one of four samples lost two edge cases. The agent also reported less
about why some tests pass ("I didn't check why those 4 pass" in two L02 runs); step 3 of the feature skill (the caller runs the tests) covers it.

## Not verified

- The large-task saving is not shown. The test-author's own saving is about 0.08 USD per run; the cost of a whole run varies more than that
  (main session 0.80 to 1.65 USD; L01 run 1 took 52 turns and 2.09 USD). The median fell 0.04 USD while the mean rose 0.04 USD, tokens rose, and
  n = 12 per side. Read it as "the test-author is cheaper", not "large tasks are cheaper".
- The coverage check is 4 runs of 12, done by the agent that ran the benchmark; the other 8 were not opened, and I did not run the old
  test-author's tests through the same check.
- Fewer test cases is a possible quality cost that the hidden tests (all 12 pass) do not measure: they check the implementation, not the author's tests.
- "Fails for the expected reason" was checked as: compiles, and the failures are assertion failures on missing behavior, by looking at the
  failing names and a few messages, not every message.
- One L01 run (run 2) reported that the API project did not compile (uncommitted changes of the main session at that moment), so its tests were not run.
- 3 runs per task, one model family, one login (the owner's, with the global `CLAUDE.md`).
