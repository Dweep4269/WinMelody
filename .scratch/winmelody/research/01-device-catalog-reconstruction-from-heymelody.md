# Device catalog reconstruction from HeyMelody

Research ticket: `01 — Device catalog reconstruction from HeyMelody` (local research report; sanitised for public tracking — no raw JSON dumps, no long decompiled excerpts, no APK files).

## Answer

**Where the official export HeyMelody 116.9.0 gets its catalog (proven, high confidence).**
The app does **not** fetch its per-model catalog from a cloud API in this build, and the catalog is **not** a plaintext JSON, SQLite or protobuf file. It is a **bundled, encrypted, GZIP-compressed JSON document** stored as Android raw resource `heymelody_app_whitelist` (resource ID `0x7f110007` = `2131820551`; inside the APK ZIP it is the stored entry `res/30.json`, 7,086 bytes). It is encrypted with **AES-256-GCM** (12-byte random IV prefix), using a 32-byte key equal to the **SHA-256 digest of the APK signing certificate** (DER of `META-INF/ANDROID.RSA`; certificate SHA-256 fingerprint `49:bd:5f:8f:3f:68:7a:a3:c7:1e:79:d5:70:03:44:55:d6:89:45:c3:ec:45:bb:5f:18:61:69:b8:50:3c:8e:3e`). After decryption and GZIP decompression the payload is a Gson-serialised `WhitelistContentDO` (102,363 bytes for the repo-root APK). I reproduced the decryption against the repo-root APK (proof below).

**What 116.9.0 actually bundles (proven).**
The decrypted payload contains `//from: heymelody_app_export`, `compatWhiteList` with **82 entries** (OPPO 52, OnePlus 30, **realme 0**), `whiteList: []`, `versionCode: 0`. At runtime `compatToContent()` moves `compatWhiteList` into `whiteList`, and the repository overwrites `versionCode` with the app's manifest business version (`16009000`, i.e. 16.9.0) plus `100000000` (`0x5f5e100`) for package `com.heytap.headset` → `116009000`.

**Runtime assembly (proven).**
`WhitelistRepositoryServerImpl` (`com.oplus.melody.model.repository.whitelist.a` in the 116.9.0 dex; `sources/q6/f.java` in the 116.5.0 jadx tree) loads two suppliers asynchronously and keeps the one with the higher `versionCode`:
1. the built-in encrypted raw resource (certificate-hash key, above);
2. an optional app-private cache `filesDir/melody-model-whitelist/encrypted.gz` (key = per-install random 32-byte `whitelistSecretKey` in SharedPreferences `melody-model-settings`), with a one-time migration from a legacy plaintext `melody-model-whitelist/whitelist.json`.

In the **export** flavour, **cloud refresh is disabled**: `refreshWhitelist` only logs `refreshWhitelist: IGNORE export`, `MelodyModelManager.d()` is a stub returning `true`, `AppBuildConfig` is `release / export / pall`, and the only writer of `encrypted.gz` in the APK is the legacy plaintext migration. The network DTO `WhitelistInfoDO(downloadUrl, fileName, id, size, version)` exists in the dex but is unreferenced; the Retrofit interface (`SmartHomeIotService`) exposes resource/firmware/personalize endpoints only, no whitelist endpoint. Unknown devices discovered at runtime are added as *provisional* entries in a Room table `provisional_whitelist`, not to the bundled catalog.

