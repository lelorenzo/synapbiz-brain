# B1: the ERP adopts the library (0.9.0)

Status: implemented on `claude/erp-adoption-0.9.0`. Owner request of 2026-12-23: move the source repository (nuvora, the
ERP) onto this library, so that both products evolve one common engine.

## Why a new version was needed

The decision cores here were byte copies of the source repository at an older commit. The ERP kept changing its own
copy afterwards (four files changed, two added under `Administration/` and `Settings/`). The type names are the same on
both sides, so the ERP cannot reference the package while it still compiles its own copy, and it cannot drop its copy
for a package that is behind it. 0.9.0 closes the gap in the only direction that loses nothing: the library takes the
ERP's current files, then the ERP deletes them and references the package.

## What 0.9.0 contains

1. **Decision contracts re-imported** at source commit `899e6a24` (`tools/parity/SOURCE.lock`). The declared patch of B0
   is unchanged (`DecisionEngineException`, `FactSet`, `CanonicalFacts`).
2. **Approval-flow cores**, new in the library. The ERP's overlay workflow engine is an approval and stage overlay on a
   host-owned state machine: the host declares a canonical definition with slots, an administrator adds stages and
   approvals in those slots, and the engine validates the overlay, plans each advance and projects the result. Its two
   pure projects move the same way the decision cores did:

   | Source project | Here | Not moved |
   | --- | --- | --- |
   | `Nuvora.Workflows.Contracts` (26 files) | `src/Synapbiz.Brain.Contracts/Workflows` (24 files) | `Events/` (2 files): integration events that implement the host's `IIntegrationEvent` |
   | `Nuvora.Workflows.Engine` (11 files) | `src/Synapbiz.Brain.Engine/Workflows` (11 files) | nothing |

   Namespaces are kept (`Nuvora.Workflows.Contracts.*`, `Nuvora.Workflows.Engine.*`), as for the decision cores, so no
   consumer changes a `using`. They add no dependency: the workflow cores use the base class library and the decision
   contracts only, which is what the architecture tests of `Synapbiz.Brain.Contracts` and `Synapbiz.Brain.Engine`
   already require of the two assemblies. The purity scan covers them without a change.
3. **The pure tests of those cores** (11 files, 294 cases) move unchanged to `tests/Synapbiz.Brain.Engine.Tests/Workflows`.
   One of them uses Moq, so Moq 4.20.72 joins the test stack (the version the source repository pins).

## The visibility patch

In the source repository the workflow engine exposed its internals to two friend assemblies, the host
(`Nuvora.Workflows`) and the unit tests. A published package must not name a consumer as a friend: the name would tie
a common library to one product, and any assembly that takes that name would get the internals. The part of the
engine that a host calls therefore becomes public, and nothing else changes:

| File | Change |
| --- | --- |
| `Registry/WorkflowCanonicalRegistry.cs` | `WorkflowDefinitionException` is public (a host catches it at start-up) |
| `Validation/BranchRestrictivenessRule.cs` | the class and `Validate` are public |
| `Validation/OverlayDefinitionValidator.cs` | `OverlayDefinitionValidator` and `Validate`, `OverlayValidationError`, `OverlayValidationResult` and `IsValid`, `OverlayValidationLimits` are public |

`OverlayPlanningRule`, `CanonicalProjectionRule`, `CanonicalDefinitionValidator` and `WorkflowCanonicalRegistry` stay
internal behind their public entry points (`OverlayPlanner`, `CanonicalProjection`, `WorkflowCanonicalRegistries`). The
only friend of `Synapbiz.Brain.Engine` is its own test assembly. The six changed lines are part of
`tools/parity/expected.patch`, so the drift guard proves that visibility is the only difference.

## Relation to the process engine

The W1 design recorded "do not extract nuvora's overlay engine now" (2026-11-22). That was a decision about the order
of work for the process engine, and this step supersedes it at the owner's request. The two engines stay separate and
answer different questions:

- Approval flows (this step) add stages and approvals to a state machine the host owns. They have no timers, no
  schedules and no storage of their own.
