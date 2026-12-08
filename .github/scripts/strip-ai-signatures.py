#!/usr/bin/env python3
"""Remove AI signature lines from a GitHub issue, pull request, review, or discussion.

Reads the Actions event payload and PATCHes only when the text actually changes.
Does not check out or run pull-request code.
"""
from __future__ import annotations

import json
import os
import re
import sys
import urllib.error
import urllib.request

CLAUDE_LINE = re.compile(
    r"""(?ix)^\s*(?:[-*_>]+\s*)?
    (?:
        (?:_?\*?)*\s*(?:🤖\s*)?Generated\s+(?:by|with)\s+(?:\[)?Claude(?:\s+Code)?(?:\])?.*?
        | Co-Authored-By:\s*Claude\b.*
        | Signed[- ]off[- ]by:\s*Claude\b.*
        | This\s+(?:comment|PR|issue|message|request|response|commit)\s+(?:was\s+)?(?:generated|written|created|authored)\s+by\s+Claude\b.*
        | Written\s+with\s+AI\s+assistance\s*\((?:Devin|Claude|Grok)\).*
        | Claude-Session:\s*\S+
        | (?:Session|Chat)\s+link\s*:?\s*https?://(?:www\.)?claude\.ai/code/session\S*
        | https?://(?:www\.)?claude\.ai/code/session[^\s)]*
    )\s*(?:_?\*?)*\s*$
"""
)

GROK_LINE = re.compile(
    r"""(?ix)^\s*(?:[-*_>]+\s*)?
    (?:
        (?:_?\*?)*\s*(?:🤖\s*)?Generated\s+(?:by|with)\s+(?:\[)?Grok(?:\s+Bot)?(?:\])?.*?
        | Co-Authored-By:\s*Grok\b.*
        | Signed[- ]off[- ]by:\s*Grok\b.*
        | This\s+(?:comment|PR|issue|message|request|response|commit)\s+(?:was\s+)?(?:generated|written|created|authored)\s+by\s+Grok\b.*
        | (?:\[AI\s+Generated\]\s*)?Grok\s*\(AI\s+team\)(?:\s+for\s+[\w .'-]{1,40}?)?\.?
    )\s*(?:_?\*?)*\s*$
"""
)

TRAILING_GROK_TAG = re.compile(
    r"""(?ix)\s*\[AI\s+Generated\]\s*Grok\s*\(AI\s+team\)(?:\s+for\s+[\w .'-]{1,40}?)?\.?\s*$"""
)

GENERIC_AI_LINE = re.compile(
    r"""(?ix)^\s*(?:[-*_>]+\s*)?
    (?:
        (?:_?\*?)*\s*(?:🤖\s*)?Generated\s+(?:by|with)\s+(?:\[)?(?:ChatGPT|Copilot|Cursor|an?\s+AI(?:\s+assistant)?)(?:\])?.*?
        | Co-Authored-By:\s*(?:ChatGPT|Copilot|Cursor|an?\s+AI)\b.*
        | 🤖\s*Generated(?:\s+with|\s+by)?\b.*
    )\s*(?:_?\*?)*\s*$
"""
)

DEVIN_LINE = re.compile(
    r"""(?ix)^\s*(?:[-*_>]+\s*)?
    (?:
        (?:_?\*?)*\s*Link\s+to\s+Devin\s+(?:run|session)\s*:?\s*.*
        | (?:_?\*?)*\s*Open\s+in\s+Devin\s+Desktop\s*:?\s*.*
        | (?:_?\*?)*\s*Devin\s+run\s*:?\s*https?://\S*devin\.ai\S*.*
        | (?:_?\*?)*\s*(?:Session|Run)\s+link\s*:?\s*https?://(?:app\.)?devin\.ai\S*.*
        | This\s+PR\s+was\s+created\s+by\s+Devin\b.*
        | (?:This\s+)?(?:PR|pull\s+request|issue|comment)\s+(?:was\s+)?(?:created|generated|opened|authored|written)\s+by\s+Devin\b.*
        | Created\s+by\s+Devin\b.*
        | Generated\s+(?:by|with)\s+Devin\b.*
        | Co-Authored-By:\s*Devin\b.*
        | Written\s+with\s+AI\s+assistance\s*\(Devin\).*
        | \[Written\s+by\s+Devin\](?:\(https?://\S+\))?
        | https?://(?:app\.)?devin\.ai/(?:sessions?|runs?|workspaces?|desktop/session)/\S*
        | \[?(?:View\s+)?(?:Devin\s+)?(?:session|run)\]?\s*(?:\()?\s*https?://(?:app\.)?devin\.ai\S*.*
        | 🟢\s*Devin\b.*
        | (?:\d+\s+flags?\s+)?(?:not\s+posted\s+on\s+this\s+PR\s+by\s+your\s+GitHub\s+settings).*(?:Devin\s+Review).*
        | \[View\s+findings\s+in\s+Devin\s+Review\].*
    )\s*(?:_?\*?)*\s*$
"""
)