**The 137-model `Data/DeviceModels.json` is NOT the 116.9.0 export catalog (proven by comparison; origin inferred).**
`Data/DeviceModels.json` is a `WhitelistContentDO`-shaped JSON with 137 entries (OPPO 56, realme 49, OnePlus 32), `versionCode: 16007000` (16.7.0-era), plus top-level `leAllFilterFunctions` (16), `diagnosisList` (67) and `txMusicCollectUrl`. It shares only 81 IDs with the 82-entry 116.9.0 export bundle; it lacks only `06F450` (minVersion `16009000`, newer than its own `16007000`), adds 56 entries (mostly older OPPO/realme models; 49 realme entries), and differs heavily in feature keys and flags for the shared 81 IDs. **Hypothesis (medium-high confidence):** it originates from the China/ColorOS HeyMelody flavour `com.oplus.melody` around 16.7–16.8 (its own `Data/EqModeNames.json` cites `com.oplus.melody (16.8.1)`; OppoPodsManager's README says the 137 models are "synced from the official app"), not from the export `com.heytap.headset` build.

**Workspace trap (proven).**
The existing `D:\WinMelody\sources\` and `D:\WinMelody\resources\` trees are from **HeyMelody 116.5.0** (`116005000`, business `16005000`, 16.5.0), not 116.9.0: `resources/AndroidManifest.xml` declares `versionName="116.5.0"` and the embedded raw whitelist in `resources/res/raw/heymelody_app_whitelist.json` decrypts (same certificate key) to **80 entries** (missing `06F010` and `06F450`). `sources/kotlin/coroutines/jvm/internal/DebugProbesKt.java:10` names the 116.5.0 APK. The repo-root APK is genuinely 116.9.0 (`116009000` / business `16009000`). I decoded the 116.9.0 APK into a temporary folder for this report; nothing in the repo was modified.

**Verdict on independent regeneration.**
- **Regenerate an 82-model export catalog, the 1..41 EQ-label table and the catalog semantics from the 116.9.0 APK: FEASIBLE and demonstrated (high confidence).** The procedure is mechanical (signing-cert SHA-256 → AES-GCM → GZIP → JSON; modeType→resource mapping from `DisplayContentUtils.d` + `resources.arsc`). It is still OPPO/HeyTap proprietary data, so it is not automatically "clean" for a public repo.
- **Regenerate a byte- or capability-equivalent replacement for the 137-model `Data/DeviceModels.json` from the 116.9.0 APK alone: NOT FEASIBLE (high confidence).** The data is absent from the APK; 56 models (incl. all 49 realme entries) and many capability keys do not exist in the 116.9.0 export whitelist.
- **Regenerate a 137-model equivalent from primary sources generally: CONDITIONAL / NOT YET DEMONSTRATED (medium confidence).** The decisive next test is the official `com.oplus.melody` 16.7/16.8 APK (likely same encrypted-whitelist mechanism) or its cloud whitelist feed; otherwise the gap must be authored from other primary sources/hardware. **Licence caveat (not legal advice):** replacing an OppoPodsManager GPL copy with OPPO's own proprietary whitelist data removes the GPL derivation but not third-party rights, and committing raw decrypted whitelist JSON would conflict with `AGENTS.md` ("never commit or publish proprietary HeyMelody material"). A WinMelody-authored, transformed/normalised catalog is the defensible route, with a licence decision recorded.

---

## Detailed findings

### 1. Artefacts examined and their true versions

| Artefact | What it is | Version evidence |
|---|---|---|
| `D:\WinMelody\com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` | Official export APK, 15,047,752 bytes | `apktool.yml`: `versionCode: 116009000`, `versionName: 116.9.0`, package `com.heytap.headset`; decoded `AndroidManifest.xml` meta-data: `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`, `versionDate=260723`, `versionCommit=55ee1af` |
| `D:\WinMelody\sources\` (7,307 jadx files) | Decompiled Java | **116.5.0**, not 116.9.0: `sources/kotlin/coroutines/jvm/internal/DebugProbesKt.java:10` — `loaded from: com.heytap.headset_116.5.0-116005000_...apk`; jadx classes also differ from 116.9.0 smali names (e.g. `sources/q6/f.java` = `package Q6` vs 116.9.0 `com/oplus/melody/model/repository/whitelist/a`) |
| `D:\WinMelody\resources\` | Decoded resources | **116.5.0**: `resources/AndroidManifest.xml:3-4` `versionCode="116005000"` / `versionName="116.5.0"`; meta-data lines 736-741 `versionDate=260323`, `versionCode=16005000`, `ColumbusPublishVersion=16.5.0`. `resources/res/raw/heymelody_app_whitelist.json` = 6,922-byte ciphertext → 100,438-byte JSON, **80** entries |
| `D:\WinMelody\Data\DeviceModels.json`, `Data/EqModeNames*.json` | Ported dataset | Byte-identical (same SHA-256) to `OppoPodsManager-main/Data/*.json`; `Data/DeviceModels.json` `versionCode: 16007000`, 137 entries (`whiteList` starts line 4022, `versionCode` line 15058) |
| 116.9.0 decode (temporary only: `%TEMP%\opencode\apktool_out`, `apktool_res`) | Smali + resources of repo-root APK | `apktool 2.9.3`; apktool renames a few case-colliding smali folders (`m4.1`, `la.1`, `g9.1`, `s8.1`); the `.class` descriptor in each file is authoritative |

No network resources were fetched for this report; every claim below comes from local artefacts.

### 2. The catalog container: `res/raw/heymelody_app_whitelist`

**Entry point (116.9.0 smali, `smali/m4.1/e.smali`, class `Lm4/e;`, `get()` case `4`):**
- lines 306-318 of `whitelist/a.smali` construct `Lm4/e;-><init>(repo, 4)` as the first `CompletableFuture.supplyAsync` supplier.
- `m4.1/e.smali` lines 272-567 handle case 4:
  - `getResources().openRawResource(0x7f110007)` (line 378) — resolves to `public.xml`: `<public type="raw" name="heymelody_app_whitelist" id="0x7f110007" />`; `C7/a.smali:95` (`AppBuildConfig`, `.source "AppBuildConfig.kt"`) prints `whitelistResId=2131820551` (= `0x7f110007`).
  - key: `Lcom/oplus/melody/common/util/T;->b(Landroid/content/Context;)[B` (line 305).
  - decrypt: `Lcom/oplus/melody/model/repository/whitelist/a;->m(Ljava/io/InputStream;[B)Ljava/lang/Object;` (line 392), cast to `WhitelistContentDO`.
  - post-processing: `WhitelistContentDO.compatToContent()` (line 408); `setVersionCode(S.i(context))` (lines 413-421); if package is `"com.heytap.headset"` add `0x5f5e100` (100,000,000) to `versionCode` (lines 426-466).

**Cipher format (`whitelist/a.smali`, class `com.oplus.melody.model.repository.whitelist.a`, `.source "WhitelistRepositoryServerImpl.kt"`):**
- `m(InputStream, byte[])` lines 1338-1499: reads first 12 bytes as GCM IV, `GCMParameterSpec(128, iv)`, `SecretKeySpec(key, "AES")`, `Cipher.getInstance("AES/GCM/NoPadding")`, wraps `CipherInputStream` in `GZIPInputStream`, parses JSON to `WhitelistContentDO` (Gson).
- `n(FileOutputStream, byte[], File)` lines 1500-1721: mirror writer (random 12-byte IV prefix, AES/GCM, GZIP).
- `o(String)` lines 1722-1769: `new File(context.getFilesDir(), name)`.
- `p()` lines 1770-1922: reads/creates `whitelistSecretKey` (random 32 bytes, Base64) in SharedPreferences `"melody-model-settings"` — the cache key.

**Key derivation (`smali/com/oplus/melody/common/util/T.smali`, `.source "RepackagingDetector.java"`):**
- `b(Context)` lines 222-428: anti-repackaging gate (`e(Context)` checks assets for `lspatch`, string at line 951); then `c(Context)` (lines 430-649) opens the APK file and looks for `META-INF/` + `.RSA`/`.DSA` entries (strings lines 1460/1476/1492), calls `a(byte[])` (lines 39-220), which parses the PKCS#7 with `CertificateFactory.getInstance("X.509")` (line 84), re-encodes the first certificate with `getEncoded()` and returns `SHA-256` (line 184). Fallback `d(Context)` (lines 651-945) hashes `PackageManager` signature bytes. `g(File)` (line 1337+) is the APK-file extractor.
- The key is therefore public (certificate digest), and the "encryption" is tamper-binding / obfuscation, not a secret.

**Direct verification against the repo-root APK:**
1. Extracted APK signing cert via `keytool -printcert -file META-INF/ANDROID.RSA -rfc`: subject `CN=OP, OU=OP, O=OP, L=shenzhen, ST=guangdong`, serial `77dd3510`, SHA-256 `49:bd:5f:8f:3f:68:7a:a3:c7:1e:79:d5:70:03:44:55:d6:89:45:c3:ec:45:bb:5f:18:61:69:b8:50:3c:8e:3e`; DER SHA-256 = hex `49bd5f8f3f687aa3c71e79d570034455d68945c3ec45bb5f186169b8503c8e3e`.
2. Read APK entry `res/30.json` (SHA-256 `7558092f...f3ee3`; identical to apktool's decoded `res/raw/heymelody_app_whitelist.json`): 7,086 bytes; bytes 0-11 = IV `20a097c6c006896eed0a7916`.
3. AES-256-GCM decrypt (JDK `Cipher`, 128-bit tag) → 7,058 bytes with GZIP magic `1f8b`; GZIP inflate → 102,363 bytes JSON:
   - root keys: `//from` = `"heymelody_app_export"`, `//transferEncoding` = `"gzip"`, `compatWhiteList` (82), `versionCode` = 0, `whiteList` (0);
   - first entries include `067410` (OPPO Enco X3), `063C10`, `061410`, …; `063C14` (OnePlus Buds 3) is present; `06F450` (OPPO Enco Buds3s) is present with `minVersion` 16009000; brands: `oppo` 52, `OnePlus` 30.
4. Same procedure on the **116.5.0** file `D:\WinMelody\resources\res\raw\heymelody_app_whitelist.json` (6,922 bytes, IV `c0479ccc38bc42db71fbea3f`) decrypts with the same key to 100,438 bytes JSON with **80** `compatWhiteList` entries (no `06F010`, no `06F450`; 17 shared entries updated between the two builds). This proves both the mechanism and that the existing `resources/` tree is a different build.

**Runtime `versionCode` arithmetic (proven):**
- `smali/com/oplus/melody/common/util/S.smali`: `i(HeyMelodyApplication)` (line 2209) returns cached `S.j`; `q(Context)` (line 2865) populates `S.j` from `PackageInfo.applicationInfo.metaData.get("versionCode")` (manifest meta-data = `16009000`), not from `PackageInfo.versionCode` (`116009000`).
- `m4.1/e.smali` lines 458-466 add `0x5f5e100` when package = `com.heytap.headset`: `16009000 + 100000000 = 116009000`.

### 3. Runtime assembly and the absence of cloud refresh in the export build

**Repository (`whitelist/a.smali`):**
- Constructor `<init>` lines 173-494 builds two supplies: built-in raw resource (above) and cached file (below), combines them (`thenCombine`, `LF8/g` wrapped in `LD7/y`, lines 367-392), logs and publishes (`whenComplete` lines 399-439).
- **Second supplier** `Lla/g;` case 16 (`smali_classes3/la.1/g.1.smali`, `:pswitch_8` lines 438-741; selected from `whitelist/a.smali` lines 326-344):
  - if `filesDir/melody-model-whitelist/whitelist.json` exists → logs `<init> encrypt old file`, encrypts it with `p()` key and `a.n(...)` into `encrypted.tmp` (lines 448-558; constants `encrypted.gz` at line 42, `encrypted.tmp` at 489);
  - reads `filesDir/melody-model-whitelist/encrypted.gz` (line 590), decrypts with `p()` + `a.m(...)` (lines 598-645), applies `compatToContent()` (line 661), returns `WhitelistContentDO` or null.
- **Merge** `smali_classes3/F8/g.smali` private `a(Object,Object)` lines 36-2017: if both non-null, picks the one with larger `versionCode` (`v0.versionCode < v1.versionCode` → take cached, lines 68-110); expands `children` into extra `WhitelistConfigDTO` entries (sets `hideFromUIList = 1`), de-duplicates by `id(name)` and filters by `minVersion` against app version (entry loop from ~297). Built-in carries `116009000`, so a cached file would need a larger value to win; in this APK nothing downloads such a file.
- `j()` lines 3593-3734: loads/returns `WhitelistOutsideSnapshot` from `melody-model-whitelist/outside_snapshot.json` (used for outbound sharing; see below).
- `k(String)` lines 3736-3767: **`refreshWhitelist` is a no-op** — calls `MelodyModelManager.d()` then logs `refreshWhitelist: IGNORE export`.
- `handleMessage(Message)` lines 2545-3560: three cases — (0) unknown device advertisement data (`arg1` productId int, `arg2` name, `arg3` brand, `arg4` BluetoothDevice): derives `pid` via `toProductId`, infers type `T1/T2/O1/O2/N` and brand `OPPO/OnePlus/realme` from PID bits, inserts into Room table `provisional_whitelist` (`ProvisionalWhitelistDao.e`, entities `com.oplus.melody.model.db.K`); (1) `k(String)` (ignored refresh); (2) returns the `LiveData` from `i()`.

**Export flavour stubs (116.9.0 smali):**
- `smali_classes3/J7/b.smali` (`.source "MelodyModelManager.java"`): constructor logs `region: export[...]`, `flavorProduct=pall`; `d()` lines 465-481 returns `true` (stub); `c()/f()` false, `e()/g()` true.
- `smali/C7/a.smali` line 95 (`AppBuildConfig`): `buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131820551`.
- `smali_classes3/com/oplus/melody/model/net/data/WhitelistInfoDO.smali` (fields `downloadUrl`, `fileName`, `id`, `size`, `version`) exists, but a full-tree grep for `WhitelistInfoDO` finds references only inside its own class/creator files — dead code in the export APK.
- Retrofit endpoint list in `smali_classes3/com/oplus/melody/model/net/G.smali` (`.source "SmartHomeIotService.java"`, lines 32-328): `v1/earphone/resource/fetch`, `v1/earphone/personalize/list_series`, `v1/earphone/resource/{type}`, `v1/earphone/meditate`, `v1/earphone/policyResources`, `v1/earphone/firmwareInfo`, `v1/earphone/firmwareCoverImage`, `v1/earphone/personalize/list_series_theme`, `v1/earphone/personalize/get_default_theme`, `v1/earphone/firmwareImage`, `v1/earphone/personalize/list_theme`. **No whitelist/catalog endpoint.** Base URL logic is in `sources/J5/C1107a.java` (`GlobalUrlImpl.kt`, lines 19-84: `https://iot-earbuds-<region>.allawnos.com/` + region-specific HMAC key) — corroborated by repo-root APK strings in `smali/K6/a.smali` (`iot-earbuds-`, `.allawnos.com`).
- The only outbound sharing of the whitelist is a ContentProvider for other OPPO system apps: `sources/com/oplus/melody/alive/provider/MelodyAliveProvider.java` lines 122-139 (`all_whitelist`, `ears_whitelist`, `find_whitelist`, `whitelist_content`, `diagnosis_list`); `D7/C0415p.java` lines 114-117 serialises `WhitelistContentDO` as gzip or JSON depending on `transferEncoding`. This is output, not input.

**Conclusion (proven):** a clean install of export 116.9.0 has only the 82-entry bundled whitelist; cached overrides would only exist from an older install/other build, and no code in this APK fetches a new catalog from the network. Cloud delivery is a **hypothesis** only for non-export flavours (`com.oplus.melody`), where `IGNORE export` does not apply — supported by the leftover `WhitelistInfoDO` DTO and flavour-gated refresh, but no endpoint or implementation is present in this export APK.

### 4. Catalog schema (from 116.9.0 dex / 116.5.0 jadx equivalents)

`WhitelistContentDO` (`sources/com/oplus/melody/common/data/WhitelistContentDO.java`, lines 24-38; `.source WhitelistContentDO.kt`): `caseNumSite`, `compatCaseNumSite`, `versionCode`, `compatVersionCode`, `appMarket`, `compatAppMarket`, `whiteList`, `compatWhiteList`, `transferEncoding`, `diagnosisList`, `leAllFilterFunctions`, `appUpdateRemindVersion`, `txMusicCollectUrl`. `compatToContent()` (lines 155-175) promotes `compat*` fields when non-null.

`WhitelistConfigDTO` (`sources/com/oplus/melody/common/data/WhitelistConfigDTO.java`, class at line 43; Kotlin `d2` metadata at line 42): `id`, `name`, `children`, `brand`, `type`, `uuid`, `rssi`, `minRssi`, `minVersion`, `podsVersion`, `opsPodsVersion`, `coreFrom`, `function`, `supportSpp`, `fuzzyMatchName`, `defaultColor`, `supportRlmDeviceFunction`, `protocolType`, `btDelayReport`. Nested types include `Control`, `ControlList`, `EqualizerMode`, `NoiseReductionMode`, `GameMode`, `GameSound`, `MultiConnectFunction`, `LeFilterFunction`, `Child`, `DressFilter`, etc.
- `EqualizerMode` (class line 821, fields lines 823-830): `protocolIndex`, `modeType`, `minFirmVersion`, `minAppVersion`, `tag`, `order`, `summaryId`, `colorId`.
- `Function.getEqualizerModeByColorId(int colorId)` (lines 2452-2498) is the real app merge rule: `equalizerModeCompat` + `equalizerModeByColor` filtered by `colorId` + `equalizerModeByVersion` filtered by `minAppVersion <= appVersion` + `equalizerMode`, then sorted. `WinMelody`'s `Core/Models/DeviceProfileLoader.cs` (`LoadEqModes`, lines 331-358) ignores `equalizerModeByColor`, colour filtering and `minAppVersion` — a parity gap to fix in any reconstructed loader.
- `Function` flag names visible in the Kotlin metadata of `copy(...)` (line 2283) and in the 116.9.0 raw JSON; the raw schema has **no `keyFunction` field** (see §8).

### 5. Why the earlier scan found no `063C14` or `whiteList` JSON

- The catalog is **not in Java/dex strings** and not in any decoded XML: it exists only as the encrypted binary raw resource (`res/30.json` in the ZIP → `res/raw/heymelody_app_whitelist.json` after decoding). A grep over decompiled Java or text resources cannot find it.
- Even the decoded raw file is ciphertext (random IV + AES-GCM); the literal `063C14` / `whiteList` only appear after AES-GCM decrypt + GZIP inflate.
- The prior `sources/`/`resources/` snapshot is 116.5.0 (80 entries), not the 116.9.0 APK (82 entries); both are encrypted, but only 116.9.0 matches the repo-root APK.
- JSON parsing is Gson into `WhitelistContentDO` after decryption, so no field names are hard-coded as literals in the whitelist repository code.

### 6. The 137-model `Data/DeviceModels.json` versus the 116.9.0 bundle

`Data/DeviceModels.json` (SHA-256 `7E3C6C3A67E1F36344F23D182D1A49C5762A8933C436FF41E57420E688DF7986`; `Data/DeviceModels.json` and each `Data/EqModeNames*.json` are byte-identical to their `OppoPodsManager-main/Data/` counterparts) has top-level keys `leAllFilterFunctions` (16), `txMusicCollectUrl` (QQ Music deep link), `diagnosisList` (67), `whiteList` (137), `versionCode` = `16007000` (lines 2, 68, 69, 4022, 15058). These are exactly `WhitelistContentDO` fields after `compatToContent()` (null/zero fields omitted) — i.e. it is a Gson-style dump of a `WhitelistContentDO`, not the export APK's `compatWhiteList` build artefact (`//from: heymelody_app_export`).

| Metric | 116.9.0 export bundle (decrypted `res/30.json`) | 116.5.0 `resources/` raw whitelist | `Data/DeviceModels.json` |
|---|---|---|---|
| Entries | 82 | 80 | 137 |
| Top-level list key | `compatWhiteList` (whiteList empty) | `compatWhiteList` | `whiteList` + `diagnosisList`, `leAllFilterFunctions`, `txMusicCollectUrl` |
| `versionCode` in file | 0 (runtime → 116009000) | 0 | 16007000 (inferred: business version 16.7.0) |
| Brands | oppo 52, OnePlus 30, realme 0 | oppo/OnePlus, realme 0 | oppo 56, realme 49, OnePlus 32 |
| Types | T1 44, T2 32, N 4, O1 2 | (not compared) | T1 64, T2 48, N 19, O1 3, S 3 |
| `minVersion` range | 4000000 … 16009000 | lower | 4001000 … 16007000 |
| `heyMelodyVersion` | 57 entries | — | 0 |
| `protocolType` | absent (82) | — | 34×`1`, 15×`2`, absent 88 |
| `supportSpp` | `true` 82 | — | `true` 114, `false` 6, absent 17 |
| `defaultColor` | 3 entries (all 0) | — | 9 entries (0×5, 1×3, 2×1) |
| `equalizerModeByColor` / `equalizerModeByVersion` | 0 / 4 | — | 0 / 4 |

**Set and field differences (proven):**
- Shared IDs: 81. Only in 116.9.0: `06F450` (OPPO Enco Buds3s, `minVersion` 16009000). Only in `Data`: 56 IDs, mostly older OPPO/realme models (e.g. `050010` OPPO Enco Quiet, `050414` OnePlus Bullets Wireless Z2, `061C12` realme Buds Air 5 Pro) and newer realme wireless (`051C52`/`052052` realme Buds Wireless 6, minVersion 16007000). `06F450` is absent from `Data` because its `minVersion` (16009000) post-dates `Data`'s `16007000`.
- Shared 81 IDs top-level diffs: `heyMelodyVersion` 57 (export only), `opsPodsVersion` 40, `btDelayReport` 9 (Data only), `podsVersion` 7, `minVersion` 7, `rssi` 2, `children` 1.
- Shared 81 IDs `function` diffs (number of IDs differing): `dolbyAtmos` 75, `fastDiscovery` 64, `gameMode` 62 (export only), `customDress` 61, `clickTakePic` 61, `diagnostic` 59, `heyFindDevice` 57 (export only), `findDevice` 55 (Data only), `control` 49, `functionGuide` 37, `hideFromUIList` 29 (export only), `autoSwitchLink` 25, `aiTranslate` 21, etc. Function keys present only in export: `gameModeList`, `hideFromUIList`, `honorWall`, `spyTap`. Keys present only in Data: `aiSummary`, `aiSummaryToneSource`, `aiTranslate`, `autoBTBond`, `autoSwitchLink`, `brLeCoexist`, `clickTakePic`, `clickTakePicNew`, `diagnostic`, `dolbyAtmos`, `functionGuide`, `gameEqPkgList`, `gameEqualizer`, `immersiveRecord`, `incomingCallControl`, `leFilterFunctions`, `meetingAssistant`, `rlmMoreFunction`, `showTurnAutoSwitchOnDialog`, `spatialVip`, `spineHealth`, `voiceCommandItems`, `voiceWake`.
- Example `063C14` (OnePlus Buds 3): export bundle carries `gameMode`, `heyFindDevice`, `spyTap`, …; `Data` carries `dolbyAtmos`, `customDress`, `findDevice`, `gameSoundList`, `gameSoundMutexes`, `spatialVip`, `functionGuide`, `clickTakePic`, `diagnostic`, `autoSwitchLink`, …; both share `equalizerMode` (modeType 11/14/12 at protocolIndex 0/2/1) and `equalizerModeCompat` (modeType 13, minFirmVersion 119), but the surrounding feature sets are not interchangeable.

**Origin inference for `Data/DeviceModels.json` (hypothesis, medium-high confidence):**
- Not from export 116.9.0 (or 116.5.0): realme entries, older models, 137 count and distinct feature vocabulary are all absent from both export bundles.
- Points to **`com.oplus.melody` (China/ColorOS HeyMelody)** around app 16.7–16.8: `Data/EqModeNames.json` lines 2-3 explicitly say it was extracted from `com.oplus.melody (16.8.1)`; `OppoPodsManager-main/README_EN.md:106` / `README.md:107` say "137 models across three brands, synced from the official app" (Chinese: 数据同步自官方 App); `Data`'s `versionCode` 16007000 fits a 16.7.0-era whitelist bundled in a 16.8.x Chinese APK (or fetched by it); its retention of legacy key names (`heyFindDevice`, `hideFromUIList`) alongside newer China features (`dolbyAtmos`, `customDress`, `aiTranslate`, `spatialVip`) fits the Chinese app, which supports realme and evolved separately from the export build.
- Not proven: no `com.oplus.melody` APK or cloud feed is present in the workspace.

### 7. EQ mode names

- `Data/EqModeNames.json` (lines 1-4) states: description "EQ 模式类型 (modeType) 到显示名称的映射，从 OPPO 欢律 App v16.8.1 反编译提取", source `com.oplus.melody (16.8.1) method Q9/w;->d(Context, int, String) + resource strings`; mapping keys `0..40` (Chinese labels). `Data/EqModeNames.en.json`/`.de.json`/`.ru.json` line 3: "Translated from OppoPodsManager.EqModeNames.json" — they are translations, not primary app strings.
- The export 116.9.0 APK contains its **own** mapping: `smali_classes3/g9.1/o.smali` (`.source "DisplayContentUtils.java"`, class `Lg9/o;`), method `d(Context, int, String)` at line 609, packed switch over modeType `1..41` (41 cases). Each case loads a string resource ID (e.g. modeType 1 → `melody_ui_equalizer_classic` "Classic"; 5 → `melody_ui_equalizer_default` "Default"; 6 → `melody_ui_equalizer_dynaudio_simple_and_leisurely`; 10 → `melody_ui_equalizer_jiu_shi_rang_new` "Tuned by Joe Hisaishi"; 26 → `melody_ui_equalizer_ultimate_sound`; 40 → `melody_ui_equalizer_dynaudio_vocals` "Dynaudio vocal"; 41 → `melody_ui_equalizer_crisp_transparent` "Clear & crisp"). Cases 1-4 have model/equalizer overrides: for `"OPPO Enco R"` (and, for modeTypes 1-3, also `"OPPO Enco Air2"` or devices whose whitelist `function.equalizer == 2` via `f(String)`), modeType 1→`melody_ui_equalizer_original`, 2→`melody_ui_equalizer_pulse_bass`, 3→`melody_ui_equalizer_melodious_voice`, 4→`melody_ui_equalizer_soft_voice`. (Jadx 116.5.0 `sources/J7/v.java` shows the same method only partially decompiled, cases 1-4 with missing returns; raw smali is authoritative.)
- Therefore an independent EQ-name table for the export app **is derivable from primary sources**: `g9.o` method `d` + `resources.arsc`/`public.xml`/`strings.xml` (`melody_ui_equalizer_*`). It is close to, but not identical to, `Data/EqModeNames.json`: modeType 0 → "Default" is a caller fallback, English labels in the export APK differ from the English *translations* in `Data/EqModeNames.en.json` (e.g. export "Bass"/"Bold"/"Clear Vocals" vs translated "Deep Sea Bass"/"Bright & Crisp"/"Pure Vocals" for 12/13/14), and modeType 41 exists only in the export APK.

### 8. Colours, `defaultColor`, and key functions

**Colour names / IDs.**
- Neither the 116.9.0 APK nor the 116.5.0 trees contain a PID→colour-name table; searches for "Metallic Blue", "Splendid Silver", "Space Gray" in `sources/` and decoded `res/values*` find nothing. `defaultColor` is an integer present on only 3/82 export entries and 9/137 `Data` entries; there is no `color` field in either dataset.
- The device reports its colour at runtime (`DeviceInfo.getColorId()`); raw helper `w(int colorId, String productId)` (`smali_classes3/com/oplus/melody/model/repository/earphone/N.smali`, line 2936; tag `EarphoneUtils`) returns `WhitelistConfigDTO.getDefaultColor()` when the reported colour is `-1`/unknown (i.e. `defaultColor` is only a fallback colour id, not a colour table).
- Colour is an input to artwork resolution: `HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` §3–§4 (lines 49-130) and `heymelody_images/heymelody_downloader.py` (lines 55-98) describe POST `v1/earphone/resource/{control|popup|fetch}` with `productId`, `color`, `language`, returning a ZIP URL + SHA-256. `sources/com/oplus/melody/model/net/x.java` lines 146-197 likewise sends `productId`/`language`/`color` and `imageInfoList`. The guide's "063C14 colour 3 = Metallic Blue, 2 = Splendid Silver, 4 = Space Gray" matrix is therefore observational from downloaded asset packages, **not** catalog data stored in the app.
- In-app colour-specific behaviour exists only in schema: `function.equalizerModeByColor` + `EqualizerMode.colorId` (see §4), unused (0 entries) in both datasets.
- Note: `HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` §2.3 (lines 38-45) calls `DeviceModels.json` (`whiteList`) HeyMelody's master database and says `defaultColor` is "0 or 1". That is inaccurate: the file it describes is the ported OppoPodsManager data (137 entries, `defaultColor` 0/1/2 on 9 entries); HeyMelody's actual container is the encrypted whitelist described above.

**Key functions.**
- Neither the export bundle nor `Data/DeviceModels.json` contains a `keyFunction` key on any entry (count 0/82 and 0/137). `WhitelistConfigDTO.Function` metadata (line 2283) has no such field. Hence `Core/Models/DeviceProfileLoader.cs:259` (`HasKeyFunction = FlagOn(func, "keyFunction")`) is always false for the current dataset, and `Core/Services/PodManager.cs:270` never sends the key-function query for these models.
- In HeyMelody, key/touch functions are runtime state: `KeyFunctionInfoDTO` (`sources/com/oplus/melody/model/repository/earphone/KeyFunctionInfoDTO.java`, fields `deviceType`, `deviceButton`, `buttonAction`, `function`) stored per `EarphoneDTO` (`sources/x6/f.java` lines 644-671) and derived/sent via protocol; defaults are built in `x6/f.java` `u(int, boolean, boolean, boolean)` (lines 194-199). Capability gating comes from whitelist keys such as `control` (80/82 export, 80/137 Data), `callControl`, `musicControl`, `controlList`, `supportPinch` (6/82, 6/137), `longPressType` (8/82, 8/137), `clickTakePic`/`clickTakePicNew`.
- `KeyFunctionItem.cs` comment references 0x8108/0x0402; protocol details belong to ticket 02/03, not this report.

### 9. Regeneration feasibility and what an independent catalog would look like

| Target | Feasible from 116.9.0 APK alone? | Confidence | Notes |
|---|---|---|---|
| Extract the 82-entry export whitelist JSON exactly | Yes — demonstrated | High | Cert SHA-256 → AES-256-GCM (IV prefix 12 B) → GZIP → JSON; keep the downloaded artifact and decrypted output untracked |
| Reimplement `WhitelistRepository` semantics (version priority, `compatToContent`, children expansion, dedupe, `minVersion` filters, `equalizerMode` merge/filter) | Yes | High | Rules are in `whitelist/a.smali`, `F8/g.a`, `WhitelistConfigDTO.getEqualizerModeByColorId`; C# loader currently implements a simplified subset |
| EQ mode-name table (modeType 1..41 + overrides + Default) | Yes | High | From `g9.o.d` + `resources.arsc`; modeType 41 and export-specific English labels are export-only |
| 137-model `Data/DeviceModels.json` equivalent (realme 49 + older OPPO/OnePlus, China feature flags) | No | High | Absent from 116.9.0 export (and 116.5.0) |
| Same 137-model scope from another primary source | Conditional | Medium | Hypothesis: `com.oplus.melody` 16.7/16.8 APK likely bundles the 137-entry `versionCode 16007000` whitelist under the same or similar cert-hash encryption — testable; alternatively China cloud feed or own hardware/docs authoring |
| Colour-name matrix | No (from catalog) | High | Only from asset packages/locale product data or hardware; colour ID handling can be mirrored |

**Impact if WinMelody simply replaced `Data/DeviceModels.json` with the decrypted 116.9.0 export whitelist:** model count drops 137→82; all realme models disappear; 56 older/other models disappear; the 81 shared models change feature semantics (e.g. no `dolbyAtmos`/`customDress`/`aiTranslate`/`functionGuide` in export; `gameMode`/`heyFindDevice`/`hideFromUIList` appear instead); `protocolType` and `defaultColor` distributions change. `DeviceProfileLoader` would still parse it (it reads `whiteList`, `id`, `name`, `brand`, `defaultColor`, `function.*`), but parity would break unless the capability model is re-authored for export semantics. Note that `DeviceCapabilities` defaults (`ProtocolType=1`, `SupportSpp=true`) happen to fit the export bundle's absent `protocolType`/always-true `supportSpp`.

### 10. Provenance and licence implications (engineering view, not legal advice)

- **Current state:** `Data/DeviceModels.json`, `Data/EqModeNames*.json` are byte-identical copies of OppoPodsManager data (SHA-256 match), GPL-3.0 obligations apply per `NOTICE` and `docs/adr/0001-backend-provenance-and-licence-transition.md`. `Data/EqModeNames.json`'s own header shows the upstream data itself was extracted from `com.oplus.melody (16.8.1)`.
- **What independent extraction changes:** extracting from the official APK removes the *copying of OppoPodsManager's file*, which is the GPL hook for `Data/*.json`. It does **not** put OPPO's data under a free licence; the whitelist JSON and EQ labels are proprietary HeyMelody content (product names/trademarks, curated capability matrix, compilation). Third-party rights (copyright/database rights, terms of use) are a separate question from GPL, and OPPO's permission is not implied by technical extractability.
- **Repository rule:** `AGENTS.md` forbids committing/publishing proprietary HeyMelody material (APK, decompiled sources/resources, official artwork); committing the raw decrypted whitelist JSON (or a lightly reordered copy) would conflict with that rule and with `NOTICE` ("sanitised research reports" only). Keep APK, decrypted JSON and extraction outputs untracked.
- **Defensible path:** keep extracted data as local research input; author a WinMelody-owned normalised catalog (own schema and field naming, fact-level data needed for interoperability, own tests/provenance notes), or derive capabilities from hardware/protocol probing for supported models; record the decision in an ADR and revisit `NOTICE` only when no GPL-derived file remains. Whether a normalised factual catalog still needs third-party clearance is a legal judgment for the maintainer.

---

## Open questions / evidence still needed

1. **Decisive test for `Data/DeviceModels.json` origin:** obtain the official `com.oplus.melody` APK (16.7.x or 16.8.x, e.g. the 16.8.1 build cited by `EqModeNames.json`), locate its `res/raw` whitelist resource, decrypt it with the signing-cert SHA-256 key (if the same `RepackagingDetector` scheme applies) and compare entry set/`versionCode` (`16007000`, 137 entries) and fields. If it matches, the 137-model source is identified as primary and reproducible; if not, look for the China cloud whitelist delivery path (e.g. the code that uses `WhitelistInfoDO` / `downloadUrl`, `fileName`, `version`) in that APK.
2. **Was a cloud whitelist ever delivered to export builds?** No writer of `filesDir/melody-model-whitelist/encrypted.gz` other than legacy plaintext migration exists in 116.9.0; confirm against older/newer export APKs whether an OTA whitelist mechanism ever existed, and what URL/version scheme it used.
3. **Licence decision:** is a WinMelody-authored normalised catalog derived from APK-extracted facts acceptable for the public repo, or must capability data come from hardware/protocol probing and public product documentation? (Not a technical question; needs maintainer/legal input.)
4. **Parity target:** does WinMelody require the 137-model China-flavour catalog (OPPO+OnePlus+realme), or is an export-equivalent 82-model catalog (OPPO+OnePlus, no realme) acceptable as a first independent replacement? This determines whether `com.oplus.melody` is required at all.
5. **Colour names:** no colour-name table exists in either APK; the 063C14 colour 3/2/4 names come from downloaded artwork packages. If WinMelody needs names, source them from per-colour asset packages or product pages, not `DeviceModels.json`.
6. **`keyFunction` semantics:** confirm with ticket 02/03 whether WinMelody's `HasKeyFunction` gate should be replaced by per-model capability checks (`control`, `supportPinch`, `longPressType`, `clickTakePic`) and runtime `KeyFunctionInfoDTO` reads.
7. **Stale-source refresh:** `sources/` and `resources/` should be re-decoded from the 116.9.0 APK (or clearly labelled 116.5.0) before other researchers cite line numbers from them; `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` §2.3 should be corrected (it conflates the ported `Data/DeviceModels.json` with HeyMelody's catalog).

---

## Sources

### Workspace artefacts (read-only)
- `D:\WinMelody\com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` — official 116.9.0 export APK. Decoded temporarily with `apktool 2.9.3` (smali + resources) to `%TEMP%\opencode\apktool_out` and `%TEMP%\opencode\apktool_res`; APK ZIP entry `res/30.json` extracted to `%TEMP%\opencode\dexcheck\res30.json` (SHA-256 `7558092f0164e1d618d6ca6211307e0fbb97e3e60e27035b6fa3ccc41165fee3`).
  - `apktool.yml`: `versionCode: 116009000`, `versionName: 116.9.0`.
  - decoded `AndroidManifest.xml`: package `com.heytap.headset`; lines 235-238 `versionCommit=55ee1af`, `versionDate=260723`, `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`; line 51 `melody_global_domain_code=iot-earbuds_378493165675769856`.
- 116.9.0 smali (temporary decode; paths relative to `apktool_out`):
  - `smali_classes3/com/oplus/melody/model/repository/whitelist/a.smali` — `.class ... whitelist/a;`, `.source "WhitelistRepositoryServerImpl.kt"`; `<init>` 173-494 (suppliers 306-344, combine 367-392, whenComplete 399-439); `m(InputStream,[B)` 1338-1499 (AES/GCM + GZIP + Gson); `n(FileOutputStream,[B,File)` 1500-1721; `o(String)` 1722-1769; `p()` 1770-1922 (`melody-model-settings`/`whitelistSecretKey`); `q(WhitelistConfigDTO)` 1923-1998; `r(WhitelistContentDO,List)` 1999-2208; `handleMessage` 2545-3560 (`toProductId`, T1/T2/O1/O2/N, OPPO/OnePlus/realme, `ProvisionalWhitelistDao`); `j()` 3593-3734; `k(String)` 3736-3767 (`refreshWhitelist: IGNORE export`); `s(...)` 3769+.
  - `smali/com/oplus/melody/common/util/T.smali` — `.source "RepackagingDetector.java"`; `a([B)` 39-220 (X.509 line 84, SHA-256 line 184); `b(Context)` 222-428; `c(Context)` 430-649 (`META-INF/` 1460, `.RSA` 1476, `.DSA` 1492); `d(Context)` 651-945; `e(Context)` 947+ (`lspatch` 951); `g(File)` 1337+.
  - `smali/m4.1/e.smali` — class `Lm4/e;`; `get()` case 4 lines 272-567: `openRawResource(0x7f110007)` 378; `T.b` 305; `a.m` decrypt 392; `compatToContent` 408; `S.i` 413; `setVersionCode` 421; `com.heytap.headset` + `0x5f5e100` 426-466.
  - `smali_classes3/la.1/g.1.smali` — class `Lla/g;`; `encrypted.gz` 42; `:pswitch_8` 438-741: `whitelist.json` 448, `<init> encrypt old file` 472, `a.n(...)` 529, `a.m(...)` 645, `compatToContent` 661.
  - `smali_classes3/F8/g.smali` — class `LF8/g;`; private `a(Object,Object)` lines 36-2017 (version comparison 68-110; entry loop ~297+, children expansion ~530+, dedupe/filter to the end of the method); `invoke` case 16 at 2697-2706.
  - `smali/D7/y.1.smali` — `LD7/y;` wrapper; case 4 calls `LF8/g.invoke(Object,Object)` (lines ~38-67).
  - `smali_classes3/J7/b.smali` — `.source "MelodyModelManager.java"`; export/pall init lines 110-245; `d()` 465-481 (returns true), `c()/f()` false, `e()/g()` true.
  - `smali/C7/a.smali` — `.source "AppBuildConfig.kt"`; line 95 `AppBuildConfig(buildType=release, flavorRegion=export, flavorProduct=pall, whitelistResId=2131820551)`.
  - `smali/com/oplus/melody/common/util/S.smali` — `i(HeyMelodyApplication)` 2209; `q(Context)` 2865 (reads `applicationInfo.metaData` key `"versionCode"`).
  - `smali_classes3/g9.1/o.smali` — `.source "DisplayContentUtils.java"`, class `Lg9/o;`; `d(Context,int,String)` line 609-1483 (packed switch modeType 1..41; resource IDs `0x7f1205xx`; `melody_ui_equalizer_*` labels; overrides for `"OPPO Enco R"`, `"OPPO Enco Air2"`, `f(str)==2`).
  - `smali_classes3/com/oplus/melody/model/net/G.smali` — `.source "SmartHomeIotService.java"`; endpoint annotations lines 32, 61, 96, 125, 154, 183, 212, 241, 270, 299, 328 (no whitelist endpoint).
  - `smali_classes3/com/oplus/melody/model/net/data/WhitelistInfoDO.smali` — DTO only; unreferenced elsewhere.
  - `smali/K6/a.smali` — `iot-earbuds-` / `.allawnos.com` base URL construction.
  - `smali_classes3/com/oplus/melody/model/repository/earphone/N.smali` — `w(int,String)` at line 2936 (`getDefaultColor` fallback, `realme` handling).
  - `smali_classes3/J8/e.smali` line 468 and `smali_classes3/a9.1/t.smali` line 117 — `a.r(WhitelistContentDO, List)` extra config merge (in-memory).
- `apktool_res/res/values/public.xml` — `<public type="raw" name="heymelody_app_whitelist" id="0x7f110007" />`; string resource names/values used in §7; `res/values/strings.xml` (English default; e.g. `melody_ui_equalizer_*`).
- Decrypted outputs (temporary, untracked): `%TEMP%\opencode\wl\whitelist.json` (102,363 bytes from APK `res/30.json`, SHA-256 `8a73f955...d63c`) and `%TEMP%\opencode\wl\whitelist_from_resources_dir.json` (100,438 bytes from 116.5.0 resources raw file). Only aggregate statistics are reported above.
- `D:\WinMelody\sources\kotlin\coroutines\jvm\internal\DebugProbesKt.java:10` — confirms `sources/` came from `com.heytap.headset_116.5.0-116005000_...apk`.
- `D:\WinMelody\resources\AndroidManifest.xml:3-4, 736-741` — 116.5.0 / 116005000 / meta `versionCode=16005000` / `ColumbusPublishVersion=16.5.0`.
- `D:\WinMelody\resources\res\raw\heymelody_app_whitelist.json` — 6,922-byte ciphertext (116.5.0); decrypted 80 entries.
- `D:\WinMelody\Data\DeviceModels.json` — lines 2, 68, 69, 4022, 15058 (top-level keys, `whiteList` start, `versionCode: 16007000`); SHA-256 `7E3C6C3A67E1F36344F23D182D1A49C5762A8933C436FF41E57420E688DF7986`.
- `D:\WinMelody\Data\EqModeNames.json:1-4` (source note `com.oplus.melody (16.8.1) method Q9/w;->d(Context, int, String)`); `Data/EqModeNames.en.json:3` ("Translated from OppoPodsManager.EqModeNames.json"); same for `.de`/`.ru`.
- `D:\WinMelody\Core\Models\DeviceProfileLoader.cs` — `LoadDeviceModels` 43-67 (`whiteList`); `FromJson` 190-338; `LoadEqModes` 340-358 (no colour filtering / `minAppVersion`); line 259 `HasKeyFunction = FlagOn(func, "keyFunction")`.
- `D:\WinMelody\Core\Models\DeviceCapabilities.cs` — defaults lines 27-29 (`ProtocolType=1`, `SupportSpp=true`, `IsSupported=true`), line 51 `HasKeyFunction`.
- `D:\WinMelody\Core\Services\PodManager.cs:270` — `HasKeyFunction` gate.
- `D:\WinMelody\Core\Models\KeyFunctionItem.cs:3-24` — runtime key/gesture item (0x8108/0x0402 comment).
- `D:\WinMelody\heymelody_images\HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` — §2.3 lines 38-45 (guidance matrix; conflates `DeviceModels.json`), §3-§4 lines 49-130 (resource API, headers, payload).
- `D:\WinMelody\heymelody_images\heymelody_downloader.py` — lines 19-29 (base URL, secret, version code), 55-98 (resource metadata request), 100-142 (ZIP extract).
- `D:\WinMelody\OppoPodsManager-main\Data\DeviceModels.json`, `Data\EqModeNames*.json` — byte-identical to `D:\WinMelody\Data\*` (SHA-256 equality checked); `README_EN.md:106-113` / `README.md:107-113` ("137 models … synced from the official app").
- `D:\WinMelody\NOTICE:13-23, 29-44`; `docs/adr/0001-backend-provenance-and-licence-transition.md:15-21`; `AGENTS.md` ground rules (proprietary material never committed); `CONTEXT.md:8-14`.
- 116.5.0 jadx equivalents used for readable cross-reference (all verified against 116.9.0 smali where load-bearing): `sources/q6/f.java` (`Q6.f`, `WhitelistRepositoryServerImpl.kt`; lines 67, 136-140, 186-205, 244-266, 303-369), `sources/q6/a.java` (`WhitelistRepository.java`), `sources/q6/b.java` (client impl, `all_whitelist`), `sources/com/oplus/melody/common/data/WhitelistContentDO.java` (24-38, 155-175), `sources/com/oplus/melody/common/data/WhitelistConfigDTO.java` (42-43, 821-830, 2283, 2448-2507), `sources/com/oplus/melody/alive/provider/MelodyAliveProvider.java` (122-139), `sources/D7/C0415p.java` (114-117), `sources/J7/v.java` (partial `DisplayContentUtils.d`), `sources/x6/f.java` (194-199, 644-671), `sources/com/oplus/melody/model/net/z.java` (11-46 endpoints), `sources/J5/C1107a.java` (19-84 base URL/HMAC keys), `sources/J7/B.java` (unrelated `EqualizerVO`; on this case-insensitive filesystem it shares the `J7` folder with the 116.9.0 class `LJ7/b;` / `J7/b.smali`, so do not confuse them).

### URLs
- None fetched for this report. The only external references are the repository URL cited in `NOTICE`/ADR (`https://github.com/Zhaoyi-ya/OppoPodsManager`) and the asset API base pattern recorded in the workspace guide/downloader (`https://iot-earbuds-<region>.allawnos.com/`), neither of which was contacted.