- `brain.process@1` (`Synapbiz.Brain.Process`, `Synapbiz.Brain.Host.Postgres`) runs durable processes with timers,
  waits and effects, on PostgreSQL only.

The name `brain.flow@1` stays reserved for the approval-flow document format, which is still in the source repository
(`Synapbiz.Spec.Brain`). Moving that format here is the next step after this one.

## What stays in the ERP

Persistence, lifecycle, tenant scoping, authorization, HTTP and the integration events: `Nuvora.Decisions`,
`Nuvora.Workflows`, the `Traces/` entities and the two events. `brain-host-efcore` is still not started.

The ERP also keeps its own validator of `brain.rule@1` (`Synapbiz.Spec.Brain`), because that project owns the
approval-flow format, the bridge from the legacy stored format and the TypeScript twin, and because its layering rule
lets a format project depend on the spec core only, while `Synapbiz.Brain.Spec` here depends on the engine. The ERP pins
`Synapbiz.Brain.Spec` for a test project and compares the two implementations on every build: the schema file byte for
byte, and the diagnostics (code, path, order and deferred checks) for every rule case of the shared conformance suite
and for every single-node mutation of its valid rules, more than twenty thousand documents.

Two consequences for this repository until the format moves here as a whole:

- A change to `brain.rule.v1.json`, or to the code, path or order of a diagnostic of `BrainRuleLoader`, turns that guard
  red in the ERP on the upgrade. It is made in both repositories in the same step, and the changelog entry says so.
- The ERP project is named `Synapbiz.Spec.Brain` and no longer builds an assembly called `Synapbiz.Brain.Spec`, so the
  package id of this repository is the only owner of that name.

## Verification

- `bash tools/parity/check-source-drift.sh <source-checkout>`: 83 source files, 6 patched, 4 not moved, 7 data files.
- `NUVORA_ROOT=<source-checkout> dotnet test Synapbiz.Brain.Parity.sln -c Release` (live behaviour parity of decisions).
- `dotnet test Synapbiz.Brain.sln -c Release`: the engine tests include the 294 moved cases, which is the number the
  same files run in the source repository at the pinned commit.

After the ERP references the packages, `SOURCE.lock` keeps naming the last source commit that still carried the files.
It is then a record of where the code came from, and the drift guard can only run against a checkout of that commit.

## After the ERP adopts the packages

From the commit in which the ERP removes its copies, this repository is the only source of the moved cores. A change to
them is made here, released, and reaches the ERP as a package upgrade.

The drift guard then compares against a source that no longer moves, so every later change to a moved file would have
to be written into `tools/parity/expected.patch` to keep it green. That is a ledger of ordinary changes, not a guard.
The release that follows the adoption retires the guard for the moved cores and keeps `SOURCE.lock` and the patch as
the record of the import. Until the ERP's adoption is merged the guard stays as it is: the ERP can still change its
copies, and a re-import must see that.

## Changes waiting in the source repository

Two draft pull requests of the source repository change files that moved here. Neither is merged there, so 0.9.0 does
not carry them: a released contract is hard to take back, and both are unreviewed drafts of features outside this step.
When one is taken up again, its part in the moved cores lands here first and the ERP upgrades the package.

| Source pull request | Change in the moved cores | Kind |
| --- | --- | --- |
| 1436 (staff-aware authoring) | `OutcomeFieldDescriptor` gains an optional `AllowedValues` list for typed editors | Additive |
| 1436 | New records `DecisionOpenDocumentSample` and `DecisionOpenDocumentPage` | Additive |
| 1436 | `IDecisionOpenDocumentsSource.ListOpenAsync(pageNumber, pageSize)` | Breaking for every implementer: needs a major or a default implementation |
| 1382 (workflow viewer) | `WorkflowPresentationData`, `IWorkflowCanonicalDefinition.Presentation` (default `null`), `WorkflowDefinitionView.Presentation` | Additive |
| 1382 | `CanonicalDefinitionValidator` refuses a presentation that does not place every state exactly once (`presentation_invalid`); the registry freezes it | New refusal, only for definitions that declare a presentation |