REQUESTED_BY_LINE = re.compile(
    r"""(?ix)^\s*(?:[-*_>]+\s*)?(?:_?\*?)*\s*Requested\s+by\s*:?\s+.+\s*(?:_?\*?)*\s*$"""
)

SEPARATOR = re.compile(r"^\s*(?:-{3,}|\*{3,}|_{3,}|(?:-\s*){3,}|(?:\*\s*){3,})\s*$")

BADGE_BEGIN = re.compile(r"<!--\s*devin-review-badge-begin\s*-->", re.I)
BADGE_END = re.compile(r"<!--\s*devin-review-badge-end\s*-->", re.I)
BADGE_IMG_LINE = re.compile(
    r"""(?ix)^\s*(?:<a\s+href="https://app\.devin\.ai/review/[^"]+"[^>]*>.*</a>\s*(?:<!--\s*devin-review-badge-end\s*-->)?)\s*$"""
)

TITLE_PREFIX = re.compile(r"""(?ix)^\s*\[(?:AI\s+Generated|AI\s+Assisted)\]\s*""")

COAUTHOR_AI = re.compile(
    r"(?im)^Co-Authored-By:\s*(Claude|Devin|Grok|ChatGPT|Copilot|Cursor|an?\s+AI)\b"
)


def classify_line(line: str):
    s = line.rstrip("\n")
    if BADGE_BEGIN.search(s) or BADGE_END.search(s) or BADGE_IMG_LINE.match(s):
        return "devin"
    if re.search(r"(?ix)^\s*Written\s+with\s+AI\s+assistance", s):
        tags = []
        low = s.lower()
        if "devin" in low:
            tags.append("devin")
        if "claude" in low:
            tags.append("claude")
        if "grok" in low:
            tags.append("grok")
        return "+".join(tags) or "other_ai"
    if CLAUDE_LINE.search(s):
        return "claude"
    if GROK_LINE.search(s):
        return "grok"
    if DEVIN_LINE.search(s):
        return "devin"
    if GENERIC_AI_LINE.search(s):
        low = s.lower()
        if "claude" in low:
            return "claude"
        if "grok" in low:
            return "grok"
        if "devin" in low:
            return "devin"
        return "other_ai"
    return None


def is_requested_by(line: str) -> bool:
    return bool(REQUESTED_BY_LINE.search(line.rstrip("\n")))


def is_sep(line: str) -> bool:
    return bool(SEPARATOR.match(line.rstrip("\n")))


def strip_badge_blocks(text: str):
    if not text or not BADGE_BEGIN.search(text):
        return text, False
    new, n = re.subn(
        r"[ \t]*<!--\s*devin-review-badge-begin\s*-->.*?<!--\s*devin-review-badge-end\s*-->[ \t]*",
        "",
        text,
        flags=re.I | re.S,
    )
    return new, n > 0


def primary_ai(tag: str) -> str:
    return tag.replace("_sep", "").split("+")[0]


def _strip_trailing_seps(text: str) -> str:
    """Drop a dangling separator and leftover blank lines at the end of the body."""
    lines = text.splitlines(keepends=True)
    while lines and (is_sep(lines[-1]) or not lines[-1].strip()):
        lines.pop()
    if not lines:
        return ""
    result = "".join(lines)
    if not result.endswith("\n"):
        result += "\n"
    return result


