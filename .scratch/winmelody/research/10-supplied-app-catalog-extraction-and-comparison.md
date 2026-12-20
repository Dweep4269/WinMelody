# Supplied App Catalog Extraction and Comparison

Follow-up research for ticket 10 (local research report, sanitised for public tracking — aggregate facts and identifiers only; no raw decrypted catalog dumps, no binaries, no user paths).

## Answer

**What the three supplied apps contain (proven, high confidence):**

| Supplied app | Package / version | Embedded catalog artefact | Decrypted result | Entries |
|---|---|---|---|---|
| `com.heytap.headset` 116.9.0 (baseline, re-checked) | `com.heytap.headset`, versionName `116.9.0`, versionCode `116009000`, meta `versionCode=16009000` | `res/raw/heymelody_app_whitelist` (id `0x7f110007`; APK entry `res/30.json`, 7,086 B) — AES-256-GCM + GZIP JSON | 102,363 B; `//from: heymelody_app_export`; old-style `compatWhiteList`; `versionCode: 0` | **82** (OPPO 52, OnePlus 30, realme 0) |
| `com.oplus.melody` 16.9.0 (APKM) | `com.oplus.melody`, versionName `16.9.0`, versionCode `16009000`, meta `versionCode=16009000`, same `versionCommit=55ee1af` / `versionDate=260723` | `base.apk` → `res/raw/melody_app_whitelist.json` (id `0x7f100004`, stored uncompressed, 9,537 B) — same AES-256-GCM + GZIP JSON scheme, key = SHA-256 of APK signing cert | 174,149 B; `//from: melody_app_export`; new-style `whiteList` + `leAllFilterFunctions` (16) + `diagnosisList` (67); no `versionCode` in file (runtime `16009000`) | **114** (OPPO 57, OnePlus 31, **realme 26**) |
| `com.realme.link` 5.8.811.2814 (APKM) | `com.realme.link`, versionName `5.8.811.2814`, versionCode `530214` | **No OPPO-style whitelist.** `base.apk` → `assets/headsetRusConfig/` = 34 plaintext JSON RUS/UI-config files (opaque Base64-like filenames, `androidConfig.modelId` inside) | Not encrypted; different schema (`androidConfig`, `productAttr`, `viewItems`, `headsetOtaConfig`, …) | **31 distinct non-empty `modelId`s** (all realme-series PIDs) + 1 empty-`modelId` file + 2 duplicate-ID files; no names/brand/version/NC/EQ index tables |

- **`com.oplus.melody` 16.9.0 is the key find.** Its `base.apk` bundles a full 114-entry OPPO-schema whitelist, including 26 realme entries. It contains **all 82** IDs of the `com.heytap.headset` 116.9.0 export whitelist plus **32 more** (26 realme + 6 OPPO/OnePlus). Decryption is the report-01 method: 12-byte IV prefix → AES-256-GCM → GZIP → JSON; the 32-byte key is the SHA-256 of the APK signing certificate DER (taken from the APK Signing Block v2/v3; the app falls back to `PackageManager` signatures because there is no v1 `META-INF/*.RSA`, fingerprint `b0a9bbfc05eee5e7d0a2c97c030586e15bb3301152078f54473bb82df6d8c818`). The 32 config splits carry only language/dpi/abi `resources.arsc`/assets — the whitelist is only in `base.apk`.
- **`com.realme.link` 5.8.811 does not carry a mergeable earbud catalog.** It has no whitelist resource; its offline earbud data is the 34 RUS (remote UI/feature config) JSONs, which cover 31 distinct realme modelIds (29 also in `Data/DeviceModels.json`, 26 also in melody 16.9.0, 0 in heytap 116.9.0). Its real product list/whitelist is cloud-side (`DeviceWhiteListApi`, `api/v3/device/whitelist`, `api/v4/device/whitelist` strings in `classes38.dex`), not embedded. The RUS schema has UI items/feature flags and key actions but no display names, brand, whitelist type, minVersion/uuid/RSSI, `defaultColor`, `noiseReductionMode`/`equalizerMode` protocol-index tables, so it cannot be merged 1:1 into `WhitelistConfigDTO` entries; at best it is a secondary cross-check for the 29 overlapping realme PIDs (and 5–7 feature/key-action facts).

**Comparison with `Data/DeviceModels.json` (137 entries, `versionCode 16007000`; proven):**
- **Melody 16.9.0 vs Data:** 112 shared IDs, **2 melody-only** (`067852` realme TechLife Buds T500 Pro, minVersion 16008000; `06F450` OPPO Enco Buds3s, minVersion 16009000), **25 Data-only**. Only **8 of 112** shared entries are exactly identical. ANC mode lists and EQ-compat lists are identical for all 112 shared IDs; only `063C10` differs in `equalizerMode` (Data has an extra modeType 10 / protocolIndex 3) and `06E010` differs in `equalizerModeByVersion` (melody adds modeType 41 at minAppVersion 16009000). The big deltas are capability flags: Data has `customDress` on 78 more IDs, `autoSwitchLink` 25, `inBoxStatus` 14, `dolbyAtmos` 11, `wearDetection` 10, `feedback` 9, `meetingAssistant` 9, `autoBTBond` 8, `gameSound*` 7–8, `aiSummary` 7, `spineHealth` only on fewer IDs; melody has `spyTap` 7, `honorWall` 1, `aiTranslateCompat` 2, and `fastDiscovery` differs on 63 IDs (Data 136 vs melody 78). Four realme models are renamed to TechLife branding; `defaultColor` is identical (same 9 IDs and values); `leAllFilterFunctions` is identical; `diagnosisList` has 67 items with 63 identical.
- **`Data/DeviceModels.json` is not reproduced by any supplied app.** 112 of its 137 IDs are covered by melody 16.9.0; 4 more (`062812`, `064412`, `065052`, `065852`) appear only as Realme Link RUS configs (not whitelist entries); **21 Data entries appear in none of the three supplied apps** — 15 odd-format legacy realme/DIZO entries (`3D59CF`, `F85450`, `E3009F`, `8CD10F`, `BA5D56`, `1B5374`, `C1E2B1`, `C70A6D`, `693878`, `49074B`, `C70A75`, `A5FD66`, `C70A6E`, `C70A6F`, `C70A70`; all `protocolType=2`, `minVersion=4001000`, `fastDiscovery` only), 5 realme TWS (`050412`, `060812`, `060C12`, `061412`, `061812`) and OnePlus Open Buds (`065C14`).
- **Hypothesis (medium-high confidence):** `Data/DeviceModels.json` is an older sibling of melody 16.9.0's embedded whitelist — a `com.oplus.melody` 16.7/16.8-era build with whitelist `versionCode 16007000` (137 entries) that was later edited to 114 entries (25 removed, 2 added) in 16.9.0. Evidence: same list order for most shared IDs (37 index inversions across 112), same `defaultColor` set, same ANC/EQ protocol lists, same `leAllFilterFunctions`, and `Data/EqModeNames.json` cites `com.oplus.melody (16.8.1)`. **The exact 137-entry set is not verifiable from the supplied apps; it requires a `com.oplus.melody` 16.7.x/16.8.x APK (or the specific source build).**

