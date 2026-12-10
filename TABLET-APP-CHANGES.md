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
| 2026-12-08 16:27 | Claude (Tablet App chat) | claude/v34 | pack-macos-dmg.sh makes the disk image on the team Mac: empty HFS+ image attached at its own folder, filled with ditto, compressed (UDZO zlib 9); no -srcfolder (the Mac's check sandbox refuses its /Volumes mount). New dmg-check workflow runs it on the Mac with a stand-in app whenever the script changes. | TASKS #313; rule 7.16 |
| 2026-12-08 16:55 | Claude (Tablet App chat) | claude/v34 | All displays with Force Proportions off: fitting the area again (after a re-plug or a long Mac sleep) no longer sets Rotation back to 0; 90°/270° use the whole tablet with the sides swapped. New test ApplyAllDisplays_WithoutProportions_KeepsTheRotation. | GitHub #140 (Pat-wik); reproduced on Digital Groceries' PTK-440 8 Dec (re-plug -> Rotation None; app log: 'All displays: re-fitted ... saved it') |
| 2026-12-08 17:05 | Claude (Tablet App chat) | claude/v34 | Set up my buttons: the whole tablet is drawn (Active area beside the keys); with Rotation 180° the area is on the left and the keys on the right, and a line says why it is drawn turned (keymap.turned, 13 languages, checked by a helper: hi/fr/ru/bg/sw/sv fixed). Test The_whole_tablet_is_drawn_and_turned_with_the_rotation. | Digital Groceries, 8 Dec: "The whole picture should be flipped or rotated when a rotation is chosen. Otherwise the user will get confused." (V34 list #321) |
| 2026-12-08 17:07 | Claude (Tablet App chat) | claude/v34 | Import: the tablet the app comes back on after its restart is read when the import begins, not after the apply (the driver stop had moved the Tablet page to the plugged-in tablet, so build 12 came back on the PTK-440). Test TheRestartComesBackOnTheTabletChosenWhenTheImportBegan. | V33 build 12 finding #316 (Digital Groceries, 4 Dec: "It opened my tablet again"); cause in the 8 Dec diagnostic log |
| 2026-12-08 17:08 | Claude (Tablet App chat) | claude/v34 | pack-macos-linux.sh: CI_CHECKED messages say the build workflow's suites run on the team's Mac (no longer 'All 7 test suites passed on GitHub'). | TASKS #313; rule 7.16 |
| 2026-12-08 20:11 | Claude (Tablet App chat) | claude/v34 | Move pen to scroll (and pen zoom) follow the Mapping page's Rotation: the pen's movement is turned the way the driver turns the cursor, so up on a turned tablet scrolls up (the app writes the rotation into both filters on every send). Tests Scroll_follows_the_Mapping_rotation, Filter_gets_the_Mapping_rotation_and_follows_changes. | User report 9 Dec 2026 (Dropbox, Rotation 270°: "Moving the pen horizontally causes vertical scrolling") |
| 2026-12-08 20:13 | Claude (Tablet App chat) | claude/v34 | Logic Pro list: Undo History is Ctrl+Opt+Cmd+Z (Apple's current key command table, Various windows); Opt+Cmd+Z is now named Toggle Individual Track Zoom. | TASKS #313 (Apple's pages disagreed; the current guide decides) |
| 2026-12-08 20:15 | Claude (Tablet App chat) | claude/v34 | Manual's first line says App version 34 (for the first Version 34 test build). | Release steps 9a |
| 2026-12-08 20:33 | Claude (Tablet App chat) | claude/v34 | Manual: Rotation row says pen scroll/zoom follow it and it survives a re-plug or sleep; Set up my buttons explains the turned drawing at 180°. | Release step: the manual follows each version |
| 2026-12-10 14:29 | Claude (Tablet App chat) | claude/v34 | Move pen to scroll works like a hand tool (and Wacom's Pan/Scroll): with the button held, the page moves only while the pen tip touches; lift the pen to move back and drag again without letting go of the button. Tip text (13 languages) and manual updated. | V34 #329 (owner's build 1 test) |
| 2026-12-10 14:29 | Claude (Tablet App chat) | claude/v34 | Set up my buttons: the no-press message says "Nothing has come through yet. Press the lit key, or choose Skip." (it said "again" before any press). 13 languages. | V34 build 1 test finding |
| 2026-12-10 14:33 | Claude (Tablet App chat) | claude/v34 | Translation check by Grok Bot (Room 14:31): zh-CN pen scroll tip smoother; Hindi says the lit key glows (was a word that can read as burning) in the three Set up my buttons lines. Bulgarian kept formal to match the rest of that window. | Rule 7.7 |
| 2026-12-10 15:59 | Claude (Tablet App chat) | claude/v34 | Ready-made actions: Maya's list now matches only Autodesk Maya (id *autodesk.maya*); the old *maya* also caught unrelated apps (e.g. com.manomaya.fingerworks, found on the team Mac). Real Mac ids for Maya and ArtRage added as sources and tests. | V34 #323 (*word* id check) |
| 2026-12-10 16:42 | Claude (Tablet App chat) | claude/v34 | Set up my buttons: the message under the instruction (no press yet, key already done, one key at a time) is in the app's yellow for attention texts (AttentionTextBrush). | V34 #331 (owner's build 2 test) |
| 2026-12-10 16:56 | Claude (Tablet App chat) | claude/v34 | Manual: picture of Set up my buttons from the owner's last test build (Version 34 build 3); the no-press line now says it shows in yellow and to press the lit key. | Release step 9a |
