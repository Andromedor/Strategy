# AGENTS.md

## Project Overview

Strategy is an original Unity RTS. Design references include Warhammer 40,000: Dawn of War, Supreme Commander, Red Alert and Company of Heroes 2. Use them as inspiration for mechanics and pacing.

## Working in this repository

* Start with `Docs/PROJECT_DOCUMENTATION.md` and verify the relevant details against current files. Repeat onboarding only if the context is insufficient. Use the Unity skills relevant to the task.
* Use the editor version declared in `ProjectSettings/ProjectVersion.txt`; verify installed editor and API/package compatibility before changing Unity code. Do not upgrade Unity or packages unless requested. Keep the project version and documentation consistent with an intentional upgrade.
* Inspect the current working tree before editing. Preserve changes made by the user or other agents. Make the smallest coherent change that solves the task. Do not commit, push, reset, revert or regenerate unrelated files unless requested.
* For bugs, establish the expected behaviour, investigate the root cause, make a focused fix and add a regression test where practical. Avoid unrelated refactoring and speculative features.
* For routine changes, briefly explain what changed, why, what was verified and remaining risks. The global eight-point report and skill output templates are optional here. Discuss alternatives and tradeoffs when they affect the decision.
* Answer and write meaningful code comments in Ukrainian, as required by the global instructions. Keep public code identifiers in English and preserve established naming.

* Before handing the project back after any batch-mode Unity run, build, test, or editor automation, restore `Assets/Scenes/MainMenu.unity` as the loaded active editor scene and verify `Library/LastSceneManagerSetup.txt` records it. Never leave an Untitled, temporary test, or blank scene as the startup scene. Do not discard unsaved user scene edits or close a user-owned Editor; preserve them and restore MainMenu only when safe. If Unity is already open, use the live Editor or wait until it is safe to restore the scene.

## Efficient use of context and tokens

* Scope discovery to the task: start with relevant paths, symbols and short search results. Read only necessary file sections and direct dependencies; expand scope only when evidence or integration risk requires it.
* Use existing project documentation and prior verified findings. Do not repeat an architecture audit, reread unchanged material or load unrelated skills or assets unless relevant.
* Prefer focused diffs and compact tool output: no full-file dumps, entire logs or repository-wide diffs when a targeted excerpt or summary suffices.
* Avoid unnecessary refactoring, speculative implementation, redundant plans and repeated explanations. For routine work, report changed files, verification and remaining risks briefly; include full code only when requested or needed.
* Use reasoning effort proportional to complexity where the setting is available. Reserve intensive analysis for difficult bugs, architectural decisions and substantial risks; do not sacrifice correctness to save tokens.

## Core Architecture Rules

* Follow SOLID, KISS and DRY. Prefer composition over inheritance whenever practical; introduce abstractions, patterns and dependencies only when they solve a concrete problem.
* Use ScriptableObjects for immutable configuration and static unit, building, upgrade and tuning data. Keep per-match and per-instance mutable state separate from shared assets.
* Prefer event-driven communication for decoupled systems; use direct calls through explicit dependencies when clearer. Match event subscription and unsubscription to object lifetime.
* Separate simulation/gameplay state from UI, input interpretation, audio, animation and visual effects. Presentation observes or represents simulation state without becoming its authority.
* Prefer explicit dependencies. Avoid static managers, service locators and Singletons unless justified and consistent with established architecture. Do not replace working systems simply to apply a pattern.
* Reuse existing systems and conventions. Do not remove or disable existing mechanics unless the user explicitly requests removal. Preserve unaffected behaviour while fixing intended defects or extending features.

## Systems

### Units

* Units must be data-driven, with configuration in ScriptableObjects.
* Keep unit behaviour modular and avoid large unit classes. Extend existing movement, command, health and combat components rather than duplicating their responsibilities.
* Respect the existing GameTickRunner, NavMesh and command execution pipeline. Preserve team ownership and command semantics across single and group selection.

### Buildings

* Building data must come from ScriptableObjects.
* Keep production queues separate from UI and respect each building's ProductionConfig, affordability and construction state.
* Keep building placement logic separate from prefabs; maintain footprint, occupancy and validity checks.
* `Outpost` is a capture point, not a regular building or the main base; do not add building HP, destruction or building-selection mechanics to it unless explicitly requested.

### AI