**Verdicts.**
1. **114-model authoritative catalog including realme from supplied `com.oplus.melody` 16.9.0: YES** (high confidence). It is a newer whitelist (`16009000`-era) in the same `WhitelistConfigDTO`/`WhiteList` schema and decrypts cleanly with the same method; it is 112/137 of Data plus 2 new models, but loses 25 Data models.
2. **Exact 137-model catalog equivalent to `Data/DeviceModels.json` from the three supplied apps: NO** (high confidence). 21 IDs have no counterpart and 4 more have only schema-incompatible Realme Link UI configs.
3. **Realme Link RUS as a catalog merge source: NO for whitelist entries; minor secondary value only** (high confidence on schema; see §6). It shares 29 modelIds with Data but lacks names/brand/whitelist fields and uses Realme Link's own UI-tree model.
4. **What is still missing:** a `com.oplus.melody` 16.7.x/16.8.x APK carrying the `versionCode 16007000` whitelist (probably 16.8.1, given `EqModeNames.json`), or an authoritative source for the 15 odd-ID legacy realme/DIZO entries and the 5 older realme TWS entries. The licence caveats from report 01 still apply: extracted whitelists are proprietary OPPO/HeyTap/realme data; keep decrypted outputs untracked and do not paste raw dumps into the public repo.

---

## Detailed findings

### 1. Supplied artefacts and identity

| Supplied file (repo root) | Size | Type | `info.json` / manifest evidence |
|---|---|---|---|
| `com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` | 15,047,752 B | APK | package `com.heytap.headset`; `apktool.yml`: versionCode `116009000`, versionName `116.9.0`; decoded manifest meta: `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`, `versionDate=260723`, `versionCommit=55ee1af` |
| `com.oplus.melody_16.9.0-16009000_1arch_7dpi_24lang_19832e4e38b4f1bfda0f3c3010dee652_apkmirror.com.apkm` | 13,243,606 B | APKM (ZIP of `base.apk` + 32 config splits + `info.json`) | `info.json`: `pname=com.oplus.melody`, `versioncode=16009000`, `release_version=16.9.0`, `post_date=2026-08-13`, `arches=[arm64-v8a]`, `min_api=31`; `base.apk` apktool.yml lines 14-16 `versionCode: 16009000`, `versionName: 16.9.0`; decoded `AndroidManifest.xml` lines 363-366: `versionCommit=55ee1af`, `versionDate=260723`, `versionCode=16009000`, `ColumbusPublishVersion=16.9.0` |
| `com.realme.link_5.8.811.2814-530214_2arch_7dpi_13feat_852df7e0948209ee0cc7442fc9039607_apkmirror.com.apkm` | 136,865,677 B | APKM (`base.apk` 170,408,931 B + 22 splits + `info.json`) | `info.json`: `pname=com.realme.link`, `versioncode=530214`, `release_version=5.8.811.2814`, `post_date=2026-10-08`, `min_api=26`; `base.apk` manifest string pool contains `versionName=5.8.811.2814`; manifest mentions `base,realmeHeadset` |

All extraction was done read-only from repo-root copies into `%TEMP%\opencode\apps\`; no repo file was modified except creating this report. Network was not used to fetch or upload anything.

### 2. `com.heytap.headset` 116.9.0 baseline re-check

Re-ran the report-01 result: APK entry `res/30.json` (7,086 B, SHA-256 `7558092f…f3ee3`) decrypts with key = SHA-256 of the v1/v2/v3 signing cert (`49:bd:5f:8f:…:50:3c:8e:3e`, DER 831 B) and the embedded 12-byte IV to 7,058 B GZIP → 102,363 B JSON (`//from: heymelody_app_export`, `compatWhiteList` 82, `whiteList` 0, `versionCode` 0). Brand split OPPO 52, OnePlus 30, realme 0. No change from report 01; full code path and references are in `.scratch/winmelody/research/01-device-catalog-reconstruction-from-heymelody.md`.

### 3. `com.oplus.melody` 16.9.0 extraction

**Bundle layout.** The APKM has `base.apk`, 32 `split_config.*.apk` splits (7 density + 1 ABI + 24 language), `info.json`, `icon.png`, `APKM_installer.url` (33 APKs total). Scanning all 32 splits: each contains only localized/density `resources.arsc` and UI assets (no `res/raw` whitelist, no dex except base); the catalog lives only in `base.apk`.

**Signing.** `base.apk` has no v1 `META-INF/*.RSA/.SF` entries; APK Signing Block pairs: v2 `0x7109871a`, v3 `0xf05368c0` (both carry DER cert, 1,007 B, SHA-256 `b0a9bbfc05eee5e7d0a2c97c030586e15bb3301152078f54473bb82df6d8c818`), plus `0x6dff800d`, `0x2146444e`, padding. Because v1 is absent, `RepackagingDetector`'s `META-INF` path finds nothing and the app uses the `PackageManager` signature-bytes fallback, i.e. the same certificate hash used here.

