# Catalog Parity Target and 137-Model Source

Type: grilling
Status: resolved

## Question

Supplied app bundles were extracted (ticket 10): com.oplus.melody 16.9.0 yields an authoritative 114-model whitelist (OPPO 57, OnePlus 31, realme 26) plus EQ labels; Realme Link 5.8.811 has no whitelist; the current 137-model Data/DeviceModels.json (versionCode 16007000) cannot be reproduced from the supplied apps (112 shared, 2 new, 25 Data-only). Do we adopt the verified 114-model 16.9.0 catalog now (extendable if a com.oplus.melody 16.8.x APK appears), wait for a 16.8.x APK to try to reproduce the exact 137-model catalog, or narrow to the 82-model HeyTap export? Also confirm provenance/licence handling for a WinMelody-authored normalised catalog derived from APK data.

## Answer

- **User rule (2026-12-20):** test `com.oplus.melody` 16.7.0; if it yields more models than 114, use it, otherwise adopt the existing maximum, the 114-model `com.oplus.melody` 16.9.0 catalog.
- **Test result:** 16.7.0 yielded **112** models (OPPO 56, OnePlus 31, realme 25), a strict ID subset of 16.9.0's 114 (16.9.0 adds only `067852` and `06F450`); 112 < 114, so the condition for using 16.7.0 does not hold.
- **Decision:** **adopt** the verified **114-model `com.oplus.melody` 16.9.0 catalog** (OPPO 57, OnePlus 31, realme 26) plus its **41-case EQ label mapping** as WinMelody's replacement device database.
- **Coverage change vs `Data/DeviceModels.json`:** 25 Data-only models are dropped (21 have no supplied-app record; 4 exist only as Realme Link RUS configs) and 2 are added (`067852` realme TechLife Buds T500 Pro, `06F450` OPPO Enco Buds3s).
- **Extendable, not gated on 137:** WinMelody no longer gates on reproducing the 137-model file. The 114-model catalog can be extended later if a China/ColorOS `com.oplus.melody` 16.8.1+ primary-source APK (or other authoritative source) appears.
- **Provenance/licence handling:** generate a WinMelody-authored normalised catalog in our own schema/format from the 16.9.0 whitelist metadata — not a verbatim decrypted dump. No APK/APKM or raw decrypted whitelist is committed (kept local and ignored). Record the source `versionCode 16009000` and signing-cert SHA-256 prefix `b0a9bbfc…`.
- **GPL status:** GPL-3.0 still applies until all GPL-derived files are replaced per ADR-0001. Replacing the byte-identical `Data/*.json` files and replacing the catalog behind the existing profile seams is tracked by follow-up task ticket 12.
- **Evidence:** [Full report: supplied apps (ticket 10)](../research/10-supplied-app-catalog-extraction-and-comparison.md) and [Full report: 16.7.0 (ticket 11)](../research/11-melody-167-catalog-extraction-and-comparison.md).
