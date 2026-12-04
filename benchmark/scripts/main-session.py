#!/usr/bin/env python3
"""Main-session cost analysis of the benchmark runs (L01-L04, H01-H03).

No AI runs: reads the session transcripts Claude Code kept (`<projects>/<dir>/<session>.jsonl`, subagents
under `<session>/subagents/`) and, for the MAIN session only, reports turns, cost split, context size,
phases, tools, repeated reads and failed build/test cycles. Writes `runs.jsonl` and `tables.md`.

    python benchmark/scripts/main-session.py <claude config dir>/projects <out dir> [--progress <file>]

Cost is an estimate: tokens x the list price fitted to Claude Code's own `modelUsage` of the earlier
results (the `--calibrate` table in tables.md compares it with the `cost-state` Claude Code wrote in
each transcript). Reading only; the transcripts are never copied. Paths and user names are not written.
"""
import glob
import json
import os
import re
import statistics as st
import sys
from collections import Counter, defaultdict

# USD per million tokens: input, output, cache read, cache write. Fitted to modelUsage of the earlier runs.
PRICE = {
    "claude-opus-5-5": (5.0, 25.0, 0.257, 4.84),
    "claude-sonnet-5-5": (2.0, 10.0, 0.2, 2.5),
}
DIR_RE = re.compile(r"concordia-bench-(\d{8}-\d{6})-([LH]\d\d)-(baseline|concordia)-(\d)-app$")
FAIL_RE = re.compile(r"Com falha!|Falha!|Failed!|Com falha:\s+[1-9]|Failed:\s+[1-9]|error (CS|MSB|NU)\d+|Build FAILED|Compila..o com falha", re.I)
PHASES = ["triage", "briefing", "wait/poll", "implement", "build/test", "review", "fix after review", "final report"]


def price(model, u):
    p = PRICE.get(model, PRICE["claude-opus-5-5"])
    return (u[0] * p[0] + u[1] * p[1] + u[2] * p[2] + u[3] * p[3]) / 1e6


def split_cost(model, u):
    p = PRICE.get(model, PRICE["claude-opus-5-5"])
    return {"input": u[0] * p[0] / 1e6, "output": u[1] * p[1] / 1e6, "cache read": u[2] * p[2] / 1e6, "cache write": u[3] * p[3] / 1e6}


def result_text(c):
    if isinstance(c, str):
        return c
    return "".join(b.get("text", "") for b in c if isinstance(b, dict))


def parse_main(path):
    """Turns of one session file: one per assistant message id (the last line's usage wins)."""
    turns, order, byid = [], [], {}
    uses, results, trigger = {}, {}, None
    cost_state = None
    for line in open(path, encoding="utf8"):
        try:
            j = json.loads(line)
        except ValueError:
            continue
        t = j.get("type")
        ts = j.get("timestamp")
        if t == "assistant" and not j.get("isSidechain"):
            m = j["message"]
            mid = m["id"]
            if mid not in byid:
                byid[mid] = {"id": mid, "ts": ts, "model": m.get("model"), "tools": [], "text": 0, "say": "", "trigger": trigger, "usage": None}
                order.append(mid)
                trigger = None
            tr = byid[mid]
            tr["end"] = ts
            u = m["usage"]
            tr["usage"] = (u.get("input_tokens", 0), u.get("output_tokens", 0), u.get("cache_read_input_tokens", 0), u.get("cache_creation_input_tokens", 0))
            for b in m["content"]:
                if b["type"] == "tool_use" and b["id"] not in uses:
                    uses[b["id"]] = (mid, b["name"], b["input"])
                    tr["tools"].append(b["id"])
                elif b["type"] == "text":
                    tr["text"] = max(tr["text"], len(b["text"]))
                    tr["say"] = b["text"][:200]
        elif t == "user" and not j.get("isSidechain"):
            c = j["message"]["content"]
            if isinstance(c, str):
                if "<task-notification>" in c:
                    trigger = "notification"
                continue
            for b in c:
                if b.get("type") == "tool_result":
                    txt = result_text(b.get("content", ""))
                    results[b["tool_use_id"]] = (len(txt.encode("utf8")), bool(b.get("is_error")), txt)
                elif b.get("type") == "text" and "<task-notification>" in b.get("text", ""):
                    trigger = "notification"
        elif t == "cost-state":
            cost_state = j.get("totalCostUSD")
    turns = [byid[i] for i in order]
    return turns, uses, results, cost_state


