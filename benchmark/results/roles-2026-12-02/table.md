# Tokens and cost per role (concordia variant, L01 and L02)

See `README.md` for the command. Tokens are input + output + cache read + cache write. n = 3 per task, so medians are indicative.

## How the numbers were obtained

- **Source.** `--output-format stream-json --verbose` does not stream subagent messages, and the streamed output counts of the main session are placeholders. Per-role usage therefore comes from the session transcripts Claude Code writes (main session plus one file per subagent, typed by its `.meta.json`), one usage record per message id, last line wins. The stream supplies the `result` line (`modelUsage`, cumulative over the session) that every sum is checked against.
- **Cost per role is an allocation, not a measurement.** Claude Code reports cost per model. Each model's cost is split between roles by price-weighted tokens (input 1, output 5, cache read 0.1, cache write 1.25 or 2 for the 1 h cache), so role costs add up to the reported cost.
- **Planner and reviewer ran on Opus, test-author on Sonnet** (from the transcripts); the main session ran on Opus.

## Check: role sums against `modelUsage`

Total tokens: 5 of 6 runs are within 0.2% of `modelUsage` (4 of them exact in every component); L02 run 1 is 3.14% under, above the 2% limit. Per component, two runs exceed 2%: L01 run 1 on output (2,623 tokens missing, 6.4%) and L02 run 1 on output (1,754, 4.0%) and cache read (46,155, 3.7%). I did not find the cause: some messages that `modelUsage` counts are not in the transcripts. The gap always has `modelUsage` larger, never smaller, so the roles are a slight undercount in those two runs. The medians below are barely affected (the other four runs are exact).

## Medians per task

Medians over runs. A run's role is `main` (the session itself), one of the three Concordia subagents, or `other` (any other subagent type). Cost per role is an allocation of each model's reported cost by price-weighted tokens, not a measurement. Share is the median of each run's share of that run's total tokens.

## L01, concordia (3 runs, median total 1,736,086 tokens, median cost $2.25, worst role-sum gap 6.36%)

| Role | Median tokens | Share | Input | Output | Cache read | Cache write | Median cost (USD) | Runs present |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| main | 1,267,371 | 73% | 44 | 20,747 | 1,181,307 | 65,273 | 1.27 | 3/3 |
| concordia:planner | 57,457 | 3% | 6 | 4,049 | 31,864 | 19,937 | 0.18 | 3/3 |
| concordia:test-author | 105,375 | 6% | 10 | 6,616 | 75,352 | 23,800 | 0.14 | 3/3 |
| concordia:reviewer | 303,260 | 17% | 26 | 7,786 | 195,016 | 100,904 | 0.66 | 3/3 |
| other | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0/3 |

Top tools by result bytes (mean per run; calls in parentheses):

- main: Bash 34.4 KB (17.3), Agent 11.0 KB (6.7), Write 0.3 KB (1.7)
- concordia:planner: Bash 15.6 KB (1.7)
- concordia:test-author: Read 7.2 KB (3), Bash 2.4 KB (3), Write 0.4 KB (2)
- concordia:reviewer: Read 139.4 KB (8), Bash 11.2 KB (1.3), Grep 1.7 KB (2)
- other: no tool calls

## L02, concordia (3 runs, median total 1,958,295 tokens, median cost $2.42, worst role-sum gap 4.00%)

| Role | Median tokens | Share | Input | Output | Cache read | Cache write | Median cost (USD) | Runs present |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| main | 1,326,634 | 68% | 42 | 20,815 | 1,230,966 | 67,267 | 1.23 | 3/3 |
| concordia:planner | 37,924 | 2% | 4 | 4,877 | 15,805 | 16,808 | 0.16 | 3/3 |
| concordia:test-author | 195,643 | 10% | 14 | 13,942 | 143,921 | 33,994 | 0.26 | 3/3 |
| concordia:reviewer | 382,554 | 19% | 26 | 7,395 | 250,528 | 120,695 | 0.76 | 3/3 |
| other | 0 | 0% | 0 | 0 | 0 | 0 | 0.00 | 0/3 |

Top tools by result bytes (mean per run; calls in parentheses):

- main: Bash 32.4 KB (13.3), Agent 10.6 KB (6), Write 0.8 KB (3.3)
- concordia:planner: Bash 13.1 KB (1.3)
- concordia:test-author: Read 7.3 KB (3.7), Bash 5.7 KB (3.3), Write 0.9 KB (3.7)
- concordia:reviewer: Read 172.0 KB (5.7), Bash 4.6 KB (1.3), Grep 3.4 KB (2.7)
- other: no tool calls


## The three biggest consumers

1. **The main session, 68-73% of tokens and about half of the cost (about $1.25 of $2.25-2.42).** It is almost all cache read (about 1.2M tokens) over only 17-30 messages per run: each turn re-reads a context of about 60k tokens (average cache read + write per main message, 56-65k in the six runs). [Probable] Hypothesis: the fixed prefix (system prompt, global CLAUDE.md, the Concordia skill and agent text) plus the subagent hand-backs and Bash output pile up in the main context, and every turn pays for all of it again; background subagents also wake the main session in extra turns (5 `result` segments in 5 of 6 streams). Not tested: no run with a smaller prefix or without waking turns.
2. **The reviewers, 17-19% of tokens but 28-31% of the cost ($0.66-0.76), 4 agents per run (6 in L01 run 3).** On Opus, and each one starts a fresh context (cache write 100k-157k per run). Their results are dominated by file reads: Read returns 139-172 KB per run, against 1-3 KB of Grep and 5-11 KB of Bash. [Probable] Hypothesis: each lens re-reads the same changed files in its own context, so the same bytes are paid for up to 4 times, at Opus prices.
3. **The test-author, 6-10% of tokens ($0.14-0.26), on Sonnet.** Small context but the most output (6.6k on L01, 13.9k on L02): it writes the failing tests. [Guess] Hypothesis: output is the price of the tests themselves, and L02 (security-sensitive, more cases) needs about twice as many; little to save without writing fewer tests. The planner (2-3%, $0.16-0.18, Opus) is smaller than the test-author in tokens but costs more per token, because it runs on Opus.

Answer to "do file reads dominate": inside the subagents yes for the reviewers (Read is 92-95% of their result bytes), no for the main session, whose tool results are small (Bash 32-34 KB, Agent hand-backs 11 KB per run); the main session's weight is its context re-read each turn, not what the tools return.

## Not verified

- Role cost is an allocation by price weights, not Claude Code's own per-agent cost.
- The cause of the transcript gap in two runs.
- Hypotheses 1-3 are not tested by any ablation; they come from the numbers above.
- Reviewer and planner model (Opus) and test-author model (Sonnet) read from run 1's transcripts only.