**Asset path and loader (melody 16.9.0 smali, decoded temporarily with apktool 2.9.3):**
- `res/values/public.xml:9263` — `<public type="raw" name="melody_app_whitelist" id="0x7f100004" />`; APK entry `res/raw/melody_app_whitelist.json` (stored/uncompressed, 9,537 B, SHA-256 `79bf176b7b3239bdf833ec724cabea4912140e98d32135be00cd7f876a451c0d`).
- `smali/r6.1/a.smali` (`AppBuildConfig.kt`): line 67 uses `0x7f100004`; line 95 toString `AppBuildConfig(buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131755012)` (`2131755012 = 0x7f100004`).
- `smali/com/oplus/melody/common/addon/a.smali` (first supplier): line 175 `W.b(Context)` (cert key); line 239 loads `0x7f100004`; line 244 `Resources.openRawResource`; line 258 `whitelist/a;->o(InputStream,[B)` (decrypt); line 274 `WhitelistContentDO.compatToContent()`; line 279 `V.h(MelodyApplication)`; line 287 `setVersionCode(...)`; lines 292/324/332 add `0x5f5e100` only when package is `com.heytap.headset` (so for `com.oplus.melody` runtime `versionCode = 16009000`).
- `smali/com/oplus/melody/common/util/W.smali` (`RepackagingDetector.java`): same structure as report 01's `T` — `a([B)` 39, `b(Context)` 222, `c(Context)` 430, `d(Context)` 651, `e(Context)` 891 (lspatch check), `g(File)` 1281.
- `smali/com/oplus/melody/model/repository/whitelist/a.smali` (`WhitelistRepositoryServerImpl.kt`): constructor 173-501 combines supplier `Lcom/oplus/melody/common/addon/a;` (raw resource) with `Ll7/d;` (cache) via `LF8/h` wrapped in `com/oplus/melody/model/repository/earphone/L;`; decrypt `o(InputStream,[B)` line 1345 (AES/GCM/GZIP/Gson); cache key `r()` line 1777 (`melody-model-settings` / `whitelistSecretKey` at 1802); `handleMessage` 2444; **`m(String)` at 3723 logs `refreshWhitelist: IGNORE export` at line 3740** — so cloud refresh is disabled in this 16.9.0 build too. Cache supplier `smali/l7/d.smali`: `melody-model-whitelist/encrypted.gz` line 42, legacy `whitelist.json` 1158, `encrypted.tmp` 1199.
- `V.h`/`V.p` (`smali/com/oplus/melody/common/util/V.smali`, `p` at 2146) reads `PackageInfo.applicationInfo.metaData["versionCode"]` = `16009000`, confirming the runtime version.

**Decryption verification.** Blob 9,537 B; first 12 bytes = IV `a1707af00a5231484d0ab4d9`; key `b0a9bbfc…c818`; AES-256-GCM decrypt → 9,509 B starting `1f8b` (GZIP) → inflate → 174,149 B JSON, SHA-256 `2d6b0ca94fad1bdc3a95a91c8487052861b88ab36fce50494df9d44933e9e670`; head `{"//from":"melody_app_export","//transferEncoding":"gzip","whiteList":[...`.

**Payload statistics (melody 16.9.0):**
- Root keys: `//from` (`melody_app_export`), `//transferEncoding` (`gzip`), `whiteList` (114), `leAllFilterFunctions` (16), `diagnosisList` (67). No `versionCode`, no `compatWhiteList`, no `txMusicCollectUrl`.
- 114 unique IDs; brands OPPO 57, OnePlus 31, realme 26; types T1 55, T2 43, N 14, O1 2; `minVersion` 4001000 … 16009000 (newest `06F450` OPPO Enco Buds3s 16009000, `067852` realme TechLife Buds T500 Pro 16008000).
- Entry fields: `id`, `name`, `brand`, `type`, `supportSpp` (true 108 / false 6), `uuid` (all 114), `rssi` (113), `minVersion`, `function` (all), `children` (12), `supportRlmDeviceFunction` (26), `protocolType` (26× value 1; absent 88), `btDelayReport` (9), `podsVersion` (86), `opsPodsVersion` (22), `heyMelodyVersion` (3), `defaultColor` (9).
- `Function` keys with counts (sample): `control` 80, `clickTakePic` 81, `findDevice` 87, `fastDiscovery` 78, `autoFirmwareUpdate` 73, `equalizer`/`equalizerMode` 68/70, `multiDevicesConnect` 47, `callControl` 47, `noiseReductionMode` 41, `functionGuide` 41, `wearDetection` 35, `customDress` 12, `dolbyAtmos` 68, `spatialTypes` 45, `spatialVip` 9, `spyTap` 7, `honorWall` 1, `aiTranslate` 22, `aiTranslateCompat` 2, `gameSoundList` 8, `spineHealth` 11, `voiceWake` 7, `byKey`-style touch flags: `supportPinch` 6, `longPressType` 8, `clickTakePicNew` 3; **no `keyFunction` key**.
- `defaultColor` entries and values match Data exactly: `060410` 0, `060810` 0, `061010` 1, `060412` 1, `062C10` 1, `050410` 0, `050010` 0, `050810` 0, `050414` 2.

### 4. `com.realme.link` 5.8.811.2814 inspection

**Bundle layout.** APKM contains `base.apk` (170.4 MB, 7,020 entries, 40 dex files ≈ 107.5 MB, 233 JSON files mostly under `assets/`) and 22 splits: density/ABI config splits plus feature doubles `split_realmeBracelet*`, `split_realmeLinkStore`, `split_vendorIdoBand*`, `split_vendorLifesenseWatch*`, `split_vendorRyeexWatch*`, `split_vendorTouchGWatch*`. The vendor splits carry watch/band capability files (`assets/ls_deviceCapability.json`, `assets/watch_saturn_device_capability.json`, bracelet `ls_config.json`, `cities_and_time_zones.json`) — no earbud whitelist. `base.apk` signing: no v1 entries; v2/v3 cert DER 1,007 B SHA-256 `eb8d65ac4944a775c9995855d0ec61ef53c1eee12db3588057f80e0f27623bb7`.

**No OPPO/whitelist artefact.** `res/raw/` (28 entries) contains only audio, Lottie JSON and keep rules; no `whitelist` string appears in resource paths; a scan of `assets/*.json/xml/dat` outside `headsetRusConfig` for `modelId`/`equalizer`/`whitelist`/`defaultColor` found only unrelated WebView/Tuya module configs (`assets/webcontainer_app_module.json`, `assets/module_app.json`). `assets/device.dat` (241 B) is a 3-entry name/type list (`realme Band`, `realme Buds Air`, `realme51.`); `assets/evaluate_device_config.json` (701 B) is a single third-party watch sample (`Deeprio Vidaa Max`). No decryption was needed.

