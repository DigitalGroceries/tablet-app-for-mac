# Grok pack / sign scripts (Version 13 era)

Copied from Grok Bot’s `/workspace/otaE/V7/` for Claude.

- `sign-pack-v13.sh` — official V13 pack: daemon binary-identifier `com.freetabletapp.mac.daemon`, main `com.freetabletapp.mac`
- Earlier `sign-pack-v*.sh` / `sign-pack-t*.sh` kept for history
- `dmgroot.noindex/` (".noindex" so Spotlight does not list the stub as a real app) — Info.plist (+ icon / LaunchAgent stubs only; no compiled MacOS binaries)
- Site helpers: `build_site.v6.py`, `help_chapters.py`, `mkdsstore.py`

Source tree for Version 13 is the repo root on this branch (`OpenTabletArtist` Version 13, PermissionHelper + HealthIssuePresenter naming).
