# Device Catalog Reconstruction from HeyMelody

Type: research
Status: resolved

## Question

Where does official HeyMelody 116.9.0 store or obtain its per-model earbud catalog/capability data (137 models, PID/name/brand, default colours, EQ names, feature flags, key functions), and can WinMelody regenerate an equivalent device database cleanly from primary sources instead of using the byte-identical OppoPodsManager Data/*.json copies?

## Answer

- **Verdict (proven):** HeyMelody 116.9.0 does not fetch its catalog from a cloud API in this export build and does not ship plaintext JSON. It bundles an encrypted, GZIP-compressed JSON document as raw resource `heymelody_app_whitelist` (APK entry `res/30.json`): AES-256-GCM with a 12-byte IV prefix, keyed by the SHA-256 digest of the APK signing certificate, decrypting to a Gson `WhitelistContentDO`.
- **What 116.9.0 actually contains:** 82 models (OPPO 52, OnePlus 30, realme 0) under `compatWhiteList`, with `whiteList: []` and `versionCode: 0`; at runtime the app promotes `compatWhiteList` and overwrites `versionCode` with the manifest business version `16009000` + `100000000` = `116009000`. Cloud refresh is disabled in the export flavour, and unknown devices are only added to a provisional Room table.
- **Regenerable from the 116.9.0 APK (proven):** the 82-model catalog, the modeType→resource EQ-label table (1..41 via `DisplayContentUtils.d` + `resources.arsc`) and catalog semantics — mechanically: signing-cert SHA-256 → AES-GCM → GZIP → JSON. No raw decrypted whitelist dumps are published.
- **The current 137-model `Data/DeviceModels.json` is not the 116.9.0 export catalog:** it has 137 entries (OPPO 56, realme 49, OnePlus 32), `versionCode: 16007000`, plus `leAllFilterFunctions`, `diagnosisList` and `txMusicCollectUrl`. It shares 81 IDs with the 82-model export, adds 56 entries (including all 49 realme models) and differs heavily in feature keys/flags. Its likely origin (medium-high confidence) is the China/ColorOS `com.oplus.melody` 16.7–16.8 flavour.
- **Workspace trap (proven):** the local `sources/` and `resources/` trees are HeyMelody **116.5.0** (`116005000`, embedded whitelist decrypts to 80 entries), not 116.9.0. Only the repo-root APK is 116.9.0.
- **Verdict on independent regeneration:** an 82-model export catalog is feasible from the 116.9.0 APK; a capability-equivalent replacement for the 137-model `Data/DeviceModels.json` is **not feasible from the 116.9.0 APK alone** (56 models and many feature keys are absent). Reconstructing 137 models needs another primary source — likely the `com.oplus.melody` 16.7/16.8 APK or its cloud whitelist feed — or a scoped catalog decision (ticket 08).
- **Licence caveat (not legal advice):** the decrypted whitelist is still OPPO/HeyTap proprietary data. Replacing an OppoPodsManager GPL copy removes the GPL derivation but not third-party rights, and committing raw decrypted whitelist JSON would conflict with the no-proprietary-material rule. A WinMelody-authored, normalised catalog derived from APK data is the defensible route, with an explicit provenance/licence decision (ticket 08).
- [Full report](../research/01-device-catalog-reconstruction-from-heymelody.md)
