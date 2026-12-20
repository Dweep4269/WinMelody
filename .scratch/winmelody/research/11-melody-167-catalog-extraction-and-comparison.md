# com.oplus.melody 16.7.0 Catalog Extraction and Comparison

Follow-up research for ticket 11 (local research report, sanitised for public tracking — aggregate facts and identifiers only; no raw decrypted catalog dumps, no binaries, no user paths).

## Answer

**Extraction (proven, high confidence).** `com.oplus.melody` 16.7.0 (APKM; `versionCode 16007000`, manifest meta `versionCommit=2748ed6`, `versionDate=260521`, `ColumbusPublishVersion=16.7.0`) uses the same mechanism as 16.9.0:
- `base.apk` only (32 config splits carry only `resources.arsc`/UI assets) → `res/raw/melody_app_whitelist.json`, resource id `0x7f100004` (`2131755012`, same `AppBuildConfig.whitelistResId`), stored uncompressed, **9,452 B** (SHA-256 `a7fc36cf3e6bf907bd9d9daffbb863592b70f6a26562a298b0a931cd4254901a`).
- Signing cert: no v1 entries; APK Signing Block v2/v3 carry the **same certificate as 16.9.0** (DER 1,007 B, SHA-256 `b0a9bbfc05eee5e7d0a2c97c030586e15bb3301152078f54473bb82df6d8c818`). Key = that SHA-256; 12-byte IV `acb81575c1327ffb4515ac1c`; AES-256-GCM → 9,424 B GZIP (`1f8b`) → **172,083 B JSON** (SHA-256 `d4a47824e9b66b83063985bfcecbd2f4d0154e17cfb054582b83cddc2f9fb170`).
- Payload: `//from: melody_app_export`, `//transferEncoding: gzip`, **`whiteList` 112 entries** (OPPO 56, OnePlus 31, **realme 25**), `leAllFilterFunctions` 16, `diagnosisList` 66. No top-level `versionCode` (runtime `16007000`, no `+100000000` boost because package is `com.oplus.melody`), no `txMusicCollectUrl`, no `compatWhiteList`.

**1. Does 16.7.0 yield MORE models than the 114-model 16.9.0 catalog? NO.**
- 16.7.0 has **112 entries vs 114 in 16.9.0**: it is a **strict ID subset** of 16.9.0 (`only-16.7 = 0`; `only-16.9 = 2`: `067852` realme TechLife Buds T500 Pro, `minVersion 16008000`, and `06F450` OPPO Enco Buds3s, `minVersion 16009000`). Brand counts: 16.7.0 OPPO 56 / OnePlus 31 / realme 25; 16.9.0 OPPO 57 / OnePlus 31 / realme 26.
- 16.7.0 and 16.9.0 are **near-identical for the 112 shared IDs**: 107/112 entries are structurally identical. The only deltas are: 4 realme names changed to TechLife branding in 16.9.0 (`051C52` realme Buds Wireless 6 → realme TechLife Buds Z3; `052052` … Z3 ANC; `067052` realme Buds T500 → realme TechLife Buds T500; `067452` realme Buds T500 Pro Harry Potter Edition → realme Buds T500 Pro HP Ed); `06E010` OPPO Enco Clip2 gains `equalizerModeByVersion` in 16.9.0 (`modeType 41`, `minAppVersion 16009000`); `diagnosisList` 66 → 67 (16.9.0 adds `OPPO Enco Buds3s`); EQ labels change in 16.9.0 (new case 41 "Clear & crisp"; "Original sound" → "Nature Balance"; "Serenade" → "Clear Vocals").