def tdiff(a, b):
    from datetime import datetime
    f = lambda s: datetime.fromisoformat(s.replace("Z", "+00:00"))
    return (f(b) - f(a)).total_seconds()


def cmd_of(inp):
    return inp.get("command", "") if isinstance(inp, dict) else ""


def classify(turns, uses, results):
    """Phase per turn. A heuristic on tool names and commands, not a label Claude Code wrote."""
    labels = []
    seen_agent = seen_brief = False
    review_merged = False
    n = len(turns)
    for k, tr in enumerate(turns):
        tl = [uses[i] for i in tr["tools"]]
        names = [x[1] for x in tl]
        cmds = " ".join(cmd_of(x[2]) for x in tl if x[1] == "Bash")
        agent_types = [x[2].get("subagent_type", "") for x in tl if x[1] == "Agent"]
        if k == n - 1 and not tl:
            lab = "final report"
        elif "concordia:reviewer" in agent_types or re.search(r"review-pack|review-merge|review\.json", cmds) or "SendMessage" in names or any("SendMessage" in json.dumps(x[2]) for x in tl if x[1] == "ToolSearch"):
            lab = "review"
            if "review-merge" in cmds:
                review_merged = True
        elif re.search(r"agent-progress|sleep |TaskOutput|subagents/|echo waiting|^\s*true\s*$", cmds) or (names and set(names) <= {"Monitor", "ToolSearch"}) or (not tl and tr["trigger"] == "notification") or (not tl and seen_agent):
            lab = "wait/poll"
        elif "Agent" in names:
            lab = "briefing"
            seen_agent = True
        elif not seen_agent and not seen_brief and (re.search(r"request\.md|scratch", cmds) and re.search(r"cat\s*>|tee ", cmds)):
            lab = "briefing"
            seen_brief = True
        elif re.search(r"dotnet\s+(build|test|run)", cmds) and not {"Edit", "Write"} & set(names):
            lab = "build/test"
        elif {"Edit", "Write", "NotebookEdit"} & set(names) or re.search(r"cat\s*>|python\S*\s+\S*edit|sed -i|<<\s*'?EOF", cmds):
            lab = "implement"
        else:
            lab = "triage" if not (seen_agent or seen_brief) else "implement"
        if review_merged and lab in ("implement", "build/test") and tr is not None:
            lab = "fix after review"
        labels.append(lab)
    return labels


