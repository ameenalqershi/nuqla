# NUQLA — Mandatory engineering and UI rules

These are owner-mandated requirements for every human and AI contributor and every application (rider, captain, control). Read this file before modifying code. A passing build is not permission to violate the design.

## Non-negotiable UI source of truth
- The approved NUQLA Figma design and its 188 exported Flutter screens are canonical. Reuse the existing generated screen widgets in `apps/{rider,captain,control}/lib/features/design/generated/` and the screen/action IDs in each `navigation_registry.dart`.
- **Never** create substitute login, home, profile, settings, places, search, booking, wallet, or administration pages to make integration easier. Do not replace the production route tree with a simplified Material scaffold, demo page, test UI, or unrelated theme. Review mode is for visual QA, not the sole place where the approved designs run.
- Production routes MUST use the original screen registry. Connect real behavior to existing visual slots and controls (controllers, repositories, DTOs, runtime adapter, native editable controls in the approved bounds). Preserve screen IDs, layout, coordinates, fonts, colors, assets, icons, RTL, and navigation intent. Preserve original preview rendering. No screenshots-as-functional-UI.
- New screens, changed visual geometry, typography, icons, colors, added controls, or an alternative workflow require **explicit owner approval** recorded in a GitHub issue/PR, plus the corresponding Figma update. Do not invent missing controls: report a design gap, offer a minimal design-compatible proposal, and do not claim it is approved.
- Data placeholders may be replaced with actual API values; inputs must be functional and retain the original visual style. Never show fixture names, prices, balances, maps, or simulated success as live data. For unavailable operations show an honest disabled/unavailable state, never silently simulate a booking/payment/approval.
- Preserve API contracts and backend logic when changing presentation. Follow existing .NET/Flutter architecture. Do not hand-edit generated transport DTOs; update canonical generators only when contract changes are approved.

## Parallel work and review
- Before selecting a task, check GitHub open PRs/issues, Trello, active branches/worktrees and recent commits; claim the task in its issue/card and identify affected files. Use an isolated worktree/branch. Do not modify another agent's uncommitted work or rewrite/delete an active branch. Merge only after verifying all required checks and functional acceptance. Use the authenticated owner's Git identity for work performed on their behalf.
- Every UI PR must identify original screen IDs, field/action mappings, original visual reference, before/after evidence (390×844 and representative devices; RTL; keyboard; accessibility), positive/negative interaction tests, real API integration when available, and explicitly list remaining gaps. Tests against an alternate page do not count. Do not remove or weaken existing tests merely to pass CI.
- Run `node tools/verify-original-design.mjs`, the relevant Flutter tests, contract audit and applicable integration tests. All 188 original screen files must be retained. The baseline guard is necessary but not sufficient: review actual rendered screens and action routing.
- The approved design baseline is locked. Never regenerate/update its manifest merely to silence CI; a genuine design change requires explicit owner approval and a reviewed baseline update. Do not disable or bypass the guard.

## Mandatory atomic reservations for parallel agents
- Before editing any file, follow [the shared reservation protocol](docs/architecture/parallel-agent-coordination.md). Run `node tools/agent-claims.mjs list` then successfully claim the issue and exact file/directory scope with your own unique session ID. A comment/assignment alone is not an exclusive reservation.
- Extend the reservation before editing additional files. A rejected claim means stop and coordinate or choose another task. Do not overwrite the coordination registry, claim another agent's ID, or delete its branch.
- Release only your own claim after verifying the merge or a documented handoff. Preserve existing unregistered work; coordinate with active agents before adopting this protocol. Use a separate worktree and retain ordinary review and CI gates.

- Shared EF migration/snapshot, API composition and implemented-contract files must be serialized. Use the documented atomic `handoff` or `release-paths` command after a pinned and acknowledged handoff; preserve the feature issue reservation. Never generate competing migrations or activate unqualified endpoints from an older snapshot.