**Embedded earbud data: `assets/headsetRusConfig/` (34 files, 4,139–11,352 B each).**
- Filenames are opaque Base64-like tokens (e.g. `dn4PRxdiX3hn…`, some with `==` padding); their decoded bytes are non-printable, no readable modelId. Content is **plaintext JSON** (starts `{\n    "androidConfig": …`). `androidConfig.modelId` inside each file gives the model key.
- 34 files → 32 non-empty files + 1 file with empty `modelId` + 2 modelIds appearing twice: `065052` appears twice with different content (5,975 B vs 5,880 B), `066452` appears twice with identical content (same SHA-256). Distinct non-empty modelIds: **31**.
- ModelIds (31): `050812`, `050C12`, `051412`, `051812`, `051C52`, `052052`, `061012`, `061C12`, `062012`, `062412`, `062812`, `063012`, `063412`, `063812`, `063C12`, `064012`, `064412`, `064812`, `064C12`, `065052`, `065452`, `065852`, `065C12`, `066012`, `066452`, `066812`, `066C12`, `067052`, `067452`, `067852`, `067C52`.
- All non-empty files: `sdkVendor=VENDOR_TL`; `productAttr.deviceType` TYPE_NECK for 6 files (051C52, 052052, 050C12, 050812, 051412, 051812), TYPE_TWS otherwise; the empty-id file uses `sppUUIDType=TYPE_SELF_PROTOCOL`.
- **Schema:**
  - `androidConfig` (always): `modelId`, `sdkVendor`, `sppUUIDType`, `delaySppConnect` (34), `supportMyDevice` (30), `sppCmdInterval` (15), `needGetEqAfterSet` (11).
  - `productAttr` (always): `deviceType`, `noiseControlProtocol`, `pullSwitchProtocol` (34 each), `operationGuide` (29), `singleHeadsetBasic` (28), `registerAllNotifyAtOnce` (22), `spatialAudioConflictHighQualitySound` (8), `customEqFreq` (2 files, value `[100,170,400,4300,9500,12000]`). No colour keys (0/34 files mention colour); no brand/name fields.
  - `viewItems` (always): UI tree of items (`itemType` 1,125 occurrences; `subItems` 249; `keyAction` 194, each with `actionType` + `optionValues` 194 and `optionNoiseValues` 40; `supportRegions` 29; `minSupportVersion` 4). Frequent item types: `ITEM_ACTION_LONG_CLICK_1S` 65, `ITEM_ACTION_DOUBLE_CLICK` 61, `ITEM_ACTION_TRI_CLICK` 61, `GROUP_SOUND_EFFECT` 34, `ITEM_GAME_MODE` 34, `ITEM_SOUND_ENHANCE` 33, `ITEM_KEY_SETTING` 33, `ITEM_SOUND_EFFECT_CONFIG` 30, `GROUP_KEY_LEFT`/`GROUP_KEY_RIGHT` 28 each, `ITEM_NOISE_REDUCTION`/`ITEM_NOISE_CLOSE`/`ITEM_NOISE_TRANSPARENT` 23 each, `ITEM_3D_SOUND_EFFECT` 22, `ITEM_FIND_PHONE` 22, `ITEM_DOLBY_ATMOS` 17, `ITEM_AI_TRANSLATE` 8, `ITEM_ACTION_SINGLE_CLICK` 7, etc.
  - Optional: `headsetDetectConfig` (25 files), `headsetOtaConfig` (34), `statusDisplayConfig` (9), `canUploadLog` (33).
  - Key/touch data is expressed as `keyAction.actionType` (`ITEM_ACTION_SINGLE_CLICK`, `DOUBLE_CLICK`, `TRI_CLICK`, `LONG_CLICK_1S`) with `optionValues` (e.g. `VALUE_PLAY_PAUSE`, `VALUE_NEXT_SONG`, `VALUE_NOISE_REDUCTION`, …) — a UI/action schema, not the OPPO `control` bitmask + protocol index model.
- **Where the real catalog comes from (app code strings, `classes37.dex`/`classes38.dex`):** RUS manager/API/model classes `com.realme.iot.common.rus.RusManager`, `...api.rus.RusApi`/`RusApiHelper`, `...model.rus.headset.HeadsetRusConfig`, `HeadsetAndroidConfig`, `HeadsetAttr`, `KeyAction`, `MyDeviceRus`; strings `loadAssetRusConfigs`, `fetchHeadsetRusConfig`, `getHeadsetRusConfig`, `getModelIdWithColorId` (colour suffix handling in code), `initDeviceFileMap`. In `classes38.dex`: `DeviceWhiteListApi` / `DeviceWhiteListApiHelper`, endpoints `api/v3/device/whitelist`, `api/v4/device/whitelist`, and `getDeviceWhiteList`, `getWhiteDeviceListFromServer`, `fetchProductListFromServer`, `fetchProductListFromLocalCached`, `refreshWhiteList`, `ProductList`. So Realme Link's device/product list is fetched from its cloud and cached; the embedded RUS JSONs are the fallback per-model UI/feature configs, not a whitelist with names. No network calls were made.
- **Caveat on string matching:** Realme Link's 40 dex files contain many 6-hex RGB colour constants; several of Data's odd legacy IDs (e.g. `3D59CF`, `8CD10F`, `C70A6D`) also occur as strings there, so a raw string match in dex is **not** evidence that Realme Link knows those devices. No conclusion about 15 odd-ID origins is drawn from those hits.

### 5. Overlap between Realme Link RUS modelIds and the whitelists

- RUS 31 modelIds: **29 in Data**, 26 in melody 16.9.0, 0 in heytap 116.9.0. Not in Data: `067852`, `067C52`. Not in melody 16.9.0: `062812`, `064412`, `065052`, `065852`, `067C52` (all 26 melody realme IDs are in RUS).
- Data's realme entries = 49: 29 covered by RUS configs, 20 not (15 odd-ID legacy + 5 realme TWS `050412`, `060812`, `060C12`, `061412`, `061812`).
- `067852` (RUS + melody 16.9.0, not Data) is realme TechLife Buds T500 Pro; `067C52` is in RUS only and has no name/capability record anywhere in the supplied apps.

### 6. Cross-catalog comparison (aggregate)

