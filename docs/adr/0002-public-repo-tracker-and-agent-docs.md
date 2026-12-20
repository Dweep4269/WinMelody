# ADR-0002: Public repository, wayfinder tracker and agent docs

- **Status:** Accepted
- **Date:** 2026-12-20
- **Deciders:** WinMelody maintainer

## Context

WinMelody is a solo, multi-session project with a large scope: a staged Windows 11 companion covering 137 earbud models and an eventual backend rewrite. Work needs to be visible publicly from the start, planning must survive across agent sessions, and the repository must stay free of proprietary third-party material (HeyMelody APK, decompiled sources/resources, official artwork, logs).

## Decision

1. **Public GitHub repository from the start.** `Dweep4269/WinMelody` is public from the first commit; there is no private incubation period.
2. **Local-markdown wayfinder tracker, committed publicly.** Planning lives in `.scratch/winmelody/`: `map.md` plus one file per ticket in `issues/NN-<slug>.md`. Both are tracked in the public repo so the roadmap and decisions are transparent. Research reports in `.scratch/winmelody/research/` are local working notes, ignored by git and never published.
3. **Single-context domain docs.** One `CONTEXT.md` at the repo root and ADRs under `docs/adr/`. No `CONTEXT-MAP.md`, since the repo is not a monorepo.
4. **`AGENTS.md`, not `CLAUDE.md`.** Agent guidance lives in `AGENTS.md`, with an `## Agent skills` block pointing to `docs/agents/issue-tracker.md` and `docs/agents/domain.md`. The `### Triage labels` sub-block is omitted because the triage skill is not installed.
5. **Never publish proprietary HeyTap/HeyMelody material.** `sources/`, `resources/`, `OppoPodsManager-main/`, `*.apk`, logs, the old official `heymelody_images/melody_ui_img_capsule.*` assets and downloaded asset packages stay on local disk and are listed in `.gitignore`.

## Consequences

- The project's roadmap, open questions and research-gated decisions are publicly readable and reviewable from commit 1.
- Secrets, hardware captures and raw research notes must stay outside tracked paths; `.gitignore` and explicit-path staging are the guardrails.
- Contributors and agents share one vocabulary (`CONTEXT.md`) and one tracker convention (`docs/agents/issue-tracker.md`).
- Moving to GitHub Issues later would require revisiting this ADR and the wayfinding section of `docs/agents/issue-tracker.md`.