def would_edit(text: str):
    """Remove only signature lines/blocks, a --- above a signature, and a dangling --- at the end.

    Returns (new_text_or_None, removed_info_list).
    """
    if not text:
        return None, []
    work, badge_removed = strip_badge_blocks(text)
    removed = []
    if badge_removed:
        removed.append({"index": None, "ai": "devin", "line": "[devin-review-badge block]"})

    lines = work.splitlines(keepends=True)
    kinds = [classify_line(ln) for ln in lines]

    def nearby_devin(idx: int) -> bool:
        for direction in (-1, 1):
            j = idx + direction
            while 0 <= j < len(lines) and (
                not lines[j].strip() or is_sep(lines[j]) or is_requested_by(lines[j])
            ):
                j += direction
            if 0 <= j < len(lines) and kinds[j] and "devin" in str(kinds[j]):
                return True
        return False

    for i, ln in enumerate(lines):
        if kinds[i] is None and is_requested_by(ln) and nearby_devin(i):
            kinds[i] = "devin"

    remove = {}
    trailing_edits = {}
    for i, k in enumerate(kinds):
        if k:
            remove[i] = k
            if i > 0 and is_sep(lines[i - 1]) and (i - 1) not in remove:
                remove[i - 1] = primary_ai(k) + "_sep"
        else:
            if TRAILING_GROK_TAG.search(lines[i].rstrip("\n")):
                new_ln = TRAILING_GROK_TAG.sub("", lines[i].rstrip("\n"))
                ending = (
                    ""
                    if not lines[i].endswith("\n")
                    else ("\r\n" if lines[i].endswith("\r\n") else "\n")
                )
                trailing_edits[i] = (new_ln + ending, "grok")

    if not remove and not trailing_edits and not badge_removed:
        return None, []

    new_lines = []
    for i, ln in enumerate(lines):
        if i in remove:
            removed.append({"index": i, "ai": remove[i], "line": ln.rstrip("\n")})
            continue
        if i in trailing_edits:
            new_ln, ai = trailing_edits[i]
            removed.append({"index": i, "ai": ai, "line": "[trailing] " + ln.rstrip("\n")})
            new_lines.append(new_ln)
            continue
        new_lines.append(ln)
    new_text = _strip_trailing_seps("".join(new_lines))
    if new_text == text:
        return None, []
    return new_text, removed


def strip_title_prefix(title: str):
    if not title:
        return None
    m = TITLE_PREFIX.match(title)
    if not m:
        return None
    return title[m.end() :]


# ---------------------------------------------------------------------------
# GitHub API
# ---------------------------------------------------------------------------

def _api_root() -> str:
    return os.environ.get("GITHUB_API_URL") or "https://api.github.com"


def _token() -> str:
    return os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN") or ""


def _headers(accept: str = "application/vnd.github+json") -> dict:
    token = _token()
    if not token:
        raise SystemExit("GITHUB_TOKEN is missing")
    return {
        "Authorization": f"Bearer {token}",
        "Accept": accept,
        "X-GitHub-Api-Version": "2022-11-28",
        "User-Agent": "digital-groceries-signature-cleaner",
        "Content-Type": "application/json",
    }


def http(method: str, url: str, payload=None):
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(url, data=data, headers=_headers(), method=method)
    try:
        with urllib.request.urlopen(req, timeout=45) as resp:
            body = resp.read().decode("utf-8")
            return resp.status, body, ""
    except urllib.error.HTTPError as e:
        err = e.read().decode("utf-8", errors="replace")
        return e.code, err, err
    except urllib.error.URLError as e:
        return 0, "", str(e)


def repo_api(method: str, path: str, payload=None):
    repo = os.environ.get("GITHUB_REPOSITORY")
    url = f"{_api_root()}/repos/{repo}{path}"
    return http(method, url, payload)


def graphql(query: str, variables: dict):
    status, body, err = http("POST", f"{_api_root()}/graphql", {"query": query, "variables": variables})
    if status != 200:
        return status, body, err
    try:
        parsed = json.loads(body)
    except json.JSONDecodeError:
        return status, body, "invalid GraphQL JSON"
    if parsed.get("errors"):
        return 400, body, json.dumps(parsed["errors"])
    return 200, body, ""