| Metric | heytap 116.9.0 | melody 16.9.0 | Data (`DeviceModels.json`) |
|---|---|---|---|
| Source schema marker | `//from: heymelody_app_export`; `compatWhiteList` | `//from: melody_app_export`; `whiteList` | plain `WhitelistContentDO` dump; `whiteList` |
| Entries | 82 | 114 | 137 |
| Brands | oppo 52, OnePlus 30, realme 0 | oppo 57, OnePlus 31, realme 26 | oppo 56, OnePlus 32, realme 49 |
| Types | T1 44, T2 32, N 4, O1 2 | T1 55, T2 43, N 14, O1 2 | T1 64, T2 48, N 19, O1 3, S 3 |
| `minVersion` range | 4000000 … 16009000 | 4001000 … 16009000 | 4001000 … 16007000 |
| File `versionCode` / runtime | `0` → runtime `116009000` | absent → runtime `16009000` | `16007000` |
| `heyMelodyVersion` / `opsPodsVersion` / `podsVersion` | 57 / 57 / 57 | 3 / 22 / 86 | 0 / 19 / 109 |
| `protocolType` | absent (0) | `1`×26 | `1`×34, `2`×15 (all 15 odd-ID legacy realme/DIZO/speakers) |
| `supportSpp` true/false/absent | 82/0/0 | 108/6/0 | 114/6/17 |
| `defaultColor` | 3 (all 0) | 9 (same as Data) | 9 |
| `leAllFilterFunctions` / `diagnosisList` / `txMusicCollectUrl` | absent / absent / absent | 16 / 67 / absent | 16 / 67 / present |
| `children` | 11 | 12 | 12 |
| `equalizerModeByVersion` entries | 4 | 4 | 4 |

**Pairwise set relations (proven):**
- heytap 82 vs melody 114: all 82 shared, 0 heytap-only, 32 melody-only (26 realme + 6 OPPO/OnePlus: `050010`, `050414`, `050810`, `060412`, `061010`, `062C10`). **0 entries exactly identical**: export uses old vocabulary (`gameMode` on 64, `heyFindDevice` on 58, `hideFromUIList` on 30, `gameModeList` 2, `firmwareDiscovery` 2); melody uses newer (`dolbyAtmos` 64, `clickTakePic` 62, `diagnostic` 61, `findDevice` 56, `functionGuide` 37, `aiTranslate` 22, `spineHealth` 11, `spatialVip` 9, `voiceWake` 7, `leFilterFunctions` 5, `zenMode` 2, etc.; `control` support bitmasks differ on 36 IDs, `fastDiscovery` on 37). So heytap 116.9.0's 82-entry list is an export-flavour subset whose entries were separately generated in the old schema.
- melody 114 vs Data 137: 112 shared, 2 melody-only (`067852`, `06F450`), 25 Data-only; 8/112 identical.
- heytap 82 vs Data 137: 81 shared, 1 heytap-only (`06F450`), 56 Data-only; 0/81 identical.

**Melody vs Data diffs in detail (112 shared IDs):**
- Top-level field diffs: `name` 4 (realme renames), `btDelayReport` 9 (values differ), `heyMelodyVersion` 3 (melody only), `opsPodsVersion` 3 (melody only), `rssi` 2.
- `function` key diffs by ID count (Data-only diff direction unless noted): `customDress` 78, `fastDiscovery` 63 (33 key-only Data + 30 value diffs), `control` 29 (all value/bitmask diffs), `autoSwitchLink` 25, `inBoxStatus` 14, `dolbyAtmos` 11, `wearDetection` 10, `feedback` 9, `introductionGuideList` 9, `meetingAssistant` 9, `voiceWake` 9, `autoBTBond` 8, `gameSoundMutexes` 8, `aiSummary` 7, `gameSoundList` 7, `spyTap` 7 (melody only), `longPressType` 6, `spineHealth` 6 (melody only), `showTurnAutoSwitchOnDialog` 3, `aiTranslateCompat` 2 (melody only), `firmwareDiscovery` 2, `gameEqPkgList` 2, `gameEqualizer` 2, `voiceCommand` 2, `aiSummaryToneSource` 1, `controlList` 1, `diagnostic` 1 (melody only), `equalizerMode` 1, `equalizerModeByVersion` 1 (melody only), `findDevice` 1, `gameMode` 1, `honorWall` 1 (melody only), `incomingCallControl` 1, `voiceCommandItems` 1.
- Total key counts in Data vs melody: `customDress` 98 vs 12; `fastDiscovery` 136 vs 78; `dolbyAtmos` 79 vs 68; `autoSwitchLink` 26 vs 0; `aiSummary` 8 vs 0; `autoBTBond` 8 vs 0; `meetingAssistant` 10 vs 0; `gameSoundList` 15 vs 8; `gameSoundMutexes` 16 vs 8; `feedback` 22 vs 13; `wearDetection` 46 vs 35; `inBoxStatus` 27 vs 11; `spineHealth` 5 vs 11; `spyTap` 0 vs 7; `honorWall` 0 vs 1; `clickTakePic` 80 vs 81; `findDevice` 85 vs 87.
- ANC/EQ data: `noiseReductionMode`, `noiseReductionUIVersion`, `equalizerModeCompat`, `customEqualizer`, `customEq*` are **identical** on all 112 shared IDs. Only `063C10` (OPPO Enco X2) `equalizerMode` differs: Data has 4 modes incl. `{protocolIndex:3, modeType:10}`, melody has 3 (`0→9, 1→6, 2→8`). Only `06E010` (OPPO Enco Clip2) `equalizerModeByVersion` differs: melody has `{protocolIndex:1, modeType:41, minFirmVersion:130, minAppVersion:16009000, summaryId:10, tag:3, order:5}`, Data has none.
- Renames in melody 16.9.0: `051C52` realme Buds Wireless 6 → realme TechLife Buds Z3; `052052` realme Buds Wireless 6 ANC → realme TechLife Buds Z3 ANC; `067052` realme Buds T500 → realme TechLife Buds T500; `067452` realme Buds T500 Pro Harry Potter Edition → realme Buds T500 Pro HP Ed.
- `leAllFilterFunctions` identical (16 items); `diagnosisList` 67 items, 63 exact-identical, 4 changed each side; `txMusicCollectUrl` absent in melody and present in Data.

**Exact-match decay:** only `050414`, `050810`, `060412`, `061010`, `061C14`, `062C10`, `068414`, `068814` are byte-structurally identical between melody 16.9.0 and Data.

### 7. The 25 Data-only entries and coverage

