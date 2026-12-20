# AGENTS.md

Guidance for coding agents working in the WinMelody repository.

## Agent skills

### Issue tracker

Issues, research tickets and the wayfinder map live as local markdown under `.scratch/winmelody/`. See `docs/agents/issue-tracker.md`.

### Domain docs

Single-context repo: read `CONTEXT.md` and `docs/adr/` before exploring. See `docs/agents/domain.md`.

## Ground rules

- **Public repo from commit 1.** Never commit or publish proprietary HeyMelody material: no APK, no decompiled `sources/` or `resources/`, no official artwork packages or old `melody_ui_img_capsule.*` files, no logs, and no `OppoPodsManager-main/` snapshot. These stay on local disk for research only and are ignored via `.gitignore`.
- **Research reports are public once sanitised.** Research reports under `.scratch/winmelody/research/` are tracked alongside their tickets when the ticket resolves. Sanitise before committing: no long verbatim decompiled code excerpts, no proprietary assets, no raw HCI captures, personal device identifiers or logs. Raw captures stay untracked.
- **Licence.** GPL-3.0 applies while ported `Core/` code remains. `Data/device-catalog.json` is WinMelody's own normalised catalog derived from `com.oplus.melody` 16.9.0 metadata (built by `tools/build_device_catalog.py`); the old GPL-derived `Data/*.json` files were retired by ticket 12. See `NOTICE` and `docs/adr/0001-backend-provenance-and-licence-transition.md`.
- **Catalog provenance.** Never commit raw decrypted whitelists, APK/APKM bundles, apktool decodes or generator scratch files; commit only the normalised `Data/device-catalog.json` and run `dotnet run --project tools/catalog-check/CatalogCheck.csproj` after catalog/loader changes. See `tools/README.md`.
- **No third-party contact.** Do not contact the OppoPodsManager maintainer or any other third party on behalf of this project.
- **Git hygiene.** Stage explicit paths only; never `git add -A` or `git add .`.
- **Build.** Windows 11 with the .NET 8 SDK; verify changes with `dotnet build`.