def analyse(dirpath, label):
    files = [f for f in glob.glob(os.path.join(dirpath, "*.jsonl"))]
    if not files:
        return None
    path = max(files, key=os.path.getsize)
    turns, uses, results, cost_state = parse_main(path)
    if not turns:
        return None
    labels = classify(turns, uses, results)
    split = Counter()
    ctxs, per_phase_turns, per_phase_cost = [], Counter(), Counter()
    prev_end = None
    seconds = Counter()
    first_ts = turns[0]["ts"]
    for tr, lab in zip(turns, labels):
        u = tr["usage"]
        for k, v in split_cost(tr["model"], u).items():
            split[k] += v
        tr["cost"] = price(tr["model"], u)
        tr["ctx"] = u[0] + u[2] + u[3]
        ctxs.append(tr["ctx"])
        per_phase_turns[lab] += 1
        per_phase_cost[lab] += tr["cost"]
        if prev_end:
            seconds[lab] += max(0.0, tdiff(prev_end, tr["end"]))
        prev_end = tr["end"]
    tools = defaultdict(lambda: [0, 0])
    reads = Counter()
    bash_cat = Counter()
    dotnet_calls = dotnet_fail = 0
    mutation = nuget = review_rejected = reviewer_calls = 0
    cat_bases = set()
    read_after_cat = 0
    for uid, (mid, name, inp) in uses.items():
        r = results.get(uid)
        tools[name][0] += 1
        tools[name][1] += r[0] if r else 0
        if name == "Agent" and inp.get("subagent_type") == "concordia:reviewer":
            reviewer_calls += 1
        if name == "Read":
            reads[inp.get("file_path", "")] += 1
            if re.split(r"[\\/]", inp.get("file_path", ""))[-1] in cat_bases:
                read_after_cat += 1
        if name == "Bash":
            c = cmd_of(inp)
            for fn in re.findall(r"[\w.-]+\.(?:cs|csproj|json)\b", c):
                cat_bases.add(fn)
            if "api.nuget.org" in c:
                nuget += 1
            if "review-merge" in c and r and re.search(r"INVALID|lens is missing|incomplete", r[2]):
                review_rejected += 1
            for m in re.finditer(r"\bcat\s+([^\s|;&<>]+)", c):
                if "scratch" not in m.group(1) and m.group(1) != ">":
                    bash_cat[m.group(1)] += 1
            if re.search(r"dotnet\s+(build|test)", c):
                dotnet_calls += 1
                if r and (r[1] or FAIL_RE.search(r[2])):
                    dotnet_fail += 1
            if re.search(r"git stash|stash push", c, re.I):
                mutation += 1
    rep_reads = sum(v - 1 for v in reads.values() if v > 1)
    rep_files = sum(1 for v in reads.values() if v > 1)
    tot = sum(split.values())
    return {
        "run": label,
        "turns": len(turns),
        "model": turns[0]["model"],
        "cost": round(tot, 4),
        "costSplit": {k: round(v, 4) for k, v in split.items()},
        "tokens": {"input": sum(t["usage"][0] for t in turns), "output": sum(t["usage"][1] for t in turns),
                   "cacheRead": sum(t["usage"][2] for t in turns), "cacheWrite": sum(t["usage"][3] for t in turns)},
        "ctxFirst": ctxs[0], "ctxMedian": int(st.median(ctxs)), "ctxMax": max(ctxs),
        "firstTurnCacheWrite": turns[0]["usage"][3],
        "phaseTurns": dict(per_phase_turns), "phaseCost": {k: round(v, 4) for k, v in per_phase_cost.items()},
        "phaseSeconds": {k: round(v) for k, v in seconds.items()},
        "wallSeconds": round(tdiff(first_ts, turns[-1]["end"])),
        "notificationTurns": sum(1 for t in turns if t["trigger"] == "notification"),
        "tools": {k: {"calls": v[0], "bytes": v[1]} for k, v in tools.items()},
        "repeatedReads": rep_reads, "repeatedReadFiles": rep_files, "repeatedCat": sum(v - 1 for v in bash_cat.values() if v > 1),
        "dotnetCalls": dotnet_calls, "dotnetFailed": dotnet_fail, "stashChecks": mutation, "nugetLookups": nuget, "reviewMergeRejected": review_rejected, "reviewerCalls": reviewer_calls, "readAfterCat": read_after_cat,
        "thinTurns": sum(1 for t in turns if t["usage"][1] < 500 and not {uses[i][1] for i in t["tools"]} & {"Edit", "Write"}),
        "thinTurnCost": round(sum(t["cost"] for t in turns if t["usage"][1] < 500 and not {uses[i][1] for i in t["tools"]} & {"Edit", "Write"}), 4),
        "reviewerResultBytes": sum(results[i][0] for i in uses if uses[i][1] == "Agent" and i in results and uses[i][2].get("subagent_type") == "concordia:reviewer"),
        "briefOutputTokens": sum(t["usage"][1] for t, lab in zip(turns, labels) if lab == "briefing"),
        "costState": cost_state,
        "turnCosts": [round(t["cost"], 4) for t in turns], "turnCtx": ctxs, "labels": labels,
        "outputByTurn": [t["usage"][1] for t in turns],
    }


def estimate_all(dirpath):
    """Whole-session estimate (main + subagents) to compare with the transcript's cost-state."""
    total = 0.0
    for f in glob.glob(os.path.join(dirpath, "**", "*.jsonl"), recursive=True):
        byid = {}
        for line in open(f, encoding="utf8"):
            try:
                j = json.loads(line)
            except ValueError:
                continue
            if j.get("type") == "assistant":
                m = j["message"]
                u = m["usage"]
                byid[m["id"]] = (m.get("model"), (u.get("input_tokens", 0), u.get("output_tokens", 0), u.get("cache_read_input_tokens", 0), u.get("cache_creation_input_tokens", 0)))
        total += sum(price(a, b) for a, b in byid.values())
    return total


def med(xs):
    xs = list(xs)
    return st.median(xs) if xs else 0


def mean(xs):
    xs = list(xs)
    return sum(xs) / len(xs) if xs else 0


def sub_cost(r):
    return (r["costState"] or r["wholeEstimate"]) - r["cost"]


def md_table(head, rows):
    return ["| " + " | ".join(head) + " |", "| " + " | ".join("---" for _ in head) + " |"] + ["| " + " | ".join(str(c) for c in r) + " |" for r in rows]


