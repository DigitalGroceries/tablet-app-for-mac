#!/usr/bin/env python3
"""Self-hosted fence (18 Dec 2026, MAC-RUNNER-SAFETY-2026-12-18.md; Digital Groceries: "decide what to do about it").

The team's Mac runs GitHub jobs (label tabletci). This is a public repo, so a job that sends work to the Mac must never be
startable by someone outside the team. This check fails if any workflow job whose runs-on names self-hosted or tabletci can
be started by an outside event: issues, issue_comment, discussion, discussion_comment, pull_request_target,
pull_request_review(_comment), workflow_run, or pull_request (which includes pull requests from forks), unless that job only
goes to the Mac on our own pushes (github.event_name == 'push' in its if: or runs-on:).
Plain Python, no extra packages (it reads the workflow files line by line). Usage: self-hosted-fence.py [workflows folder]
"""
import os, re, sys

OUTSIDE = {"issues", "issue_comment", "discussion", "discussion_comment", "pull_request_target",
           "pull_request_review", "pull_request_review_comment", "workflow_run", "pull_request"}
MAC = re.compile(r"self-hosted|tabletci", re.I)
PUSH_ONLY = re.compile(r"github\.event_name\s*==\s*'push'")


def strip_comment(line):
    out, q = [], None
    for ch in line:
        if q:
            out.append(ch)
            if ch == q: q = None
        elif ch in "'\"":
            q = ch; out.append(ch)
        elif ch == "#":
            break
        else:
            out.append(ch)
    return "".join(out).rstrip()


def parse(text):
    """-> (triggers, {job: (runs_on, if_text)})"""
    lines = [strip_comment(l) for l in text.splitlines()]
    triggers, jobs, section, job = set(), {}, None, None
    for i, l in enumerate(lines):
        if not l.strip(): continue
        ind = len(l) - len(l.lstrip(" "))
        s = l.strip()
        if ind == 0:
            key, _, rest = s.partition(":")
            key = key.strip().strip("'\"")
            section = "on" if key in ("on", "true") else ("jobs" if key == "jobs" else None)
            if section == "on" and rest.strip():
                v = rest.strip()
                triggers |= {t.strip().strip("'\"") for t in v.strip("[]").split(",") if t.strip()}
            continue
        if section == "on" and ind == 2 and not s.startswith("-"):
            triggers.add(s.split(":")[0].strip().strip("'\""))
        elif section == "on" and ind == 2 and s.startswith("-"):
            triggers.add(s[1:].strip().strip("'\""))
        elif section == "jobs":
            if ind == 2 and s.endswith(":"):
                job = s[:-1].strip(); jobs[job] = ["", ""]
            elif ind == 4 and job and s.startswith("runs-on:"):
                v = s[len("runs-on:"):].strip()
                if not v:   # block list on the next lines
                    j = i + 1
                    while j < len(lines) and (not lines[j].strip() or len(lines[j]) - len(lines[j].lstrip(" ")) > 4):
                        v += " " + lines[j].strip(); j += 1
                jobs[job][0] = v
            elif ind == 4 and job and s.startswith("if:"):
                jobs[job][1] = s[3:].strip()
    return triggers, {k: tuple(v) for k, v in jobs.items()}


def check(folder):
    problems = []
    for name in sorted(os.listdir(folder)):
        if not name.endswith((".yml", ".yaml")): continue
        triggers, jobs = parse(open(os.path.join(folder, name), encoding="utf-8").read())
        for job, (runs_on, cond) in jobs.items():
            if not MAC.search(runs_on): continue
            outside = sorted(triggers & OUTSIDE)
            if outside and not PUSH_ONLY.search(runs_on + " " + cond):
                problems.append(f"{name}: job '{job}' runs on the team's Mac ({runs_on}) and outsiders can start it ({', '.join(outside)}). "
                                f"Use runs-on: ubuntu-latest, or send it to the Mac only when github.event_name == 'push'.")
    return problems


if __name__ == "__main__":
    folder = sys.argv[1] if len(sys.argv) > 1 else ".github/workflows"
    problems = check(folder)
    for p in problems: print(f"::error::{p}")
    if not problems: print("Self-hosted fence: no job on the team's Mac can be started by an outside event.")
    sys.exit(1 if problems else 0)