**2. Does 16.7.0 reproduce `Data/DeviceModels.json` (137 entries, `versionCode 16007000`)? NO — not exact and not close on capability content.**
- ID set: **112 shared** (all of 16.7.0's entries are in Data), **0 16.7-only**, **25 Data-only**; none of the 25 Data-only IDs appears in the 16.7.0 or 16.9.0 whitelist (or in `com.heytap.headset` 116.9.0). 4 of the 25 (`062812`, `064412`, `065052`, `065852`) exist only as Realme Link RUS configs (not whitelist records); 21 have no supplied-app record at all.
- Per-entry equality on the 112 shared IDs: **8 entries are fully identical** (`050414`, `050810`, `060412`, `061010`, `061C14`, `062C10`, `068414`, `068814`); **104 differ** — 2 differ only in top-level `rssi` (`050410` OPPO Enco M31, `050010` OPPO Enco Quiet: 16.7.0 `firstRssi/secondRssi = 60/60` vs Data `50/50`), 90 differ only inside `function`, and 12 differ in both top-level fields and `function`. All 112 names match Data (16.7.0 predates the TechLife renames); all 112 `defaultColor`, `protocolType` (25×`1`), `supportSpp`, `uuid`, `children`, `minVersion`, `podsVersion` values match Data.
- Top-level diffs (112 shared IDs): `rssi` 2 (values), `btDelayReport` 9 (same 9 IDs both sides, **different values**: 16.7.0 lists global packages such as YouTube/Instagram/Facebook/TikTok/MX Player; Data lists Chinese packages such as Douyin/Bilibili/Kuaishou/Tencent Video/iQiyi/Youku), `heyMelodyVersion` 3 (16.7.0 only), `opsPodsVersion` 3 (16.7.0 only).
- `function` diffs (112 shared IDs; identical pattern to 16.9.0 vs Data): 102 IDs have a differing `function` object. Key deltas (ID counts, Data-only extra unless noted): `customDress` 78, `fastDiscovery` 63 (33 key-only Data + 30 value diffs), `control` 29 (value/bitmask diffs), `autoSwitchLink` 25, `inBoxStatus` 14, `dolbyAtmos` 11, `wearDetection` 10, `feedback` 9, `introductionGuideList` 9, `meetingAssistant` 9, `voiceWake` 9, `autoBTBond` 8, `gameSoundMutexes` 8, `aiSummary` 7, `gameSoundList` 7, `spyTap` 7 (16.7.0 only), `longPressType` 6, `spineHealth` 6 (16.7.0 only), `showTurnAutoSwitchOnDialog` 3, `aiTranslateCompat` 2 (16.7.0 only), `firmwareDiscovery` 2, `gameEqPkgList` 2, `gameEqualizer` 2, `voiceCommand` 2, `aiSummaryToneSource` 1, `controlList` 1, `diagnostic` 1 (16.7.0 only), `equalizerMode` 1, `findDevice` 1, `gameMode` 1, `honorWall` 1 (16.7.0 only), `incomingCallControl` 1, `voiceCommandItems` 1.
- ANC/EQ compatibility: `noiseReductionMode`, `noiseReductionUIVersion`, `equalizerModeCompat`, `equalizerModeByVersion`, `equalizer`, `customEqualizer`, `customEq*` are **identical on all 112 shared IDs**. Only `063C10` (OPPO Enco X2) `equalizerMode` differs: 16.7.0 has 3 modes (`0→9, 1→6, 2→8`), Data has 4 (adds `{protocolIndex:3, modeType:10}`).
- Root-level: `leAllFilterFunctions` identical (16 items); `diagnosisList` 66 in 16.7.0 vs 67 in Data and **different content** (16.7.0 lacks `OnePlus Open Buds`, which Data has, and lacks `OPPO Enco Buds3s`, which 16.9.0/Data-era lists add; 3 shared items have different payloads, order differs); `txMusicCollectUrl` absent in 16.7.0, present in Data; top-level `versionCode 16007000` is in Data only.
- **Conclusion on Data's origin:** the shared `versionCode 16007000` is **not** evidence that `Data/DeviceModels.json` came from this `com.oplus.melody` 16.7.0 export build. 16.7.0 has 25 fewer models, global `btDelayReport` app lists instead of China app lists, no `OnePlus Open Buds`, and older capability values than Data. **Hypothesis (medium-high confidence):** Data was extracted from a **China/ColorOS `com.oplus.melody` build** (probably the 16.8.1 build cited in `Data/EqModeNames.json:3`) whose whitelist carried `versionCode 16007000`; the APKMirror `com.oplus.melody` "Wireless Earphones" bundles here are the export flavour (`buildType=release, flavorRegion=export, flavorProduct=pall`, `//from: melody_app_export`).
- **Other `Data/*.json`:** `Data/EqModeNames.json` (Chinese, source `com.oplus.melody (16.8.1) method Q9/w;->d(Context,int,String) + resource strings`; modeType 0–40) is not bundled as a file in either APK. The app's own EQ-label logic lives in `DisplayContentUtils.d`: 16.7.0 has **40 cases (modeType 1–40)** — matching Data's range (0 = caller fallback; 16.9.0 adds modeType 41) — with the same 37 remaining cases as 16.9.0; 16.7.0 labels differ from `Data/EqModeNames.en.json` (which is a translation of the Chinese 16.8.1 table) in wording/semantics on most modeTypes, exactly like 16.9.0 does for 1–40. Without a 16.8.1 APK, the Chinese labels cannot be verified further. `Data/EqModeNames.de.json`, `.ru.json`, `.en.json` are translations ("Translated from OppoPodsManager.EqModeNames.json") and not app artefacts.

**3. Key-function / touch / notable capability deltas vs 16.9.0.**
- On the 112 shared entries, all touch/key flags and values are **identical** between 16.7.0 and 16.9.0 (`control`, `callControl`, `musicControl`, `controlList`, `longPressType`, `supportPinch`, `clickTakePic`, `clickTakePicNew`, `tapLevelSetting`, `longPressVolume`, `spyTap`, `voiceWake`); no `keyFunction` key in either (0 entries); both have 96 distinct function keys. Only aggregate counts rise in 16.9.0 because of the 2 added models: `control` 79→80, `callControl` 46→47, `clickTakePic` 79→81. The only capability-schema addition 16.7.0→16.9.0 is `06E010` `equalizerModeByVersion` (modeType 41, `minAppVersion 16009000`), paired with the new modeType 41 label.
- `defaultColor`: identical 9 entries/values in 16.7.0, 16.9.0 and Data.

**Rule and verdict.**
- User rule: adopt 16.7.0 only if it yields **more** models than 114; otherwise adopt the 114-model 16.9.0 catalog. **16.7.0 yields 112 (fewer, strict subset) → adopt the 114-model `com.oplus.melody` 16.9.0 catalog.**
- **Maximum verified coverage across the supplied apps:** **114 whitelist models** (OPPO 57, OnePlus 31, realme 26) from `com.oplus.melody` 16.9.0, which strictly contains 16.7.0 (112) and is a superset of `com.heytap.headset` 116.9.0 IDs (82; `06F450` is the only export entry missing from 16.7.0). Counting Realme Link's non-whitelist RUS UI configs adds 5 IDs not in melody 16.9.0 (`062812`, `064412`, `065052`, `065852`, `067C52`) = **119 distinct modelIds with some official config**, but only 114 have named whitelist records/capabilities (`067C52` has no name anywhere; the other 4 names come only from Data). Coverage of Data's 137: 112 via 16.7.0/16.9.0 whitelist + 4 more via Realme RUS = **116/137**; **21/137** have no supplied-app record. Confidence: high on all extraction/comparison counts; medium-high on the China-build hypothesis for Data.

---

## Detailed findings

### 1. `com.oplus.melody` 16.7.0 bundle identity

| Item | Value |
|---|---|
| Supplied file | `com.oplus.melody_16.7.0-16007000_1arch_7dpi_24lang_d5c2eedf6686459d52c814a609cca0ce_apkmirror.com.apkm` (13,916,319 B) |
| APKM `info.json` | `pname=com.oplus.melody`, `versioncode=16007000`, `release_version=16.7.0`, `post_date=2026-05-29 07:25:13`, `min_api=31`, `arches=[arm64-v8a]`, 24 languages, 7 dpis |
| APKM contents | `base.apk` (16,642,297 B) + 32 `split_config.*.apk` splits (7 density + 1 ABI + 24 language) |
| `base.apk` decode | `apktool.yml:14-16` `versionCode: 16007000`, `versionName: 16.7.0`; manifest line 1 package `com.oplus.melody`; manifest lines 368-371 `versionCommit=2748ed6`, `versionDate=260521`, `versionCode=16007000`, `ColumbusPublishVersion=16.7.0` |
| Signing | No `META-INF/*.RSA/.SF`; APK Signing Block: v2 `0x7109871a` and v3 `0xf05368c0` both carry DER cert 1,007 B SHA-256 `b0a9bbfc05eee5e7d0a2c97c030586e15bb3301152078f54473bb82df6d8c818` (same cert as 16.9.0); also `0x6dff800d`, `0x2146444e`, padding |
| Splits scan | 32 splits: only `resources.arsc`/locale/density UI assets; **no whitelist, no dex**; base assets 28 files; base `res/raw/` 20 entries |

### 2. Asset path, loader and crypto verification (16.7.0)

- `res/values/public.xml:9428` — `<public type="raw" name="melody_app_whitelist" id="0x7f100004" />`; APK entry `res/raw/melody_app_whitelist.json` (stored, 9,452 B, SHA-256 `a7fc36cf…4901a`); decoded `res/raw/melody_app_whitelist.json` hash matches the ZIP entry.
- `smali/H6/a.smali` (`AppBuildConfig.kt`): line 67 uses `0x7f100004`; line 95 `AppBuildConfig(buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131755012)`.
- First supplier: `smali/C7/e.smali` (synthetic `LC7/e;`, handles both suppliers): line 87 `Lcom/oplus/melody/common/util/N;->b(Context)[B` (RepackagingDetector key); line 155 `0x7f100004`; line 160 `Resources.openRawResource`; line 174 `whitelist/a;->o(InputStream,[B)`; line 190 `compatToContent()`; line 195 `Lcom/oplus/melody/common/util/M;->i(MelodyApplication)`; line 203 `setVersionCode(...)`; lines 208/240 add `0x5f5e100` only for `com.heytap.headset`. Second supplier branch in the same class: `melody-model-whitelist/encrypted.gz` line 42, `whitelist.json` line 352, `encrypted.tmp` line 393, decrypt line 549, `compatToContent` line 565.
- `smali/com/oplus/melody/common/util/N.smali` — `.source "RepackagingDetector.java"`; same methods/lines as 16.9.0's `W`: `a([B)` 39, `b(Context)` 222, `c(Context)` 430, `d(Context)` 651, `e(Context)` 891, `g(File)` 1281.
- `smali/com/oplus/melody/model/repository/whitelist/a.smali` — `.source "WhitelistRepositoryServerImpl.kt"`; ctor 155; decrypt `o(InputStream,[B)` 1272; cache key `r()` 1704 (`melody-model-settings`/`whitelistSecretKey` 1729); `handleMessage` 2371; `m(String)` 3545 with **`refreshWhitelist: IGNORE export` line 3562** (cloud refresh disabled here too).
- Decrypt run: blob 9,452 B, IV `acb81575c1327ffb4515ac1c`, key `b0a9bbfc…c818` → 9,424 B GZIP → 172,083 B JSON (`{"//from":"melody_app_export","//transferEncoding":"gzip","whiteList":[...`), SHA-256 `d4a47824e9b66b83063985bfcecbd2f4d0154e17cfb054582b83cddc2f9fb170`.

### 3. 16.7.0 payload statistics

- Root keys: `//from` = `melody_app_export`, `//transferEncoding` = `gzip`, `whiteList` (112), `leAllFilterFunctions` (16), `diagnosisList` (66). No `versionCode`, `compatWhiteList`, `txMusicCollectUrl`.
- 112 unique IDs; brands OPPO 56, OnePlus 31, realme 25; types T1 55, T2 41, O1 2, N 14; `minVersion` 4001000 … 16007000 (`06F010` OPPO Enco Air4s, `052052` realme Buds Wireless 6 ANC, `067452` realme Buds T500 Pro Harry Potter Edition at 16007000).
- Entry field counts: `id`, `name`, `brand`, `type`, `supportSpp` (true 106 / false 6), `uuid`, `minVersion`, `function` all 112; `rssi` 111; `children` 12; `supportRlmDeviceFunction` 25; `protocolType` 25 (all value `1`; absent 87); `btDelayReport` 9; `podsVersion` 85; `opsPodsVersion` 22; `heyMelodyVersion` 3 (`068010` OPPO Enco Buds2 Pro 14000000, `064814` OnePlus Buds V 14002000, `068810` OPPO Enco Air 3i 14004000); `defaultColor` 9 (same 9 IDs/values as 16.9.0 and Data).
- 96 distinct `function` keys; `keyFunction` absent (0).

### 4. 16.7.0 vs `Data/DeviceModels.json` (137 entries, `versionCode 16007000`)

ID relation: common 112; only-16.7.0 none; only-Data 25 (`065C14`, 15 odd-ID legacy realme/DIZO/speakers, 5 realme TWS, 4 RUS-only realme): `050412`, `060812`, `060C12`, `061412`, `061812`, `062812`, `064412`, `065052`, `065852`, `065C14`, `1B5374`, `3D59CF`, `49074B`, `693878`, `8CD10F`, `A5FD66`, `BA5D56`, `C1E2B1`, `C70A6D`, `C70A6E`, `C70A6F`, `C70A70`, `C70A75`, `E3009F`, `F85450`.

| Equality class (112 shared) | Entries | IDs / notes |
|---|---|---|
| Fully identical JSON entry | 8 | `050414`, `050810`, `060412`, `061010`, `061C14`, `062C10`, `068414`, `068814` |
| Top-level diff only | 2 | `050410`, `050010` — only `rssi` (16.7.0 60/60 vs Data 50/50); `function` identical |
| Function diff only | 90 | e.g. `052052`, `062414`, `062010`, `064010`, `06C010`, `063C14`, `06F010`, `063C10`, … |
| Both top-level and function diff | 12 | `066414`, `068810`, `067014`, `06D810`, `064814`, `066814`, `06C810`, `06E010`, `068010`, `06C410`, `067414`, `06E810` |

Aggregate field diffs (112 shared):
- Top-level: `rssi` 2 (values), `btDelayReport` 9 (values differ; global vs China app package lists), `heyMelodyVersion` 3 (16.7.0 only), `opsPodsVersion` 3 (16.7.0 only). No other top-level field differs (`name`, `brand`, `type`, `uuid`, `minVersion`, `podsVersion`, `children`, `supportSpp`, `protocolType`, `supportRlmDeviceFunction`, `defaultColor` all equal).
- `function`: 102 IDs differ; 10 IDs have identical `function` objects (the 8 exact + `050410` + `050010`). Same per-key diff table as 16.9.0 vs Data (listed in `## Answer`): `customDress` 78, `fastDiscovery` 63, `control` 29, `autoSwitchLink` 25, `inBoxStatus` 14, `dolbyAtmos` 11, `wearDetection` 10, `feedback` 9, `introductionGuideList` 9, `meetingAssistant` 9, `voiceWake` 9, `autoBTBond` 8, `gameSoundMutexes` 8, `aiSummary` 7, `gameSoundList` 7, `spyTap` 7 (16.7.0 only), `longPressType` 6, `spineHealth` 6 (16.7.0 only), `showTurnAutoSwitchOnDialog` 3, `aiTranslateCompat` 2 (16.7.0 only), `firmwareDiscovery` 2, `gameEqPkgList` 2, `gameEqualizer` 2, `voiceCommand` 2, `aiSummaryToneSource` 1, `controlList` 1, `diagnostic` 1 (16.7.0 only), `equalizerMode` 1, `findDevice` 1, `gameMode` 1, `honorWall` 1 (16.7.0 only), `incomingCallControl` 1, `voiceCommandItems` 1.
- EQ/ANC: 0 diffs for `noiseReductionMode`, `noiseReductionUIVersion`, `equalizerModeCompat`, `equalizerModeByVersion`, `equalizer`, `customEqualizer`, `customEq*`; 1 diff for `equalizerMode` (`063C10`: 16.7.0 3 modes `0→9, 1→6, 2→8`; Data adds `{protocolIndex:3, modeType:10}`).
- Names: 0 diffs vs Data (all 112 same). `btDelayReport` same 9 IDs both sides (`067414`, `06E810`, `06C810`, `067014`, `06E010`, `06D810`, `06C410`, `066414`, `066814`), different package lists (16.7.0/16.9.0 global: e.g. `com.google.android.youtube`, `com.instagram.android`, `com.facebook.katana`, `com.zhiliaoapp.musically`, `com.mxtech.videoplayer.ad`; Data China: e.g. `com.ss.android.ugc.aweme`, `tv.danmaku.bili`, `com.smile.gifmaker`, `com.tencent.qqlive`, `com.qiyi.video`, `com.youku.phone`, `com.ss.android.article.video`).
- Root: `leAllFilterFunctions` identical (16); `diagnosisList` 66 (16.7.0) vs 67 (Data): Data has `OnePlus Open Buds` (absent in 16.7.0 and 16.9.0), 16.7.0 lacks `OPPO Enco Buds3s` (present in 16.9.0), 3 shared items differ, order differs; `txMusicCollectUrl` absent in 16.7.0.

### 5. 16.7.0 vs 16.9.0 (114 entries)

- Common 112; only-16.7.0 none; only-16.9.0 `067852` (realme TechLife Buds T500 Pro, realme, T2, minVersion 16008000, functions 3: `clickTakePic`, `findDevice`, `rlmMoreFunction`) and `06F450` (OPPO Enco Buds3s, oppo, T2, minVersion 16009000, 23 functions incl. `control`, `callControl`, `clickTakePic`, `equalizerMode`, `findDevice`).
- Brand counts: 16.7.0 oppo 56 / OnePlus 31 / realme 25; 16.9.0 oppo 57 / OnePlus 31 / realme 26. Types: 16.7.0 T1 55, T2 41, O1 2, N 14; 16.9.0 T1 55, T2 43, O1 2, N 14.
- Order: 16.9.0's list is 16.7.0's list with the two new IDs inserted (positions 14 and 46 in 0-based index: `06F450`, `067852`); all other order preserved.
- Entry equality: 107/112 structurally identical. Non-equal 5: 4 names (`051C52`, `052052`, `067052`, `067452` renamed to TechLife/Z3/HP Ed in 16.9.0) and `06E010` (`equalizerModeByVersion` added in 16.9.0: `{protocolIndex:1, modeType:41, minFirmVersion:130, minAppVersion:16009000, summaryId:10, tag:3, order:5}`).
- Root: `leAllFilterFunctions` identical (16); `diagnosisList` 66 vs 67 (16.9.0 adds `OPPO Enco Buds3s` entry at index 61; all 66 shared items identical); `whiteList` 112 vs 114.

### 6. EQ mode names: 16.7.0 vs 16.9.0 vs Data

- `DisplayContentUtils` (`.source "DisplayContentUtils.java"`; method `d(Context,int,String)`):
  - 16.7.0: `smali_classes2/A8/P.smali`, method at lines 591-1447, packed switch at line 1404 → **40 cases (modeType 1..40)**; strings `melody_ui_equalizer_original` "Original sound" (line 1320), `melody_ui_equalizer_pure_voice` "Serenade" (line 1324), `melody_ui_equalizer_default` "Default" (line 1298).
  - 16.9.0: `smali_classes2/l8.1/s.smali`, method 609-1483, switch line 1439 → **41 cases (modeType 1..41)**; strings `original` "Nature Balance" (1314), `pure_voice` "Clear Vocals" (1318), `crisp_transparent` "Clear & crisp" (1283).
  - heytap 116.9.0: identical to 16.9.0 mapping (report 10).
- 16.7.0 vs 16.9.0 mapping differences (4): case 1 alternate label "Original sound"→"Nature Balance" (resource `melody_ui_equalizer_original`); case 14 "Serenade"→"Clear Vocals" (resource `melody_ui_equalizer_pure_voice`); case 22 "Original sound"→"Nature Balance"; case 41 exists only in 16.9.0 (`melody_ui_equalizer_crisp_transparent`, "Clear & crisp"). The other 37 cases are identical (resource names + default English values), including the conditional overrides on modeTypes 1–3 (`OPPO Enco R`, `OPPO Enco Air2`, `function.equalizer==2`) and 4 (`OPPO Enco R`).
- vs Data: `Data/EqModeNames.json` (source `com.oplus.melody (16.8.1) Q9/w->d + resource strings`; Chinese; keys 0–40) is not a file in either APK. 16.7.0's 40-case range matches Data's maximum modeType 40 (modeType 0 = caller "Default" fallback), whereas 16.9.0 adds modeType 41. 16.7.0's English default labels differ from `Data/EqModeNames.en.json` (a translation of the Chinese 16.8.1 table) on most modeTypes in the same way as 16.9.0 does for 1–40 (e.g. Data 1–4 "Balanced (Default)"/"Deep Sea Bass"/"Bright & Crisp"/"Bright & Airy" vs 16.7.0 default labels "Classic"/"Dynamic bass"/"Clear vocals"/"Clear"; Data 18–24 "Mellow Rich Sound"/"Clear Vocals"/"Call Quality"/"Rich Vocals"/"Pure Original"/"Dynamic & Lively"/"Pure Vocals Enjoy" vs 16.7.0 "Reno Featured (Dawn)"/"Hans Zimmer Soundscape Tuning"/"Natural Inspiration"/"Reno Featured (Sunrise Glow)"/"Original sound"/"Punchy"/"Spacious"). The Chinese/16.8.1 mapping cannot be verified without a 16.8.1 APK; the 16.7.0 build predates modeType 41 and cannot supply labels for it.

### 7. Key-function / touch / capability notes

- 16.7.0 and 16.9.0 share the same 96 function keys and the same touch/key flags on all 112 shared entries; no `keyFunction` key in either.
- Aggregate touch-flag counts: `control` 79 (16.7.0) vs 80 (16.9.0); `callControl` 46 vs 47; `clickTakePic` 79 vs 81; `clickTakePicNew` 3 vs 3; `musicControl` 1 vs 1; `controlList` 3 vs 3; `longPressType` 8 vs 8; `supportPinch` 6 vs 6; `tapLevelSetting` 1 vs 1; `longPressVolume` 1 vs 1; `spyTap` 7 vs 7; `incomingCallControl` 0 vs 0; `voiceWake` 7 vs 7. The rises come from the two new models (`06F450` adds `control`, `callControl`, `clickTakePic`; `067852` adds `clickTakePic`, `findDevice`, `rlmMoreFunction`).
- `defaultColor`: 9 entries, identical IDs/values across 16.7.0, 16.9.0 and Data (`060410` 0, `060810` 0, `061010` 1, `060412` 1, `062C10` 1, `050410` 0, `050010` 0, `050810` 0, `050414` 2).
- `protocolType`: 16.7.0 25×`1` (absent 87); 16.9.0 26×`1` (absent 88); Data 34×`1` + 15×`2` (absent 88; all `2`s are the odd-ID Data-only legacy realme entries).

### 8. What this means for Data's provenance and the adoption decision

- The 137-entry `Data/DeviceModels.json` is **not reproduced by any of the four supplied apps** (heytap 116.9.0 82; melody 16.7.0 112; melody 16.9.0 114; Realme Link RUS 31 configs). 16.7.0 (the versionCode twin) is a strict subset of the Data ID set (112/137) and a strict subset of 16.9.0's whitelist by IDs; its content differs from Data in the same wide set of capability flags as 16.9.0 does, and its region-specific `btDelayReport` lists are global rather than China.
- **Hypothesis (medium-high confidence):** Data came from a **China/ColorOS `com.oplus.melody` 16.8.x build** (likely 16.8.1, per `Data/EqModeNames.json`), whose embedded/exported whitelist carried `versionCode 16007000`, 137 entries (including 25 models not in the global export builds) and China app package delay lists. Testing this requires a China `com.oplus.melody` 16.8.1 APK; no such file is in the workspace.
- **Decision under the user's rule:** 16.7.0 gives 112 models, not more than 114 → **adopt the `com.oplus.melody` 16.9.0 114-model catalog** as the largest verified independent catalog. It has 114 named whitelist entries (57 OPPO, 31 OnePlus, 26 realme), includes all 82 `com.heytap.headset` 116.9.0 IDs, and adds 2 models (`067852`, `06F450`) and a few updates over 16.7.0/16.8-era data. If Realme Link RUS is used as secondary data only, 119 distinct modelIds have some official config (114 + 5 RUS-only), but the whitelist coverage is 114. The 25-model gap against `Data/DeviceModels.json` cannot be closed from the supplied apps; 21 of those 25 have no supplied-app record at all, 4 (all realme TWS) have only Realme Link UI configs.
- Licence notes remain as in reports 01/10: decrypted whitelists and RUS JSONs are proprietary OPPO/realme data; do not commit raw extracted outputs to the public repo; keep them in `%TEMP%` and commit only sanitised notes or a WinMelody-authored normalised catalog after a licence decision.

---

## Open questions / evidence still needed

1. **China/ColorOS `com.oplus.melody` 16.8.1 APK (or any 16.8.x build):** decrypt its whitelist with the same signing-cert-hash → AES-256-GCM → GZIP method and compare against `Data/DeviceModels.json` (137 entries, `versionCode 16007000`, 25 extra IDs incl. `065C14 OnePlus Open Buds`, China `btDelayReport` package lists). This is the decisive test of Data's origin; the supplied export 16.7.0 and 16.9.0 builds both fail to reproduce it.
2. **Origin of the 25 Data-only entries:** 21 have no supplied-app record (15 odd-ID `protocolType=2` legacy realme/DIZO entries, 5 older realme TWS, `065C14 OnePlus Open Buds`); 4 have Realme Link RUS UI configs only. Are they from the China 16.8.1 whitelist, Realme Link's cloud `device/whitelist` (`api/v3|v4/device/whitelist`), or an OppoPodsManager addition?
3. **China vs export whitelist difference:** confirm whether `com.oplus.melody` 16.7.0/16.9.0 China builds ship a different (larger, China-region) embedded whitelist than the export "Wireless Earphones" APKMirror bundles examined here. If so, the China 16.9.0 build might yield more than 114 models and could change the adoption answer under the same rule.
4. **EQ labels for modeType 41 and Chinese localisation:** 16.7.0 has no case 41; 16.9.0 has case 41 ("Clear & crisp" in default English). If WinMelody adopts the 114-model 16.9.0 catalog and keeps localised EQ labels, pick either the 16.9.0 resource table (41 cases) or verify the Chinese 16.8.1 labels from an actual 16.8.1 APK.
5. **Parity/product decision:** adopting the 114-model 16.9.0 catalog drops 25 Data entries and changes capability flags on 102 of 112 shared entries vs Data (same deltas as listed); this is a deliberate trade-off under the user's rule, not a silent swap.

---

## Sources

### Supplied artefact (repo root, read-only)
- `com.oplus.melody_16.7.0-16007000_1arch_7dpi_24lang_d5c2eedf6686459d52c814a609cca0ce_apkmirror.com.apkm` (13,916,319 B) — extracted to `%TEMP%\opencode\apps\melody167\`; decoded with apktool 2.9.3 to `%TEMP%\opencode\apps\apktool_melody167\`.
  - `info.json`: `pname=com.oplus.melody`, `versioncode=16007000`, `release_version=16.7.0`, `post_date=2026-05-29 07:25:13`, `min_api=31`, `arches=[arm64-v8a]`.
  - `apktool_melody167/apktool.yml:9-16`: minSdk 31, targetSdk 36, `versionCode: 16007000`, `versionName: 16.7.0`.
  - `apktool_melody167/AndroidManifest.xml:1` package `com.oplus.melody`; `:368-371` `versionCommit=2748ed6`, `versionDate=260521`, `versionCode=16007000`, `ColumbusPublishVersion=16.7.0`.
  - `apktool_melody167/res/values/public.xml:9428` — `raw melody_app_whitelist` id `0x7f100004`.
  - APK ZIP entry `res/raw/melody_app_whitelist.json` — stored, 9,452 B, SHA-256 `a7fc36cf3e6bf907bd9d9daffbb863592b70f6a26562a298b0a931cd4254901a`; identical to `apktool_melody167/res/raw/melody_app_whitelist.json`.
  - `apktool_melody167/smali/H6/a.smali:67,95` — `0x7f100004`; `AppBuildConfig(buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131755012)`.
  - `apktool_melody167/smali/C7/e.smali:42,87,155,160,174,190,195,203,208,240,352,393,549,565` — cert key `N.b`, raw id `0x7f100004`, `openRawResource`, `whitelist/a;->o`, `compatToContent`, `M.i`, `setVersionCode`, `com.heytap.headset`/`0x5f5e100` branch; cache branch `encrypted.gz`/`whitelist.json`/`encrypted.tmp`.
  - `apktool_melody167/smali/com/oplus/melody/common/util/N.smali` — `.source "RepackagingDetector.java"`; `a([B)` 39, `b(Context)` 222, `c(Context)` 430, `d(Context)` 651, `e(Context)` 891, `g(File)` 1281.
  - `apktool_melody167/smali/com/oplus/melody/model/repository/whitelist/a.smali` — `.source "WhitelistRepositoryServerImpl.kt"`; ctor 155; decrypt `o(InputStream,[B)` 1272; key `r()` 1704 (`whitelistSecretKey` 1729); `handleMessage` 2371; `m(String)` 3545 with `refreshWhitelist: IGNORE export` 3562.
  - `apktool_melody167/smali_classes2/A8/P.smali` — `.source "DisplayContentUtils.java"`; `d(Context,int,String)` 591-1447; packed switch at 1404 (40 cases). `apktool_melody167/res/values/strings.xml:1298,1320,1324` — `melody_ui_equalizer_default` "Default", `melody_ui_equalizer_original` "Original sound", `melody_ui_equalizer_pure_voice` "Serenade".
  - Splits `split_config.*.apk` (32: 7 density + 1 ABI + 24 language) — scanned: only `resources.arsc`/locale or density assets; no whitelist, no dex.
- `com.oplus.melody_16.9.0-16009000_1arch_7dpi_24lang_19832e4e38b4f1bfda0f3c3010dee652_apkmirror.com.apkm` — report 10 baseline; decoded `%TEMP%\opencode\apps\apktool_melody\` (`res/raw/melody_app_whitelist.json` 9,537 B, SHA-256 `79bf176b…`; `DisplayContentUtils` in `smali_classes2/l8.1/s.smali:609-1483`, 41 cases; strings `original` "Nature Balance" line 1314, `pure_voice` "Clear Vocals" line 1318, `crisp_transparent` "Clear & crisp" line 1283).
- `com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` — baseline from report 01/10 (82 entries, `res/30.json`).
- `com.realme.link_5.8.811.2814-530214_2arch_7dpi_13feat_852df7e0948209ee0cc7442fc9039607_apkmirror.com.apkm` — Realme Link RUS modelId set from report 10 (`assets/headsetRusConfig/`, 31 distinct non-empty modelIds; `classes38.dex` cloud `api/v3|v4/device/whitelist`).
- Decrypted outputs (temporary, untracked): `%TEMP%\opencode\apps\certs\melody167_whitelist.json` (172,083 B, SHA-256 `d4a47824e9b66b83063985bfcecbd2f4d0154e17cfb054582b83cddc2f9fb170`) and `melody167_whitelist_blob.bin` (9,452 B, SHA-256 `a7fc36cf…4901a`); cert DER `melody_v2_cert.der` (SHA-256 `b0a9bbfc…c818`, shared by 16.7.0 and 16.9.0). Only aggregate statistics are reported above.

### Workspace files used for comparison
- `D:\WinMelody\Data\DeviceModels.json` — 137 entries; top-level `leAllFilterFunctions` 16 (line 2), `txMusicCollectUrl` (line 68), `diagnosisList` 67 (line 69), `whiteList` 137 (line 4022), `versionCode 16007000` (line 15058); SHA-256 `7E3C6C3A67E1F36344F23D182D1A49C5762A8933C436FF41E57420E688DF7986`.
- `D:\WinMelody\Data\EqModeNames.json:1-4` — source `com.oplus.melody (16.8.1) method Q9/w;->d(Context, int, String) + resource strings`; mapping keys 0–40 (Chinese). `Data/EqModeNames.en.json:3`, `.de.json:3`, `.ru.json:3` — translated from OppoPodsManager's base table.
- `.scratch/winmelody/research/01-device-catalog-reconstruction-from-heymelody.md` — baseline heytap 116.9.0 analysis and Data provenance notes.
- `.scratch/winmelody/research/10-supplied-app-catalog-extraction-and-comparison.md` — 16.9.0 and Realme Link extraction, comparison method, counts.
- `D:\WinMelody\Core\Models\DeviceProfileLoader.cs:43-67` — reads top-level `whiteList` (usable with the decrypted 16.7.0/16.9.0 payloads once normalised).

### URLs
- None fetched or contacted. Only local artefacts above were used.
