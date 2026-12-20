# ADR-0001: Backend provenance and licence transition

- **Status:** Accepted
- **Date:** 2026-12-20
- **Deciders:** WinMelody maintainer

## Context

WinMelody starts from a working prototype whose backend (`Core/`) and device/EQ data (`Data/*.json`) are ported from [OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager), Copyright (C) 2026 Zhaoyi-ya, licensed GPL-3.0. The project is opened publicly from its first commit and is motivated by both licence hygiene and portfolio value: usage and distribution come first, so the repository cannot wait for a clean-room rewrite before being visible.

The maintainer chose a research-first route: investigate primary sources (official app artifacts, protocol captures, hardware) and replace the ported material incrementally, expecting independence to arrive piece by piece rather than in a single rewrite.

## Decision

1. **Public repo from the first commit.** The repository is public on GitHub from commit 1, with full `LICENSE` (GPL-3.0), `NOTICE` attribution and this ADR visible from the start.
2. **GPL-3.0 applies while the port remains.** As long as any ported `Core/` code or byte-identical `Data/*.json` file remains in the tree, WinMelody is distributed under GPL-3.0 and `NOTICE` must credit OppoPodsManager.
3. **Research-first primary-source reconstruction.** The path to independence is reconstructing the device catalog and protocol backend from primary sources, then replacing ported modules one at a time behind existing seams (`IPodManager`, `IPodTransport`, `DeviceProfileLoader`, transport/protocol boundaries). Replacement order and parity tests are decided by the relevant wayfinder ticket, not guessed here.
4. **Licence switch only after complete replacement.** The repository `LICENSE` may switch off GPL-3.0 only when every GPL-derived code and data file has been removed or independently reconstructed. Until then, GPL-3.0 stays.
5. **Old commits stay GPL.** A future licence change is forward-only; commits and releases that already contain the ported material remain available under GPL-3.0.
6. **No contact with the upstream developer.** WinMelody does not contact the OppoPodsManager maintainer and does not ask for a licence exception, relicense or special permission.
7. **Proprietary material is never committed.** HeyMelody APK, decompiled sources/resources and official artwork are kept local and ignored, never published as part of the repo.

## Consequences

- Contributors and users get a usable public prototype immediately, under a clear copyleft licence and with honest attribution.
- The project carries GPL-3.0 obligations (source availability, derivative notices, no extra restrictions) until the independence work completes.
- Backend replacement must be verifiable module by module; the exit criterion is auditable file by file.
- Portfolio value accrues from the visible staged journey and the eventual independently reconstructed backend.

## Note

This is an engineering and project decision, not legal advice. If a formal licence change matters commercially, seek qualified counsel at that time.
