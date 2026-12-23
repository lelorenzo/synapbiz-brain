#!/usr/bin/env bash
# Tests for read-source-lock.sh. Run: bash tools/parity/read-source-lock.test.sh
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
sha=054828b115de569b98b220f10b83c4b35f83a9ea
fails=0
expect() { # expect <ok|fail> <name> <content printf format>
  printf "$3" > "$tmp/lock"
  out="$(bash "$here/read-source-lock.sh" "$tmp/lock" 2>/dev/null)"; rc=$?
  if [[ "$1" == ok && ( $rc -ne 0 || "$out" != "SOURCE_SHA=$sha" ) ]] || [[ "$1" == fail && $rc -eq 0 ]]; then
    echo "FAIL: $2 (rc=$rc, out=$out)"; fails=$((fails+1))
  else
    echo "ok: $2"
  fi
}
expect ok   "sha with newline"        "$sha\n"
expect ok   "sha without newline"     "$sha"
expect fail "second line injected"    "$sha\nNUVORA_ROOT=/tmp\n"
expect fail "branch name"             "main\n"
expect fail "short sha"               "${sha:0:12}\n"
expect fail "uppercase"               "${sha^^}\n"
expect fail "leading space"           " $sha\n"
expect fail "trailing blank line"     "$sha\n\n"
expect fail "carriage return"         "$sha\r\n"
expect fail "empty"                   ""
exit $fails