| Group | IDs | Notes |
|---|---|---|
| In Realme Link RUS only (not in melody whitelist) | `062812` realme Buds T110, `064412` realme Buds T01, `065052` realme Buds T200 Lite, `065852` realme Buds T200x | 4; RUS has UI/feature config for them, but no whitelist entry; all `protocolType=1`, minVersion 14003000–15006000 |
| Realme TWS in Data only | `050412` realme Buds Wireless 2S, `060812` realme Buds Air 3, `060C12` realme Buds Q2s, `061412` realme Buds T100, `061812` realme Buds Air 3 Neo | 5; `protocolType=1`, minVersion 4001000, simple `fastDiscovery`(+`customDress` on 3) |
| OnePlus entry in Data only | `065C14` OnePlus Open Buds | 1; `type O1`, minVersion 15006000, 34 function keys; absent from both 16.9.0 apps (possible older/removed entry) |
| Odd-ID legacy realme/DIZO/speakers | `3D59CF`, `F85450`, `E3009F`, `8CD10F`, `BA5D56`, `1B5374`, `C1E2B1`, `C70A6D`, `693878`, `49074B`, `C70A75`, `A5FD66`, `C70A6E`, `C70A6F`, `C70A70` | 15; all `brand=realme`, `protocolType=2`, `minVersion=4001000`, `function={fastDiscovery}` only, types T1/N/S, IDs not matching OPPO's `0xxxxx` PID pattern; names include realme Buds Air/Air Neo/Wireless Pro/Air Pro/Air 2/Air 2 Neo/Wireless 2/Wireless 2 Neo/Q2, Cobble/Pocket/Brick speakers, DIZO Wireless/GoPods D/GoPods |

Coverage of Data's 137 by supplied 16.9.0 apps: **112** via melody whitelist + **4** RUS-only = **116**; **21** have no counterpart in any supplied app. Union of modelIds across the three supplied apps: melody ∪ Data ∪ RUS = 137 + `067852` + `06F450` + `067C52` = **140** distinct IDs (counting `067C52`, which has no name record in any supplied app).

### 8. EQ names, colour, feature flags, key/touch data in the 16.9.0 apps

- **EQ names:** both 16.9.0 apps carry `DisplayContentUtils.d(Context, int, String)` — heytap 116.9.0 `smali_classes3/g9.1/o.smali:609-1483`; melody 16.9.0 `smali_classes2/l8.1/s.smali:609-1483` (1,676-line files, `.source "DisplayContentUtils.java"`). Both have the identical 41-case packed switch (modeType 1..41) mapping to `melody_ui_equalizer_*` / `melody_ui_enco_x_classic` string resources; my parser found **41/41 cases identical in resource names and default English values** across the two apps. Overrides on modeTypes 1–3 for `"OPPO Enco R"`, `"OPPO Enco Air2"` or `function.equalizer==2` (`f(String)`), and modeType 4 for `"OPPO Enco R"`. Compared with `Data/EqModeNames.en.json` (translated from the Chinese table extracted from `com.oplus.melody 16.8.1`), the 16.9.0 table differs on most modeTypes: modeType 41 ("Clear & crisp") is new; modeType 0 ("Default") is only a caller fallback in the table; modes 1–4 have different default/alternate labels (e.g. 16.9.0: "Classic"/"Dynamic bass"/"Clear vocals"/"Clear"; Data: "Balanced (Default)"/"Deep Sea Bass"/"Bright & Crisp"/"Bright & Airy"); 18–24 are reassigned (16.9.0: "Reno Featured (Dawn)", "Hans Zimmer Soundscape Tuning", "Natural Inspiration", "Reno Featured (Sunrise Glow)", "Nature Balance", "Punchy", "Spacious" vs Data: "Mellow Rich Sound", "Clear Vocals", "Call Quality", "Rich Vocals", "Pure Original", "Dynamic & Lively", "Pure Vocals Enjoy"); 26–34, 40 also have different wording/semantics.
- **Colour/defaultColor:** melody 16.9.0 has the same 9 `defaultColor` entries/values as Data; no colour-name strings ("Metallic Blue", "Splendid Silver", "Space Gray") in melody's decoded strings; Realme Link RUS files contain no colour keys (0/34). Colour names still come only from artwork packages/product pages.
- **Key/touch:** melody function keys have the same touch-related flags (`control` 80, `callControl` 47, `supportPinch` 6, `longPressType` 8, `clickTakePic` 81, `clickTakePicNew` 3, `tapLevelSetting` 1, `longPressVolume` 1, `spyTap` 7, `controlList` 3, `musicControl` 1) and still **no `keyFunction` key**. Realme Link RUS expresses key/touch possibilities explicitly via `viewItems[].keyAction` (`actionType` + `optionValues`, 194 objects) but in a different schema and only for 10-key/modern realme models; it has no OPPO control bitmasks or bitmask `support` values.

### 9. Reconstruction assessment

- **Can an authoritative catalog including realme be reconstructed from the supplied apps?**
  - **114-model catalog from `com.oplus.melody` 16.9.0: yes, demonstrated** (decrypted, schema-compatible `whiteList`, 26 realme entries, 2 models newer than Data: `067852`, `06F450`; includes all 82 export IDs). Confidence high.
  - **137-entry `Data/DeviceModels.json` equivalent: no**, not from these three apps (25 Data entries missing from melody 16.9.0; only 4 of those are described by Realme Link RUS and in a different schema; 21 have no supplied-app record). Confidence high.
  - **Which app version is still needed:** a `com.oplus.melody` build with whitelist `versionCode 16007000` / 137 entries — most likely 16.7.x or the 16.8.1 build cited by `Data/EqModeNames.json` (hypothesis; the 16.9.0 build has `16009000`/114 entries). Testing it is the same procedure: extract base.apk, locate `res/raw/melody_app_whitelist*` (or equivalent id from `AppBuildConfig`), key = SHA-256 of signing cert DER, AES-256-GCM (12-byte IV prefix) + GZIP.
