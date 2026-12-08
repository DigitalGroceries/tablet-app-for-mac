# TABLET-APP-CHANGES — every change to the Tablet App for Mac: who, when, why

Team rule 6.10 (Digital Groceries, 8 Dec 2026): "it is important to keep track of all software changes on all projects we do
as a team. Every application we develop needs to have a dedicated "app name-changes.md"".

- This file in the repo is the one the check reads. A copy sits on the team drive (Team/MDs/TABLET-APP-CHANGES.md).
- Rule: every push that changes the app (anything outside site/, docs/, shots/ and the top-level notes) must add at least
  one line here. The signed-check workflow fails the push otherwise, so nobody has to remember.
- Changes before 8 Dec 2026 are in the releases page and the version task lists.

## How to add a line
One row per change, newest at the bottom, times in UTC:

    | 2026-12-08 11:30 | <who> | <version or branch> | what changed | why (owner's words or TASKS #) |

## Changes (newest at the bottom)
| When (UTC) | Who | Version / branch | What changed | Why |
|---|---|---|---|---|
| 2026-12-08 11:16 | Claude (Tablet App chat) | claude/v34 | This file started; signed-check now also fails a push that changes the app without a new line here; temporary disk-image probe workflow (dmg-probe.yml, 4 Dec) removed. | TEAM-RULES 6.10 (8 Dec); probe done, see TASKS #313 |
| 2026-12-08 16:24 | Claude (Tablet App chat) | claude/v34 | strip-ai-signatures.py (added 5 Dec): its patterns and test strings no longer contain a person's name or handle (any name after 'Grok (AI team) for' is matched instead); self-test passes. | Rule 3.11 / owner's-name check; TASKS #316 and #314 |
