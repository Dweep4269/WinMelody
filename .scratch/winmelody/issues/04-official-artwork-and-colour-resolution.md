# Official Artwork and Colour Resolution

Type: research
Status: resolved

## Question

How does HeyMelody resolve device colour ID and official artwork packages beyond hardcoded 063C14 colour 3 (package set, integrity validation, CDN/HMAC/region rules, offline and unknown-colour fallbacks), and what constraints does that put on WinMelody's asset pipeline?

## Answer

- **Verdict:** colour is a per-device runtime value reported by the earbuds, not a catalog fact, and artwork is fetched on demand per `(packageType, productId, colour)`, signed, cached and hash-validated. WinMelody's current hardcoded `063C14` / colour `"3"` / `channel 1` / `versionCode 116009000` pipeline is only a partial match and should be redesigned.
- **Colour ID comes from the device (proven):** 116.9.0 sends `0x010B` (`getEarBudsColorID`, 267) with an empty payload after the `0x8100` capability response and parses `0x810B` as `[status=0][colourId]` (0–16 expected), storing it in `DeviceInfo`. `063C14` has **no** catalog `defaultColor` or `color` field, so without a device reply the official value is `-1` — never assume colour `3` from the catalog. Any colour `3` default for the test device must be an explicit, labelled WinMelody UX override.
- **Colour `-1` behaviour:** official refuses to sign/send resource requests. WinMelody should query `0x010B`, persist per MAC, and let a user override fill the gap; the actual `0x810B` reply on physical Buds 3 is unverified.
- **Region and signing (proven):** one region per install from the device country (`in`/`eu`/`us`/`sg`) at `https://iot-earbuds-{region}.allawnos.com/v1/earphone/...`; HMAC-SHA1 over the exact UTF-8 JSON body with host-specific keys (`in`/`sg` share a key; `eu` and `us` each have a different key; unknown host → empty key). WinMelody currently uses the `in`/`sg` key for all regions.
- **116.9.0 API values differ from the guide and current code:** the export APK sends `versionCode: "16009000"` and `channel: "2"` as **body** fields, not headers (`116009000` is the whitelist versionCode). Headers are `appid`, `ts`, `nonce`, `sv`, `sign`. Whether the live server still tolerates the older `116009000`/channel `1` combination is untested.
- **Package families:** `control` → `POST v1/earphone/resource/control` (`cartoonUrl`, `sha256`; ZIP contains `config.json` that drives asset selection with `{NIGHT}` substitution); `fetch{moduleId}` → `v1/earphone/resource/fetch` (`resourceUrl`); in 116.9.0 the popup branch does **not** call `resource/popup` — it calls `personalize/get_default_theme` (opcode 2005) with `popup_{pid}_{color}_normal`/`_night` cache dirs. Whether `resource/popup` still works live is unknown.
- **Integrity and cache (proven):** reject the ZIP on SHA-256 mismatch before extraction (WinMelody currently logs mismatch but still extracts), guard against zip-slip via canonical-path checks, rename atomically into the cache, and store both ZIP and extracted-directory SHA-256 values and require both on a cache hit.
- **Offline and failure states:** offline with a valid hash reuses the cache; offline with no cache or 404 yields an error and placeholder/no artwork; unknown colour sends no request; popup prefetch failures are swallowed; the original placeholder stays the fallback.
- **Constraints for WinMelody's asset pipeline:** never bundle or publish official artwork, APK, decompiled material or signing secrets; fetch only at runtime for the connected device into local user cache; keep `Assets/placeholder_earbuds.png` as the fallback; rebase the pipeline on signed metadata with correct region/body values, strict validation, manifest-driven selection and explicit placeholder/error states.
- [Full report](../research/04-official-artwork-and-colour-resolution.md)
