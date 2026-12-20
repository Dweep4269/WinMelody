# com.oplus.melody 16.7.0 Catalog Extraction and Comparison

Type: research
Status: resolved

## Question

Extract and decrypt the device whitelist (and EQ/capability metadata) from the supplied com.oplus.melody 16.7.0 (versionCode 16007000) bundle and compare it with Data/DeviceModels.json (137 entries, versionCode 16007000), the current Data EQ/name files, and the 114-model com.oplus.melody 16.9.0 catalog. Does 16.7.0 reproduce the 137-model Data file exactly or nearly, and does it yield more models than the 114-model 16.9.0 catalog?

## Answer

- **Verdict:** `com.oplus.melody` 16.7.0 (versionCode 16007000) decrypts via the same signing-cert-keyed AES-256-GCM + GZIP mechanism to **112 whitelist entries** (OPPO 56, OnePlus 31, realme 25; `leAllFilterFunctions` 16, `diagnosisList` 66). It is a **strict ID subset** of the 114-model 16.9.0 catalog and adds no models.
- **16.7.0 vs 16.9.0:** 112 shared IDs; 16.9.0 adds exactly 2 (`067852` realme TechLife Buds T500 Pro, minVersion 16008000; `06F450` OPPO Enco Buds3s, minVersion 16009000). **107/112** entries are structurally identical; the 5 deltas are 4 TechLife renames (`051C52`, `052052`, `067052`, `067452`) and `06E010` gaining `equalizerModeByVersion` (modeType 41) in 16.9.0. `leAllFilterFunctions` is identical in both.
- **Does 16.7.0 reproduce `Data/DeviceModels.json` (137 entries)? NO:** 112 shared IDs, **0 16.7-only**, **25 Data-only**; only **8/112** shared entries are fully identical and **104 differ**. All 112 names, `defaultColor`, `protocolType`, `supportSpp`, `uuid`, `children`, `minVersion` and `podsVersion` match Data; the differences sit in `function` flags (102 IDs, e.g. `customDress` 78, `fastDiscovery` 63, `control` 29) plus top-level fields.
- **Key Data deltas:** `btDelayReport` on the same 9 IDs carries **global** app packages in 16.7.0 (YouTube, Instagram, TikTok, etc.) versus **China** packages in Data (Douyin, Bilibili, Kuaishou, Tencent Video, etc.); `063C10` `equalizerMode` has 3 modes in 16.7.0 vs Data's 4 (Data adds modeType 10 / protocolIndex 3); `diagnosisList` has 66 items in 16.7.0 vs Data's 67 with different content and order (16.7.0 lacks `OnePlus Open Buds`).
- **Data origin hypothesis (medium-high confidence):** the shared `versionCode 16007000` does not make 16.7.0 the Data source; `Data/DeviceModels.json` most likely came from a **China/ColorOS `com.oplus.melody` 16.8.x** build (16.8.1 is cited in `Data/EqModeNames.json`). The supplied `com.oplus.melody` bundles are export-flavour builds.
- **EQ labels:** 16.7.0's `DisplayContentUtils.d` has **40 cases (modeType 1–40)** versus 16.9.0's **41** (adds modeType 41 "Clear & crisp"); the other 37 cases match 16.9.0, with 3 labels changed in 16.9.0. Both differ from Data's Chinese 16.8.1-derived table on wording, and the Chinese mapping cannot be verified without a 16.8.1 APK.
- **Maximum verified coverage:** **114** named whitelist models from 16.9.0. Counting Realme Link's non-whitelist RUS configs adds 5 distinct modelIds not in melody 16.9.0 (`062812`, `064412`, `065052`, `065852`, `067C52`) = 119 modelIds with some official config, but only 114 have named whitelist records/capabilities. Coverage of Data's 137: **116/137** (112 via whitelist + 4 via Realme RUS); **21/137** have no supplied-app record.
- **Rule applied:** under the user's rule, 16.7.0 gives 112 < 114, so **adopt the verified 114-model `com.oplus.melody` 16.9.0 catalog** (OPPO 57, OnePlus 31, realme 26) plus its 41-case EQ labels; the catalog decision is recorded in ticket 08 and implementation is tracked by ticket 12.
- [Full report](../research/11-melody-167-catalog-extraction-and-comparison.md)