* Use state-based AI when practical. Separate movement, targeting and attack behaviour, and support future squad-level AI.
* AI and player commands must use the same authoritative gameplay rules. Respect team ownership, resources, availability and pending work per production building; do not count only completed buildings when planning construction.
* Prefer staggered, bounded decision updates over per-frame full-world scans.

### UI

* UI observes gameplay state and does not own it. Use events or explicit state bindings for communication.
* Author Unity UI visuals in scenes or prefabs: anchors, layout groups, colors, fonts, sprites, spacing, static labels and hierarchy must be edited through Unity UI tools whenever possible. Do not construct or style static UI in runtime gameplay code when the Editor can configure it.
* Runtime scripts may bind serialized references, react to events, update runtime data and instantiate or reuse pre-authored UI prefabs for dynamic lists, cards and buttons when needed. Pool frequently reused elements and correctly reset their state when rebinding.
* World-space building UI, including production bars and similar status visuals, must be placed directly in the building prefab or scene hierarchy and wired through serialized references; do not instantiate these visuals from gameplay scripts unless explicitly requested.
* Store reusable UI prefabs in `Assets/Prefabs/UI/`.

### Save/Load

* Persist authoritative gameplay state, not merely visible presentation. Store remaining simulation timers, identifiers and mutable state when required to recreate equivalent gameplay after load.
* Preserve older save compatibility; when a schema changes, use defaults or an explicit migration as appropriate. Restore registries, queues and object state without duplicate entries or unintended gameplay events.

### Performance

* Design for large RTS matches, not only small demos. Prefer existing tick scheduling, bounded queries, caching, spatial lookup when justified, and pooling for frequently spawned objects.
* Minimize allocations and expensive operations in Update/LateUpdate. Cache frequently used references and reuse buffers. Avoid repeated scene-wide searches, unnecessary per-frame physics queries, and work that grows unbounded with match length.
* Benchmark only when performance is the task or a change has a material performance risk. Start with one representative matched skirmish scenario; expand to 100, 250 and 500 units only if needed or explicitly requested. Reuse existing benchmarks and report relevant metrics, with the same map, settings, camera path, build and workload.
* Do not trade gameplay correctness for visual performance. LOD, animation culling and other presentation optimizations must not change authoritative simulation behaviour.
* Do not claim performance improvements without measurements; report limitations when a profiler, appropriate build or representative scenario is unavailable.

## Validation and delivery

* Keep validation and token usage proportional to the task. For documentation or text-only changes, inspect the diff; do not launch Unity tests. For small code changes, compile once and run only the smallest relevant existing test or smoke check if needed.
* For gameplay changes, select a focused set of regression tests for the affected behaviour; add a test only for a meaningful uncovered regression or critical new behaviour. Prefer existing tests over generating redundant ones.
* Batch edits and run the selected checks once after a coherent change. Re-run only failed or affected checks after a fix; do not repeat a passing test, recompile unnecessarily, or run both Edit Mode and Play Mode suites by default. Avoid full-suite tests, full builds, exhaustive scenario matrices, repeated screenshots and profiling unless explicitly requested or necessary for a substantial cross-system risk.
* Keep test output concise: report totals, failures and relevant evidence; read only necessary log excerpts instead of dumping whole logs. State tests not run and why. When a broader check is genuinely necessary, briefly explain the risk it addresses.
* If Unity MCP is unavailable, continue with applicable file checks, builds or tests and state which Editor checks remain unverified. Report actual results (including pre-existing failures and tests not run); never imply success without evidence.
* Keep tests reproducible and independent. For asset changes, preserve serialized references, Unity .meta files and GUIDs. Use the Editor or established editor tooling for scene/prefab authoring.
* Update `Docs/PROJECT_DOCUMENTATION.md` only when the change materially affects the project architecture, workflows or documented behaviour.

## Folder Structure

Use existing folders; do not create parallel folders for the same responsibility. The current first-party script layout includes:

```text
Assets/
  Scripts/
    AI/
    Buildings/
    Core/
    Data/
    Maps/
    Menu/
    Networking/
    Presentation/
    Save/
    UI/
    UnitController/
    Weather/
  Editor/
  Tests/
  Balance/
  ScriptableObjects/
  Prefabs/
    UI/
  Art/
  Scenes/
Docs/
```

When proposing solutions, prioritize maintainability, correctness and scalability.
