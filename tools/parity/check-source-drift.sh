#!/usr/bin/env bash
# Source drift guard: proves every moved file still equals its original in the source repository
# at the pinned commit, except for the files carrying the declared patch, and that the seven data
# files (the brain.rule@1 schema, the conformance suite and five module contracts) are byte-identical.
# Four source projects are mapped: the decision contracts and engine, and the approval-flow (overlay
# workflow) contracts and engine. Their host-coupled folders stay in the source repository.
# Usage: check-source-drift.sh <nuvora-root>
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "usage: check-source-drift.sh <nuvora-root>" >&2
  exit 2
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
nuvora="$1"

# label | source project (in the source repository) | destination (here) | source folder that is not moved
projects=(
  "Contracts|src/Shared/Nuvora.Decisions.Contracts|src/Synapbiz.Brain.Contracts/Decisions|Traces"
  "Engine|src/Shared/Nuvora.Decisions.Engine|src/Synapbiz.Brain.Engine/Decisions|"
  "WorkflowContracts|src/Shared/Nuvora.Workflows.Contracts|src/Synapbiz.Brain.Contracts/Workflows|Events"
  "WorkflowEngine|src/Shared/Nuvora.Workflows.Engine|src/Synapbiz.Brain.Engine/Workflows|"
)

offenders=0
report() { echo "$1"; offenders=$((offenders + 1)); }

# (1) The source repository sits at the pinned commit.
pinned="$(tr -d '[:space:]' < "$here/SOURCE.lock")"
actual="$(git -C "$nuvora" rev-parse HEAD)"
if [[ "$actual" != "$pinned" ]]; then
  report "pin: source HEAD is $actual, SOURCE.lock says $pinned"
fi

# The files carrying the declared patch, in the order expected.patch lists them.
patched=(
  "Contracts:DecisionEngineException.cs"
  "Engine:Facts/CanonicalFacts.cs"
  "Engine:Facts/FactSet.cs"
  "WorkflowEngine:Registry/WorkflowCanonicalRegistry.cs"
  "WorkflowEngine:Validation/BranchRestrictivenessRule.cs"
  "WorkflowEngine:Validation/OverlayDefinitionValidator.cs"
)
is_patched() {
  local entry
  for entry in "${patched[@]}"; do
    [[ "$entry" == "$1:$2" ]] && return 0
  done
  return 1
}

total=0
excluded=0
patched_seen=0

# (2) Every source file exists here and is byte-identical, except the patched ones.
compare_project() {
  local label="$1" src="$2" dst="$3" skip="$4" rel
  if [[ ! -d "$src" ]]; then
    report "source missing: $label ($src)"
    return
  fi
  while IFS= read -r -d '' file; do
    rel="${file#"$src"/}"
    total=$((total + 1))
    if [[ -n "$skip" && "$rel" == "$skip"/* ]]; then
      excluded=$((excluded + 1))
      continue
    fi
    if [[ ! -f "$dst/$rel" ]]; then
      report "missing: $label/$rel"
    elif is_patched "$label" "$rel"; then
      patched_seen=$((patched_seen + 1))
    elif ! cmp -s "$file" "$dst/$rel"; then
      report "differs: $label/$rel"
    fi
  done < <(find "$src" -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -print0 | sort -z)
}

# (3) No extra *.cs here.
check_extra() {
  local label="$1" src="$2" dst="$3" skip="$4" rel
  if [[ ! -d "$dst" ]]; then
    report "missing: $label ($dst)"
    return
  fi
  while IFS= read -r -d '' file; do
    rel="${file#"$dst"/}"
    if [[ ! -f "$src/$rel" ]]; then
      report "extra: $label/$rel"
    elif [[ -n "$skip" && "$rel" == "$skip"/* ]]; then
      report "extra: $label/$rel (excluded in the source mapping)"
    fi
  done < <(find "$dst" -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -print0 | sort -z)
}

for project in "${projects[@]}"; do
  IFS='|' read -r label src dst skip <<< "$project"
  compare_project "$label" "$nuvora/$src" "$repo/$dst" "$skip"
  check_extra "$label" "$nuvora/$src" "$repo/$dst" "$skip"
done
if [[ $patched_seen -ne ${#patched[@]} ]]; then
  report "patch: ${#patched[@]} files are declared patched, $patched_seen were found in the source"
fi

# (4) The declared patch is exactly the committed one.
project_dirs() {
  local project label src dst skip
  for project in "${projects[@]}"; do
    IFS='|' read -r label src dst skip <<< "$project"
    if [[ "$label" == "$1" ]]; then
      echo "$nuvora/$src|$repo/$dst"
      return 0
    fi
  done
  return 1
}
regenerated="$(mktemp)"
trap 'rm -f "$regenerated"' EXIT
for entry in "${patched[@]}"; do
  label="${entry%%:*}"
  rel="${entry#*:}"
  IFS='|' read -r src dst <<< "$(project_dirs "$label")"
  diff -u --label "a/$rel" --label "b/$rel" "$src/$rel" "$dst/$rel" >> "$regenerated" || true
done
if ! cmp -s "$regenerated" "$here/expected.patch"; then
  report "patch: regenerated patch differs from tools/parity/expected.patch"
fi

# (5) The rule schema and the conformance data are byte-identical to the source repository (no patch).
data_files=(
  "src/Platform/Spec/Synapbiz.Spec.Brain/Schemas/brain.rule.v1.json:src/Synapbiz.Brain.Spec/Schemas/brain.rule.v1.json"
  "tests/fixtures/spec/brain/conformance.json:tests/fixtures/spec/brain/conformance.json"
  "tests/fixtures/spec/brain/contracts/contract-accounting.json:tests/fixtures/spec/brain/contracts/contract-accounting.json"
  "tests/fixtures/spec/brain/contracts/contract-inventory.json:tests/fixtures/spec/brain/contracts/contract-inventory.json"
  "tests/fixtures/spec/brain/contracts/contract-procurement.json:tests/fixtures/spec/brain/contracts/contract-procurement.json"
  "tests/fixtures/spec/brain/contracts/contract-sales.json:tests/fixtures/spec/brain/contracts/contract-sales.json"
  "tests/fixtures/spec/brain/contracts/contract-synthetic.json:tests/fixtures/spec/brain/contracts/contract-synthetic.json"
)
data_total=0
for entry in "${data_files[@]}"; do
  from="${entry%%:*}"
  to="${entry##*:}"
  data_total=$((data_total + 1))
  if [[ ! -f "$repo/$to" ]]; then
    report "missing: data $to"
  elif [[ ! -f "$nuvora/$from" ]]; then
    report "source missing: data $from"
  elif ! cmp -s "$nuvora/$from" "$repo/$to"; then
    report "differs: data $to"
  fi
done

if [[ $offenders -ne 0 ]]; then
  echo "source drift: $offenders offender(s)"
  exit 1
fi

echo "source drift: none ($total files, $patched_seen patched, $excluded excluded; $data_total data files)"