def build_tables(runs):
    """The primary set: every baseline run plus the concordia runs of the newest batch."""
    newest = max(r["batch"] for r in runs if r["variant"] == "concordia")
    prim = [r for r in runs if r["variant"] == "baseline" or r["batch"] == newest]
    nc = sum(1 for r in prim if r["variant"] == "concordia")
    nb = sum(1 for r in prim if r["variant"] == "baseline")
    out = [f"Primary set: {nc} concordia runs (batch {newest}) and {nb} baseline runs. All batches: {len(runs)} runs.", ""]

    out += ["## Per run (main session only)", ""]
    rows = []
    for r in sorted(prim, key=lambda r: (r["task"], r["variant"], r["n"])):
        c = r["costSplit"]
        rows.append([r["task"], r["variant"], r["n"], r["turns"], f"${r['cost']:.2f}", f"${c['cache read']:.2f}", f"${c['cache write']:.2f}", f"${c['input']:.3f}", f"${c['output']:.2f}",
                     f"{r['ctxFirst'] // 1000}k/{r['ctxMedian'] // 1000}k/{r['ctxMax'] // 1000}k", f"{r['dotnetCalls']}/{r['dotnetFailed']}", r["thinTurns"],
                     f"${sub_cost(r):.2f}" if r["variant"] == "concordia" else "-"])
    out += md_table(["Task", "Variant", "Run", "Turns", "Main cost", "Cache read", "Cache write", "Input", "Output", "Ctx first/median/max", "dotnet calls/failed", "Thin turns", "Subagents"], rows) + [""]

    out += ["## Medians", ""]
    rows = []
    for t in ["L01", "L02", "L03", "L04", "H01", "H02", "H03", "all"]:
        for v in ["baseline", "concordia"]:
            g = [r for r in prim if r["variant"] == v and (t == "all" or r["task"] == t)]
            c = lambda k: med(r["costSplit"][k] for r in g)
            rows.append([t, v, len(g), f"{med(r['turns'] for r in g):.0f}", f"${med(r['cost'] for r in g):.2f}", f"${c('cache read'):.2f}", f"${c('cache write'):.2f}", f"${c('output'):.2f}",
                         f"{med(r['ctxFirst'] for r in g) // 1000}k", f"{med(r['ctxMedian'] for r in g) // 1000}k", f"{med(r['ctxMax'] for r in g) // 1000}k",
                         f"${med(sub_cost(r) for r in g):.2f}" if v == "concordia" else "-",
                         f"${med((r['costState'] or r['wholeEstimate']) for r in g):.2f}"])
    out += md_table(["Task", "Variant", "Runs", "Turns", "Main cost", "Cache read", "Cache write", "Output", "Ctx first", "Ctx median", "Ctx max", "Subagents", "Whole run"], rows) + [""]

    out += ["## Mean tokens and phases per run", ""]
    rows = []
    for v in ["baseline", "concordia"]:
        g = [r for r in prim if r["variant"] == v]
        rows.append([v, len(g), f"{mean(r['tokens']['cacheRead'] for r in g) / 1e6:.2f}M", f"{mean(r['tokens']['cacheWrite'] for r in g) / 1e3:.0f}k", f"{mean(r['tokens']['output'] for r in g) / 1e3:.1f}k",
                     f"{mean(r['turns'] for r in g):.1f}", f"${mean(r['cost'] for r in g):.3f}", f"${mean(r['thinTurnCost'] for r in g):.2f} ({mean(r['thinTurns'] for r in g):.1f})",
                     f"{mean(r['dotnetCalls'] for r in g):.1f}/{mean(r['dotnetFailed'] for r in g):.1f}"])
    out += md_table(["Variant", "Runs", "Cache read tokens", "Cache write tokens", "Output tokens", "Turns", "Main cost", "Thin turns $ (n)", "dotnet calls/failed"], rows) + [""]
    rows = []
    for ph in PHASES:
        row = [ph]
        for v in ["baseline", "concordia"]:
            g = [r for r in prim if r["variant"] == v]
            row += [f"{mean(r['phaseTurns'].get(ph, 0) for r in g):.1f}", f"${mean(r['phaseCost'].get(ph, 0) for r in g):.3f}", f"{mean(r['phaseSeconds'].get(ph, 0) for r in g):.0f}s"]
        rows.append(row)
    out += ["Phase per turn is a heuristic on tool names and commands. For baseline, `triage` is the exploration before the first edit. Mean over runs.", ""]
    out += md_table(["Phase", "Base turns", "Base $", "Base time", "Concordia turns", "Concordia $", "Concordia time"], rows) + [""]

    out += ["## Tool calls and bytes returned (mean per run)", ""]
    rows = []
    for k in sorted({k for r in prim for k in r["tools"]}):
        row = [k]
        for v in ["baseline", "concordia"]:
            g = [r for r in prim if r["variant"] == v]
            row += [f"{mean(r['tools'].get(k, {'calls': 0})['calls'] for r in g):.1f}", f"{mean(r['tools'].get(k, {'bytes': 0})['bytes'] for r in g):.0f}"]
        rows.append(row)
    out += md_table(["Tool", "Base calls", "Base bytes", "Concordia calls", "Concordia bytes"], rows) + [""]

    out += ["## Review handling in concordia runs", ""]
    c = [r for r in prim if r["variant"] == "concordia"]
    rej = [r for r in c if r["reviewMergeRejected"]]
    ok = [r for r in c if not r["reviewMergeRejected"]]
    out += md_table(["Group", "Runs", "Review phase $", "Fix phase $", "Turns", "Main cost", "Subagents"],
                    [[n, len(g), f"${mean(r['phaseCost'].get('review', 0) for r in g):.3f}", f"${mean(r['phaseCost'].get('fix after review', 0) for r in g):.3f}", f"{mean(r['turns'] for r in g):.1f}",
                      f"${mean(r['cost'] for r in g):.2f}", f"${mean(sub_cost(r) for r in g):.2f}"] for n, g in (("merge rejected the reviewer answer", rej), ("accepted first time", ok)) if g]) + [""]
    base = [r for r in prim if r["variant"] == "baseline"]
    out += [f"Read of a file already printed by a shell command: {mean(r['readAfterCat'] for r in c):.2f} per concordia run, {mean(r['readAfterCat'] for r in base):.2f} per baseline run. "
            f"Red check by `git stash`: {sum(r['stashChecks'] for r in c)} of {len(c)} concordia runs. NuGet version lookups: {mean(r['nugetLookups'] for r in c):.2f} per concordia run, {mean(r['nugetLookups'] for r in base):.2f} per baseline run.", ""]

    out += ["## By batch (all batches, medians)", ""]
    rows = []
    groups = defaultdict(list)
    for r in runs:
        groups[(r["batch"], r["variant"])].append(r)
    for (b, v), g in sorted(groups.items()):
        rows.append([b, v, len(g), f"{med(r['turns'] for r in g):.1f}", f"${med(r['cost'] for r in g):.2f}", f"${med((r['costState'] or r['wholeEstimate']) for r in g):.2f}", f"${med(sub_cost(r) for r in g):.2f}"])
    out += md_table(["Batch", "Variant", "Runs", "Turns", "Main cost", "Whole run", "Subagents"], rows) + [""]
    return out


