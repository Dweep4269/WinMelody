# WinMelody — Context

Glossary of domain and wayfinding terms actually used in this repository. Definitions are factual and intentionally brief; open questions and unsettled answers belong on the wayfinder map, not here.

## Product and codebase terms

- **WinMelody** — A Windows 11 companion application for OPPO, OnePlus and realme Bluetooth earbuds. In this repo the name covers both the product and the codebase (`BudsTrayApp` assembly, `net8.0-windows` WPF app).
- **OppoPodsManager port** — The portion of WinMelody ported or adapted from [OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager) (GPL-3.0, Copyright (C) 2026 Zhaoyi-ya): the `Core/` backend and `Data/*.json` files. WinMelody is its own app, not a fork; the upstream snapshot is not kept in the repo.
- **Backend independence / primary-source reconstruction** — The planned route off GPL-3.0: independently rebuild the device catalog and protocol backend from primary sources (official app artifacts, protocol captures, real hardware) and replace the ported `Core/` and `Data/` incrementally behind existing seams instead of copying upstream code or data.
- **Device profile / capability** — A model's entry in the catalog (`Data/DeviceModels.json`) plus the feature flags derived from it, describing what a given earbud model supports (ANC modes, EQ, spatial audio, game mode, dual-device, etc.). The UI is meant to be capability-driven: show only what the connected model supports.
- **PID and Color ID** — Product ID (24-bit model identifier, e.g. `063C14` for OnePlus Buds 3) and colour variant identifier reported by or mapped for the earbuds (e.g. colour `3` for the test device's Metallic Blue). Together they key model lookup and artwork resolution.
- **Official asset package** — A per-model, per-colour archive published for HeyMelody containing product images, animations and videos. Official packages are proprietary third-party artwork and are never committed to this repo.
- **Placeholder** — WinMelody's own original neutral earbud-pair image (`Assets/placeholder_earbuds.png`), used whenever no cached product artwork is available. It replaces the former official capsule asset referenced by the prototype.
- **Test device** — OnePlus Buds 3, model ID `063C14`, colour `3`. It is the only hardware assumed available for verification; other models are capability-driven without hardware proof.

## Wayfinding terms

- **Wayfinder map** — The single planning document for the `winmelody` effort at `.scratch/winmelody/map.md`. It holds the Destination, Notes, Decisions so far, Not yet specified (fog) and Out of scope; it is an index, not a store of answers.
- **Ticket** — One decision question in its own file at `.scratch/winmelody/issues/NN-<slug>.md`, typed `research`, `prototype`, `grilling` (or `task`), with `Status: open|claimed|resolved` and an `## Answer` section filled in only when resolved.
- **Frontier ticket** — An open, unclaimed ticket that is not blocked by any unresolved ticket (in local markdown: `Status: open` with no `Blocked by` entries still open). The frontier is the current edge of what can be worked on; first by number wins.
- **Fog** — In-scope questions that are known to be coming but cannot yet be phrased sharply enough to become tickets. Recorded under **Not yet specified** on the map; graduates into tickets as the frontier advances.
- **Agent skill docs** — The repository's configuration for Matt Pocock's engineering skills: `docs/agents/issue-tracker.md` (how and where issues live, including wayfinding operations) and `docs/agents/domain.md` (how skills consume `CONTEXT.md` and `docs/adr/`), linked from the `## Agent skills` section of `AGENTS.md`.
- **ADR** — Architecture decision record under `docs/adr/`; see `0001-backend-provenance-and-licence-transition.md` and `0002-public-repo-tracker-and-agent-docs.md`.
