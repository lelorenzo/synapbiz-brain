#!/usr/bin/env bash
# Prints SOURCE_SHA=<sha> for the commit pinned in the given SOURCE.lock, or fails.
# The file must hold exactly one 40-character lowercase hex commit id, optionally followed by one newline.
set -euo pipefail
file="${1:?usage: read-source-lock.sh <SOURCE.lock>}"
content="$(cat -- "$file"; printf x)"
content="${content%x}"
content="${content%$'\n'}"
if [[ ! "$content" =~ ^[0-9a-f]{40}$ ]]; then
  echo "SOURCE.lock must hold exactly one 40-character lowercase hex commit id" >&2
  exit 1
fi
printf 'SOURCE_SHA=%s\n' "$content"