def main():
    args = sys.argv[1:]
    progress = None
    if "--progress" in args:
        i = args.index("--progress")
        progress = args[i + 1]
        del args[i:i + 2]
    projects, outdir = args[0], args[1]
    os.makedirs(outdir, exist_ok=True)
    dirs = []
    for d in sorted(os.listdir(projects)):
        m = DIR_RE.search(d)
        if m:
            dirs.append((d, m))
    runs = []
    for i, (d, m) in enumerate(dirs):
        a = analyse(os.path.join(projects, d), d)
        if a is None:
            continue
        a.update({"batch": m.group(1), "task": m.group(2), "variant": m.group(3), "n": int(m.group(4))})
        a["wholeEstimate"] = round(estimate_all(os.path.join(projects, d)), 4)
        del a["run"]
        runs.append(a)
        if progress:
            with open(progress, "w") as fh:
                json.dump({"done": i + 1, "total": len(dirs), "step": f"{a['task']} {a['variant']} {a['batch']}-{a['n']}"}, fh)
    with open(os.path.join(outdir, "runs.jsonl"), "w", encoding="utf8") as fh:
        for r in runs:
            fh.write(json.dumps(r) + "\n")
    lines = ["# Main-session tables (generated)", ""] + build_tables(runs)
    cal = [(r["wholeEstimate"], r["costState"]) for r in runs if r["costState"]]
    if cal:
        errs = [abs(a - b) / b * 100 for a, b in cal if b]
        lines += [f"Calibration: whole-session estimate vs `cost-state`, {len(cal)} runs, median error {med(errs):.1f}%, max {max(errs):.1f}%."]
    with open(os.path.join(outdir, "tables.md"), "w", encoding="utf8") as fh:
        fh.write("\n".join(lines) + "\n")
    print("\n".join(lines))


if __name__ == "__main__":
    main()