- **Can Realme Link be merged?** Not as whitelist entries. Its embedded RUS JSONs are UI/feature/action configs keyed by `modelId`; they lack display names, brand, whitelist type, versions, uuid/RSSI, `defaultColor`, noise-reduction/EQ protocol-index tables. They could only be used as a secondary validation source for 29 Data realme IDs (e.g. confirm which have noise control, 3D/Dolby audio, AI translation, key actions) or as a lead to the realme cloud `device/whitelist` API (not offline, not tested).
- **Parity impact if WinMelody adopts melody 16.9.0's 114-entry whitelist:** gains all 82 export models + 6 older OPPO/OnePlus + 26 realme, plus newer `dolbyAtmos`/`findDevice`/`clickTakePic`/`spyTap` flags and updated `063C10`/`06E010` EQ entries; loses 25 legacy realme/OnePlus entries from Data and reverts several Data feature flags (e.g. `customDress` 98→12, `autoSwitchLink` 26→0, `fastDiscovery` 136→78, `feedback` 22→13, `inBoxStatus` 27→11, `wearDetection` 46→35, `aiSummary`/`meetingAssistant`→0); returns 2 features (`spyTap` 7, `honorWall` 1). The payload is new-schema `whiteList`, so WinMelody's `DeviceProfileLoader` can read it once decrypted/normalised; top-level `versionCode` is absent and `txMusicCollectUrl` is missing.

### 10. Provenance / licence notes (not legal advice)

- Everything decrypted here is proprietary third-party data (OPPO/HeyTap `com.heytap.headset` and `com.oplus.melody`; realme Link RUS configs). Independent extraction removes reliance on OppoPodsManager's GPL file copies but does not grant rights to OPPO/realme data, and raw decrypted whitelists must not be committed to the public repo (`AGENTS.md`, `NOTICE`, ADR-0001).
- The melody 16.9.0 payload is closer in schema to WinMelody's ported `Data/DeviceModels.json` than the export 116.9.0 payload (which is old `compatWhiteList` format), but replacing Data with it would be a content regression for 25 models and 20+ feature keys; any adoption should be a conscious product/licence decision, not a silent swap.

---

## Open questions / evidence still needed

1. **Obtain `com.oplus.melody` 16.7.x or 16.8.x APK** (e.g. the 16.8.1 build cited in `Data/EqModeNames.json`) and run the same cert-hash → AES-GCM → GZIP extraction; check whether its embedded whitelist has 137 entries and `versionCode 16007000`, and whether it matches `Data/DeviceModels.json` field-for-field. This is the decisive test for the origin of the 137-model file.
2. **Origin of the 15 odd-ID legacy realme/DIZO entries (`protocolType=2`)** and the 5 older realme TWS entries not in melody 16.9.0: are they from an older `com.oplus.melody`/HeyMelody whitelist, from a realme Link cloud `device/whitelist` response, or a curated OppoPodsManager addition? The RUS schema has no place for them, and raw 6-hex string hits in Realme Link dex are unreliable (colour constants).
3. **Realme Link cloud catalog:** `DeviceWhiteListApi` (`api/v3/device/whitelist`, `api/v4/device/whitelist`) appears to be the real product list source; whether it returns names/IDs/features and whether it is accessible without account/login is unknown and was not tested (no network use).
4. **OnePlus Open Buds `065C14`:** present only in Data among supplied apps; confirm whether it is a valid model outside the OPPO whitelist or a data error.
5. **Model `067C52`:** present only in Realme Link RUS (`androidConfig.modelId`), absent from Data/melody/export; identify which product it is (not needed for the 137-model parity, but it is an unexplained realme-side ID).
6. **Which target catalog WinMelody wants:** 114-entry melody 16.9.0 (newer, realme included, 25 legacy models dropped) vs exact 137-entry Data parity (needs 16.7/16.8 APK). Also whether Realme Link RUS may be used as a non-authoritative cross-check for realme feature presence.
7. **EQ labels:** decide whether WinMelody will use the 16.9.0 `DisplayContentUtils` table (41 cases, English strings from the 16.9.0 resources) or keep the older `Data/EqModeNames*.json`; labels differ materially for modeTypes 18–24, 26–34 and 40, and 41 is new.

---

## Sources

