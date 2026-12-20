# WinMelody — Wayfinder Map

## Destination

A build-ready route for WinMelody: a public, capability-driven Windows 11 companion for all 137 OPPO/OnePlus/realme earbud models, delivered in stages across the six-phase vision, with an independently reconstructed backend and device database replacing the GPL-3.0 port.

## Notes

- **Stack:** WPF / .NET 8, Windows 11, Fluent 2 / WPF-UI 4.3, MVVM.
- **Product shape:** our own app, not a fork of OppoPodsManager.
- **Licensing and repo:** public GitHub repo from commit 1; GPL-3.0 applies while the ported `Core/` and byte-identical `Data/*.json` remain; planned transition off GPL-3.0 only after every GPL-derived file is replaced.
- **UX:** UI via prototype; optional Figma edits from the user inform later iterations.
- **Hardware truth:** OnePlus Buds 3 (`063C14`, colour `3`) is the only assumed test device; all 137 models are capability-driven; manual model override stays available.
- **Tracker and docs:** tracker in `.scratch/winmelody/` (local markdown); agent docs in `docs/agents/`; glossary in `CONTEXT.md`; ADRs in `docs/adr/`.
- **Research reports** live in `.scratch/winmelody/research/` and are linked from resolved tickets once sanitised; raw captures stay untracked.
- **Never publish:** HeyMelody APK, decompiled sources, extracted resources, `OppoPodsManager-main/` snapshot, official artwork, logs.
- **Do not contact the OppoPodsManager developer.**
- **Settled user decisions:**
  - Q0a — Motivation: licensing + portfolio; usage/distribution first.
  - Q0b — Route: research-first route D; incremental independence rather than a rewrite before launch.
  - Q1A — Scope: staged full six-phase vision plus a backend-independence strand.
  - Q2A — Coverage: all 137 models capability-driven, with `063C14` colour `3` as hardware proof and manual model override.
  - Q3C — Parity: full parity with OppoPodsManager except wear-detection media auto-pause; touch/key remapping is in scope, research-gated.
  - Q4A — UX: prototype-first, with optional Figma iterations from the user.
  - Q5C — Repo: public GitHub always, from the first commit.
  - Q6A — Tracker: local markdown tracker under `.scratch/winmelody/`.
- **Consult every session:** `docs/agents/issue-tracker.md`, `docs/agents/domain.md`, `CONTEXT.md`, `docs/adr/`.

## Decisions so far

<!-- One line per closed ticket: - [<closed ticket title>](issues/NN-slug.md): <one-line gist of the answer>. Empty until tickets resolve. -->

## Not yet specified

- Connection lifecycle and multi-device behaviour: auto-reconnect, polling cadence, concurrent transports, persistence of selection and state across restarts.
- Windows 11 extras behaviour: global hotkey defaults, game-detection rules, connect popup/notification UX and auto-start defaults.
- Artwork caching and failure states in the UI (missing package, failed fetch, unknown colour, offline).
- Verification approach for models other than `063C14` (how to gain confidence across the other 136 models without hardware proof).
- Packaging, installer, code signing, update mechanism, and the final licence and cleanup once GPL-3.0 is exited.
- Touch-remapping UX, if protocol research shows remapping is feasible.

## Out of scope

- Wear-detection media auto-pause.
- Hardware-verified claims for models other than `063C14`, or hard-wiring the app to `063C14`.
- Forking OppoPodsManager or asking its developer for a licence exception.
- Redistributing the HeyMelody APK, decompiled sources, extracted resources or official artwork packages.