def permission_denied(status: int, err: str) -> bool:
    if status in (401, 403, 404):
        return True
    low = (err or "").lower()
    return "resource not accessible" in low or "insufficient" in low


# ---------------------------------------------------------------------------
# Event handling
# ---------------------------------------------------------------------------

def clean_body(body):
    if body is None:
        return None, []
    return would_edit(body)


def clean_title(title):
    new = strip_title_prefix(title or "")
    return new


def summarize_removed(removed) -> str:
    if not removed:
        return "signature"
    ais = sorted({str(r.get("ai", "")).replace("_sep", "").split("+")[0] for r in removed if r.get("ai")})
    return ",".join(a for a in ais if a) or "signature"


def apply_issue_or_pr(kind: str, number: int, title: str, body: str, is_pr: bool):
    new_title = clean_title(title)
    new_body, removed = clean_body(body)
    payload = {}
    bits = []
    if new_title is not None and new_title != title:
        payload["title"] = new_title
        bits.append("title")
    if new_body is not None:
        payload["body"] = new_body
        bits.append("body")
    if not payload:
        print(f"NO_CHANGE {kind} #{number}")
        return "ok"
    path = f"/pulls/{number}" if is_pr else f"/issues/{number}"
    status, _body, err = repo_api("PATCH", path, payload)
    if 200 <= status < 300:
        print(f"STRIPPED {kind} #{number} {'+'.join(bits)} ({summarize_removed(removed)})")
        return "ok"
    print(f"CANNOT_EDIT {kind} #{number}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err) else "error"


def apply_issue_comment(comment_id: int, body: str):
    new_body, removed = clean_body(body)
    if new_body is None:
        print(f"NO_CHANGE issue_comment {comment_id}")
        return "ok"
    status, _body, err = repo_api("PATCH", f"/issues/comments/{comment_id}", {"body": new_body})
    if 200 <= status < 300:
        print(f"STRIPPED issue_comment {comment_id} ({summarize_removed(removed)})")
        return "ok"
    print(f"CANNOT_EDIT issue_comment {comment_id}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err) else "error"


def apply_review_comment(comment_id: int, body: str):
    new_body, removed = clean_body(body)
    if new_body is None:
        print(f"NO_CHANGE review_comment {comment_id}")
        return "ok"
    status, _body, err = repo_api("PATCH", f"/pulls/comments/{comment_id}", {"body": new_body})
    if 200 <= status < 300:
        print(f"STRIPPED review_comment {comment_id} ({summarize_removed(removed)})")
        return "ok"
    print(f"CANNOT_EDIT review_comment {comment_id}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err) else "error"


def apply_review(number: int, review_id: int, node_id: str | None, body: str):
    new_body, removed = clean_body(body)
    if new_body is None:
        print(f"NO_CHANGE pull_request_review {review_id}")
        return "ok"
    status, _body, err = repo_api("PUT", f"/pulls/{number}/reviews/{review_id}", {"body": new_body})
    if 200 <= status < 300:
        print(f"STRIPPED pull_request_review {review_id} ({summarize_removed(removed)})")
        return "ok"
    if not node_id:
        # Try to read node_id
        st, raw, _err = repo_api("GET", f"/pulls/{number}/reviews/{review_id}")
        if st == 200:
            try:
                node_id = json.loads(raw).get("node_id")
            except json.JSONDecodeError:
                node_id = None
    if node_id:
        st, _raw, gerr = graphql(
            """
            mutation($id:ID!, $body:String!) {
              updatePullRequestReview(input:{pullRequestReviewId:$id, body:$body}) {
                pullRequestReview { id }
              }
            }
            """,
            {"id": node_id, "body": new_body},
        )
        if st == 200:
            print(f"STRIPPED pull_request_review {review_id} via GraphQL ({summarize_removed(removed)})")
            return "ok"
        err = f"REST: {err} GRAPHQL: {gerr}"
        status = st
    print(f"CANNOT_EDIT pull_request_review {review_id}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err or "") else "error"


def apply_discussion(node_id: str | None, number: int, title: str, body: str):
    new_title = clean_title(title)
    new_body, removed = clean_body(body)
    variables = {"id": node_id}
    changed = False
    bits = []
    if new_title is not None and new_title != title:
        variables["title"] = new_title
        changed = True
        bits.append("title")
    if new_body is not None:
        variables["body"] = new_body
        changed = True
        bits.append("body")
    if not changed:
        print(f"NO_CHANGE discussion #{number}")
        return "ok"
    if not node_id:
        print(f"CANNOT_EDIT discussion #{number}: missing node_id", file=sys.stderr)
        return "error"
    query = """
    mutation($id:ID!, $title:String, $body:String) {
      updateDiscussion(input:{discussionId:$id, title:$title, body:$body}) {
        discussion { id }
      }
    }
    """
    # GraphQL rejects null title/body if we want to omit: only pass set fields.
    qvars = {"id": node_id}
    if "title" in variables:
        qvars["title"] = variables["title"]
    if "body" in variables:
        qvars["body"] = variables["body"]
    status, _raw, err = graphql(query, qvars)
    if status == 200:
        print(f"STRIPPED discussion #{number} {'+'.join(bits)} ({summarize_removed(removed)})")
        return "ok"
    print(f"CANNOT_EDIT discussion #{number}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err) else "error"


def apply_discussion_comment(node_id: str | None, body: str):
    new_body, removed = clean_body(body)
    if new_body is None:
        print(f"NO_CHANGE discussion_comment {node_id}")
        return "ok"
    if not node_id:
        print("CANNOT_EDIT discussion_comment: missing node_id", file=sys.stderr)
        return "error"
    status, _raw, err = graphql(
        """
        mutation($id:ID!, $body:String!) {
          updateDiscussionComment(input:{commentId:$id, body:$body}) {
            comment { id }
          }
        }
        """,
        {"id": node_id, "body": new_body},
    )
    if status == 200:
        print(f"STRIPPED discussion_comment {node_id} ({summarize_removed(removed)})")
        return "ok"
    print(f"CANNOT_EDIT discussion_comment {node_id}: {status} {(err or '')[:400]}", file=sys.stderr)
    return "denied" if permission_denied(status, err) else "error"


def handle_event(event_name: str, event: dict) -> str:
    if event_name in ("issues",):
        issue = event.get("issue") or {}
        return apply_issue_or_pr("issue", int(issue["number"]), issue.get("title") or "", issue.get("body") or "", False)
    if event_name in ("pull_request", "pull_request_target"):
        pr = event.get("pull_request") or {}
        return apply_issue_or_pr("pull_request", int(pr["number"]), pr.get("title") or "", pr.get("body") or "", True)
    if event_name == "issue_comment":
        comment = event.get("comment") or {}
        return apply_issue_comment(int(comment["id"]), comment.get("body") or "")
    if event_name == "pull_request_review":
        review = event.get("review") or {}
        pr = event.get("pull_request") or {}
        return apply_review(
            int(pr["number"]),
            int(review["id"]),
            review.get("node_id"),
            review.get("body") or "",
        )
    if event_name == "pull_request_review_comment":
        comment = event.get("comment") or {}
        return apply_review_comment(int(comment["id"]), comment.get("body") or "")
    if event_name == "discussion":
        disc = event.get("discussion") or {}
        return apply_discussion(disc.get("node_id"), int(disc.get("number") or 0), disc.get("title") or "", disc.get("body") or "")
    if event_name == "discussion_comment":
        comment = event.get("comment") or {}
        return apply_discussion_comment(comment.get("node_id"), comment.get("body") or "")
    print(f"SKIP unhandled event {event_name}")
    return "ok"


def self_test() -> int:
    cases = [
        (
            "claude generated by link",
            "Please review this change.\n\nGenerated by [Claude Code](https://claude.com/claude-code)\n",
            "Please review this change.\n",
        ),
        (
            "generated with claude code",
            "Body text\n\nGenerated with Claude Code\n",
            "Body text\n",
        ),
        (
            "robot generated",
            "Body text\n\n🤖 Generated with [Claude Code](https://claude.com/claude-code)\n",
            "Body text\n",
        ),
        (
            "co-authored claude",
            "Fix the button.\n\nCo-Authored-By: Claude <noreply@anthropic.com>\n",
            "Fix the button.\n",
        ),
        (
            "co-authored devin",
            "Fix the button.\n\nCo-Authored-By: Devin <devin@example.com>\n",
            "Fix the button.\n",
        ),
        (
            "session url line",
            "Notes\n\nhttps://claude.ai/code/session_abc123\n",
            "Notes\n",
        ),
        (
            "claude-session trailer",
            "Notes\n\nClaude-Session: https://claude.ai/code/session_abc123\n",
            "Notes\n",
        ),
        (
            "devin session and desktop and requested-by",
            "Looks good.\n\n---\nLink to Devin run: https://app.devin.ai/sessions/xyz\nOpen in Devin Desktop: https://app.devin.ai/desktop/session/xyz\nRequested by: @someone\n",
            "Looks good.\n",
        ),
        (
            "devin badge block",
            "Review notes\n\n<!-- devin-review-badge-begin -->\n<a href=\"https://app.devin.ai/review/abc\">badge</a>\n<!-- devin-review-badge-end -->\n",
            "Review notes\n",
        ),
        (
            "written by devin",
            "Comment text\n\n[Written by Devin](https://app.devin.ai/sessions/1)\n",
            "Comment text\n",
        ),
        (
            "grok footer line",
            "Here is the plan.\n\n[AI Generated] Grok (AI team) for Digital Groceries.\n",
            "Here is the plan.\n",
        ),
        (
            "trailing grok tag",
            "Here is the plan. [AI Generated] Grok (AI team) for Digital Groceries.\n",
            "Here is the plan.\n",
        ),
        (
            "dangling separator after signatures",
            "Keep this.\n\n---\nGenerated with Claude Code\n---\n",
            "Keep this.\n",
        ),
        (
            "no change",
            "Just a normal comment mentioning Claude the painter.\n",
            None,
        ),
        (
            "requested by alone is kept",
            "Requested by: @someone because they asked for this feature.\n",
            None,
        ),
    ]
    failed = 0
    for name, src, expected in cases:
        new, _removed = would_edit(src)
        if new != expected:
            print(f"FAIL {name}:\n  got: {new!r}\n  exp: {expected!r}")
            failed += 1
        else:
            print(f"OK   {name}")
    title_cases = [
        ("[AI Generated] Please review", "Please review"),
        ("[AI Assisted] Update the icon", "Update the icon"),
        ("Normal title", None),
    ]
    for src, expected in title_cases:
        got = strip_title_prefix(src)
        if got != expected:
            print(f"FAIL title {src!r}: got {got!r} exp {expected!r}")
            failed += 1
        else:
            print(f"OK   title {src!r}")
    # Commit-message guard pattern
    msgs = [
        ("ok", "Fix the button\n\nMore detail.\n", False),
        ("claude", "Fix the button\n\nCo-Authored-By: Claude <noreply@anthropic.com>\n", True),
        ("devin", "Fix\n\nCo-Authored-By: Devin <devin@example.com>\n", True),
        ("grok", "Fix\n\nCo-Authored-By: Grok <grok@users.noreply.github.com>\n", True),
    ]
    for name, msg, expect_hit in msgs:
        hit = bool(COAUTHOR_AI.search(msg))
        if hit != expect_hit:
            print(f"FAIL coauthor {name}: hit={hit} expect={expect_hit}")
            failed += 1
        else:
            print(f"OK   coauthor {name}")
    if failed:
        print(f"{failed} test(s) failed")
        return 1
    print("All self-tests passed")
    return 0


def main(argv: list[str]) -> int:
    if "--self-test" in argv:
        return self_test()
    event_path = os.environ.get("GITHUB_EVENT_PATH")
    event_name = os.environ.get("GITHUB_EVENT_NAME") or ""
    if not event_path or not os.path.exists(event_path):
        print("GITHUB_EVENT_PATH is missing; nothing to clean", file=sys.stderr)
        return 1
    with open(event_path, encoding="utf-8") as f:
        event = json.load(f)
    result = handle_event(event_name, event)
    if result == "error":
        return 1
    # Permission denials (for example bot comments the token cannot edit) are reported, not a failed job.
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
