#!/usr/bin/env bash
# Fails if index.html contains any phrase listed in forbidden-phrases.txt.
# Usage: check.sh [site-folder]   (default: the folder above .site-guard)
set -u
here="$(cd "$(dirname "$0")" && pwd)"
site="${1:-$here/..}"
list="$here/forbidden-phrases.txt"
page="$site/index.html"
[ -f "$page" ] || { echo "ERROR: $page not found"; exit 2; }
bad=0
while IFS= read -r phrase || [ -n "$phrase" ]; do
  [ -z "$phrase" ] && continue
  if grep -qF -- "$phrase" "$page"; then
    echo "::error file=index.html::STOPPED: the old wording \"$phrase\" is back on the main page (index.html). The website was NOT updated. Remove that wording from index.html and push again."
    echo "STOPPED: the old wording \"$phrase\" is back on the main page. The website was NOT updated."
    bad=1
  fi
done < "$list"
[ "$bad" -eq 0 ] && echo "OK: no forbidden wording found in index.html."
exit "$bad"