### Supplied artefacts (repo root, read-only)
- `com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` — baseline; decoded in `%TEMP%\opencode\apktool_out` / `apktool_res`; details and line references in `.scratch/winmelody/research/01-device-catalog-reconstruction-from-heymelody.md`.
- `com.oplus.melody_16.9.0-16009000_1arch_7dpi_24lang_19832e4e38b4f1bfda0f3c3010dee652_apkmirror.com.apkm` — `info.json` (pname `com.oplus.melody`, versioncode `16009000`, release_version `16.9.0`, post_date `2026-08-13`, min_api `31`); `base.apk` (18,323,540 B; SHA-256 prefix `92bfb20a771e571f`); extracted to `%TEMP%\opencode\apps\melody\`; decoded with apktool 2.9.3 to `%TEMP%\opencode\apps\apktool_melody\`.
  - `apktool_melody/apktool.yml:9-16` (minSdk 31, targetSdk 36, versionCode 16009000, versionName 16.9.0).
  - `apktool_melody/AndroidManifest.xml:1` (package `com.oplus.melody`), `:363-366` (`versionCommit=55ee1af`, `versionDate=260723`, `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`).
  - `apktool_melody/res/values/public.xml:9263` — `raw melody_app_whitelist` id `0x7f100004`.
  - APK ZIP entry `res/raw/melody_app_whitelist.json` — stored (compress type 0), 9,537 B, SHA-256 `79bf176b7b3239bdf833ec724cabea4912140e98d32135be00cd7f876a451c0d`; identical to `apktool_melody/res/raw/melody_app_whitelist.json`.
  - `apktool_melody/smali/r6.1/a.smali:3,67,95` — `AppBuildConfig.kt`; `0x7f100004`; `AppBuildConfig(buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131755012)`.
  - `apktool_melody/smali/com/oplus/melody/common/addon/a.smali:175,239,244,258,274,279,287,292,324,332` — cert key `W.b`, `0x7f100004`, `openRawResource`, `whitelist/a;->o`, `compatToContent`, `V.h`, `setVersionCode`, `com.heytap.headset`/`0x5f5e100` branch.
  - `apktool_melody/smali/com/oplus/melody/common/util/W.smali` — `.source "RepackagingDetector.java"`; methods a/b/c/d/e/g at lines 39/222/430/651/891/1281.
  - `apktool_melody/smali/com/oplus/melody/model/repository/whitelist/a.smali` — `.source "WhitelistRepositoryServerImpl.kt"`; ctor 173-501 (`Lcom/oplus/melody/common/addon/a;`, `Ll7/d;`, `LF8/h`, `earphone/L;`); decrypt `o(InputStream,[B)` 1345; cache key `r()` 1777 (`melody-model-settings` 1781, `whitelistSecretKey` 1802); `handleMessage` 2444; `m(String)` 3723 with `refreshWhitelist: IGNORE export` 3740.
  - `apktool_melody/smali/l7/d.smali:42,1158,1199` — `melody-model-whitelist/encrypted.gz`, `whitelist.json`, `encrypted.tmp`.
  - `apktool_melody/smali/com/oplus/melody/common/util/V.smali:2146` — `p(Context)` reads `applicationInfo.metaData["versionCode"]`; `h(MelodyApplication)` returns it.
  - `apktool_melody/smali_classes2/l8.1/s.smali` — `.source "DisplayContentUtils.java"`, method `d(Context,int,String)` 609-1483, 41-case switch at 1439; `apktool_melody/res/values/strings.xml:1292` (`melody_ui_equalizer_default` = `Default`) and other `melody_ui_equalizer_*` labels.
  - `apktool_melody/smali/com/oplus/melody/common/data/WhitelistConfigDTO$Function.smali` — field list (118 fields; includes `aiTranslateCompat`, `spyTap`, `honorWall`, `noiseReductionMode`, `equalizerMode*`, `control`, `supportPinch`, `longPressType`, etc.; no `keyFunction`).
  - Splits `split_config.*.apk` (32: 7 density + 1 ABI + 24 language) — scanned: only `resources.arsc`/locale or density assets; no whitelist, no dex.
- `com.realme.link_5.8.811.2814-530214_2arch_7dpi_13feat_852df7e0948209ee0cc7442fc9039607_apkmirror.com.apkm` — `info.json` (pname `com.realme.link`, versioncode `530214`, release_version `5.8.811.2814`, post_date `2026-10-08`, min_api `26`); `base.apk` 170,408,931 B, 7,020 entries, 40 dex; extracted to `%TEMP%\opencode\apps\realme\`.
  - `base.apk` `AndroidManifest.xml` (binary, 206,544 B) string pool contains `versionName=5.8.811.2814`; `assets/headsetRusConfig/` 34 JSON files (4,139–11,352 B), extracted to `%TEMP%\opencode\apps\realme_rus\`.
  - `res/raw/` 28 files (audio/Lottie/keep rules, no whitelist); `assets/device.dat` (241 B); `assets/evaluate_device_config.json` (701 B); `assets/webcontainer_app_module.json` and `assets/module_app.json` (only asset JSONs matching modelId/equalizer/whitelist keywords, unrelated).
  - `classes37.dex` strings: `loadAssetRusConfigs`, `fetchHeadsetRusConfig`, `getHeadsetRusConfig`, `getModelIdWithColorId`, `initDeviceFileMap`, `headsetRusConfig/`, `HeadsetRusConfig`, `RusManager`, `KeyAction`; `classes38.dex` strings: `api/v3/device/whitelist`, `api/v4/device/whitelist`, `DeviceWhiteListApi`, `DeviceWhiteListApiHelper`, `getDeviceWhiteList`, `getWhiteDeviceListFromServer`, `fetchProductListFromServer`, `fetchProductListFromLocalCached`, `refreshWhiteList`, `ProductList`. Dex string scans done in `%TEMP%\opencode\apps\realme_dex\`.
  - Splits: `split_realmeBracelet*`, `split_realmeLinkStore`, `split_vendorIdoBand*`, `split_vendorLifesenseWatch*` (`assets/ls_deviceCapability.json`), `split_vendorRyeexWatch*` (`assets/watch_saturn_device_capability.json`), `split_vendorTouchGWatch*`, density/ABI splits — no earbud catalog.
- Decrypted outputs (temporary, untracked): `%TEMP%\opencode\wl\whitelist.json` (baseline heytap 116.9.0, 102,363 B, SHA-256 `8a73f955…d63c`); `%TEMP%\opencode\apps\certs\melody_whitelist.json` (melody 16.9.0, 174,149 B, SHA-256 `2d6b0ca94fad1bdc3a95a91c8487052861b88ab36fce50494df9d44933e9e670`); cert DERs `%TEMP%\opencode\apps\certs\melody_v2_cert.der`, `realme_v2_cert.der`. Only aggregate statistics are reported above.

### Signing certificates (APK Signing Block v2/v3)
- heytap 116.9.0: DER 831 B, SHA-256 `49bd5f8f3f687aa3c71e79d570034455d68945c3ec45bb5f186169b8503c8e3e` (matches v1 `META-INF/ANDROID.RSA` from report 01).
- melody 16.9.0: DER 1,007 B, SHA-256 `b0a9bbfc05eee5e7d0a2c97c030586e15bb3301152078f54473bb82df6d8c818` (v2 and v3 blocks both carry it; key for whitelist decryption).
- realme Link 5.8.811.2814: DER 1,007 B, SHA-256 `eb8d65ac4944a775c9995855d0ec61ef53c1eee12db3588057f80e0f27623bb7` (not used for any embedded encrypted catalog; RUS JSONs are plaintext).

### Workspace files used for comparison
- `D:\WinMelody\Data\DeviceModels.json` — 137 `whiteList` entries; root keys `leAllFilterFunctions` 16 (line 2), `txMusicCollectUrl` (line 68), `diagnosisList` 67 (line 69), `whiteList` 137 (line 4022), `versionCode 16007000` (line 15058); SHA-256 `7E3C6C3A67E1F36344F23D182D1A49C5762A8933C436FF41E57420E688DF7986`.
- `D:\WinMelody\Data\EqModeNames.json:1-4` — source `com.oplus.melody (16.8.1) method Q9/w;->d(Context, int, String) + resource strings`; `Data/EqModeNames.en.json:3` — translated from OppoPodsManager's table.
- `D:\WinMelody\Core\Models\DeviceProfileLoader.cs:43-67,190-338` — reads top-level `whiteList`, entry `function`, `equalizerMode*` (no `txMusicCollectUrl`/`leAllFilterFunctions`/`diagnosisList` use).
- `.scratch/winmelody/research/01-device-catalog-reconstruction-from-heymelody.md` — prior baseline findings (heytap 116.9.0 crypto/key/resource details, 137-entry Data analysis, licence notes).
- `AGENTS.md`, `NOTICE`, `docs/adr/0001-backend-provenance-and-licence-transition.md` — proprietary-material and GPL-3.0 constraints.

### URLs
- None fetched or contacted. Only local artefacts above were used.
