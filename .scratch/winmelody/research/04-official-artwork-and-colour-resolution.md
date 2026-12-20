# Official artwork and colour resolution

Research ticket: `04 — Official artwork and colour resolution` (research report, sanitised for public tracking — no raw keys, no raw whitelist dumps, no long decompiled code excerpts, no APK or artwork files).

Evidence base: repo-root **HeyMelody 116.9.0** APK (`com.heytap.headset`, export build) decoded temporarily with apktool 2.9.3; the workspace `sources/` + `resources/` trees, which are **HeyMelody 116.5.0** (verified, see §1); `Data/DeviceModels.json`; WinMelody `Core/`, `UI/`; and the project-authored `heymelody_images/` guide + downloader. Every claim below is tagged **(proven)** when read directly from those artefacts, **(inference)** when it follows from naming/structure without executing the app, or **(unknown)** when no local evidence exists. No live network request was made for this report.

## Answer

**How official HeyMelody 116.9.0 resolves colour (proven, high confidence).**
The colour ID is a **runtime, device-specific value reported over the Bluetooth protocol** by command **`0x010B` (`getEarBudsColorID`, decimal 267)** and its response **`0x810B`**, not a value derived from the product-ID bytes and not a catalogue default in practice.

- 116.9.0 sends `0x010B` with an empty payload during the post-connection initialisation that follows the `0x8100` capability response (`PollCommandManager` in `commands/i.smali`; the HTTP helper is `SmartHomeIotCallHelper`). The command is in the always-supported base command set (`R6.a.b`), so the capability gate passes for any valid Bluetooth address.
- The `0x810B` response is parsed as: byte 0 = status (must be `0`), byte 1 = colour ID (one unsigned byte, 0–16 expected). The parsed ID is delivered as handler message `17` (`MSG_RECEIVE_COLOR_ID`) and written into `DeviceInfo.setColorId(...)`; a `BluetoothReceiveData(0x100026)` notification follows.
- `DeviceInfo.getColorId()` returns `mColorId` when it is `>= 0`. Only when it is still `-1` does it fall back to the **whitelist `defaultColor`** of the matched PID/name entry. That `defaultColor` is `-1` unless the catalogue entry explicitly carries one.
- **For OnePlus Buds 3 (`063C14`) there is no catalogue fallback colour.** I decrypted the 116.9.0 export whitelist (`res/raw/heymelody_app_whitelist.json`, 82 entries) and `defaultColor` exists on only three entries (`060410`, `060810`, `050410`, all value `0`); `063C14` has no `defaultColor` and no `color` field, and its brand is OnePlus (not realme, so the realme 0/1 fallback does not apply). The 137-entry `Data/DeviceModels.json` likewise has no `defaultColor` for `063C14`. So if the earbuds do not report a colour (or a colour is not already persisted per MAC), the official colour is **`-1`**.
- When colour is `-1` (or non-numeric), the request helper throws `MelodyException(0, "检测到颜色错误：-1 pid=…")` before signing/sending anything; popup/box helpers return an empty string; picture URLs are skipped. Values `0..16` are accepted; values `> 16` are logged as a colour error but still sent.
- Persisted colour (`melody_equipment.colorId`) is the second fallback: `DeviceCardDO.getDeviceColor` uses the DB colour when `deviceInfo.getColorId() == -1`, and a DB observer copies a stored colour back into `DeviceInfo`. In the `com.heytap.headset` build the explicit "fill from defaultColor" helper (`fillDeviceInfoColor`) returns early on the package-name guard, so the only catalogue fallback in this build is the one inside `DeviceInfo.getColorId()` itself.
- No code in the 116.5.0 tree or the 116.9.0 smali reads a colour from the low byte of a 24-bit model ID. The guide's "Byte 2 = Hardware Color Variant Code" and the `3 = Metallic Blue / 2 = Splendid Silver / 4 = Space Gray` matrix are **not** in either catalogue; they are observational/project-authored (treat as user-supplied mapping, not official logic).

**How it resolves artwork packages (proven, high confidence, with one 116.9.0 popup exception flagged).**
Artwork is downloaded on demand, per `(packageType, productId, colour)`, from `https://iot-earbuds-{region}.allawnos.com/v1/earphone/...`, signed with HMAC-SHA1 over the exact JSON body, cached under `filesDir/melody-model-download/`, and validated with **both** the server-supplied ZIP SHA-256 and a directory-content SHA-256 stored in SharedPreferences.

- **Host/region:** one region is chosen per install from the device country (`IN → in`; 34-country EU list → `eu`; `CA/US → us`; everything else → `sg`), host `iot-earbuds-{region}.allawnos.com`. There is no built-in four-region fallback loop.
- **Signing:** body = `{platform:"android", channel:<"2" for com.heytap.headset else "1">, versionCode:<manifest meta-data "versionCode">, …operation fields}`; signature = lowercase hex HMAC-SHA1 of the exact UTF-8 JSON bytes. The HMAC key is chosen by **SHA-256 of the host**: `in` and `sg` share one key, `eu` and `us` each have a **different** key, and an unknown host yields an empty key. The key already present in WinMelody's `EarbudAssetService.cs:17` is the `in`/`sg` key.
- **116.9.0 API values differ from the guide/WinMelody:** the 116.9.0 export APK sends **`versionCode: "16009000"`** (manifest `<meta-data android:name="versionCode">`, also the "business version" 16.9.0) and **`channel: "2"`** (because `S.s(context)` is true for package `com.heytap.headset`). The guide, Python downloader and `EarbudAssetService.cs` hardcode `116009000` and `channel 1` — `116009000` is the *whitelist* versionCode (business 16009000 + 100000000), not the API body versionCode. Whether the server still accepts the older combination is untested here **(unknown)**.
- **Headers** built by `SmartHomeIotCallHelperServerImpl`: `Content-Type: application/json`, `appid: earphone`, `ts` (epoch ms), `nonce` (UUID), `sv: v1`, `sign`. `platform`, `channel` and `versionCode` are **body** fields, not headers, in 116.5.0 and 116.9.0. The ZIP download itself is a separate plain HTTPS GET (only a `Melody-Download-Uuid` progress header).
- **Package families:**
  - **`control`** — `POST v1/earphone/resource/control` with `{productId, color}`; response `ResourceInfoDO` carries the control ZIP URL in **`cartoonUrl`** (field `animUrl`), plus `sha256`; directory `control_{pid}_{color}`. The ZIP contains `config.json` (`ControlSourceDO`: `detailImageRes`, `boxImageRes`, `capsuleImageRes`, `capsuleVideoRes`, left/right/lottie resources, `discoveryStates`, etc.); the app resolves files through that config rather than fixed filenames, with `{NIGHT}` substitution.
  - **`fetch{moduleId}`** — `POST v1/earphone/resource/fetch` with `{productId, color, moduleId}`; response `ResourceFetchDO` `{fileName, resourceUrl, sha256, …}`; directory `fetch{moduleId}_{pid}_{color}`. Module 14 is the detail 3D model (`config.json` with `model3D`/`modelWebp`); modules 3, 4, 5, 7, 10, 12 also appear.
  - **`popup`** — directories `popup_{pid}_{color}_normal` / `_night` (legacy `popup_{pid}_{color}` read fallback). **In 116.9.0 the popup branch does not call `resource/popup`:** when the popup directory is absent it calls `SmartHomeIotCallHelper.d(color, pid, language)` (opcode 2005), which in the 116.5.0 tree maps to `POST v1/earphone/personalize/get_default_theme`, then downloads the popup via the default-theme response. The Retrofit interface still exposes `v1/earphone/resource/{type}` and the guide/Python call `resource/popup` (response field `url`), but the only `n.k` (resource/{type}) call site in 116.9.0 is the control/generic branch (`Z7/e`), which passes `control`. Whether `resource/popup` still works live is **(unknown)**; verify before relying on it.
  - Secondary families: personalised popup themes (`personalize/list_theme`, `list_series`, `list_series_theme`, `get_default_theme`), `firmwareImage` picture URLs (`DevicePictureInfoDO` per-colour `boxImage` for scan/list covers, keyed `pid_color`), and an APK-bundled capsule fallback (`assets/export/melody_ui_img_capsule.webp`, plus neck/ows variants) exported to `filesDir/android_asset_export/` and served through FileProvider when no cached capsule URI exists.
- **Integrity/cache:** metadata response `code` must be `0` or `200`. Before extraction the ZIP's SHA-256 is checked against the API `sha256` (`algorithm "SHA-256"`); unzip goes to `cacheDir/<UUID>` with a canonical-path prefix check (zip-slip guard), then the directory is renamed into `filesDir/melody-model-download/<key>/`; prefs `melody-model-download` store `<key>.zip = sha256` and `<key> = SHA-256(extracted dir)`. A cache hit requires the directory to exist **and** both hashes to match; otherwise the directory is deleted and re-downloaded. Read-side validation also deletes a directory whose hash no longer matches the stored value.
- **Edge cases:** offline + valid hash → the on-disk directory is reused by `DownloadRepositoryServerImpl.c`/`n.c` (116.5.0 control path even short-circuits before the metadata call when the validated directory exists; 116.9.0 control path calls the metadata API first and then reuses the ZIP cache if hashes match). Offline with no valid cache → exception, callers return cached in-memory data or null/empty, capsule falls back to the bundled asset, popup prefetch failures are swallowed. Missing/404 package → null/404 error, no artwork. Unknown colour → no request at all. Non-`063C14` devices follow the same `(pid, colour)` logic; models with `defaultColor` (only 3/82 in 116.9.0 export, 9/137 in `Data`) may resolve a colour even before the headset reports one; realme models in the older/China catalogue get `0` (SPP) or `1` (non-SPP) if no `defaultColor`.

**Verdict for WinMelody.**
- Colour must become a per-device runtime value: query `0x010B` after the capability response, parse `0x810B` (status + 1-byte colour), persist per MAC, and let a user override fill the gap. Do **not** treat "colour 3" as a catalogue-derived fact for `063C14`; if desired for the single test device it is an explicit WinMelody UX override, labelled unverified. The 0x010B query is protocol-supported for `063C14` in the official command set, but the actual reply on the physical OnePlus Buds 3 has **not** been captured/verified yet.
- The current hardcoded pipeline (`063C14`, colour `"3"`, `channel 1`, `versionCode 116009000`, `in` key for all regions, control-only, SHA mismatch logged but still extracted, no `config.json`, no manifest) is only a partial match. It should be redesigned around: signed metadata request (correct region/key/body values), control package first, strict SHA-256 before extraction, atomic cache + manifest/hash validation, `config.json`-driven asset selection, explicit placeholder/error states, and optional popup/fetch packages behind capability/config gates.
- Constraint (already in `AGENTS.md`/README): never bundle or publish official artwork, APK, decompiled material or signing secrets in the public repo; fetch only at runtime for the connected device into the local user cache; keep the original placeholder as the fallback.

---

## Detailed findings

### 1. Artefacts and their true versions

| Artefact | What it is | Version evidence |
|---|---|---|
| `com.heytap.headset_116.9.0-116009000_...apk` (repo root, 15,047,752 bytes) | Official export APK, package `com.heytap.headset` | `apktool.yml`: `versionCode: 116009000`, `versionName: 116.9.0`; decoded manifest meta-data: `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`, `versionDate=260723`, `versionCommit=55ee1af`. |
| `sources/` (7,307 jadx files) | Decompiled Java from the **116.5.0** APK | `sources/kotlin/coroutines/jvm/internal/DebugProbesKt.java:10` names `com.heytap.headset_116.5.0-116005000...apk`. Smali names in 116.9.0 are re-obfuscated relative to this tree (e.g. `net/x.java` = `net/E.smali`, `Y6/AbstractC1564a.java` = `Z7/a.smali`). |
| `resources/` | Decoded resources from **116.5.0** | `resources/AndroidManifest.xml`: `versionCode="116005000"`, `versionName="116.5.0"`, meta-data `versionCode=16005000`, `versionCommit=6da35a5`, `versionDate=260323`; package `com.heytap.headset`; `resources/res/values/bools.xml:22` `melody_model_night_mode=false`, `values-night/bools.xml:4` `true`. |
| `Data/DeviceModels.json` | 137-entry `whiteList` (+ `diagnosisList`, `leAllFilterFunctions`, `txMusicCollectUrl`), `versionCode: 16007000` | Byte-identical SHA-256 to `OppoPodsManager-main/Data/DeviceModels.json`; `063C14` entry has no `defaultColor`/`color`; 9 entries carry `defaultColor` (`060410`, `060810`, `061010`, `060412`, `062C10`, `050410`, `050010`, `050810`, `050414`). |
| 116.9.0 decode (temporary only) | `apktool d` of the repo-root APK | Used for all `smali` / `smali_classes3` citations below. The workspace was not modified. |
| `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md`, `heymelody_downloader.py` | Project-authored reverse-engineering notes/utility | Useful but contains several inaccuracies vs the 116.9.0 APK (§4.7). |
| WinMelody `Core/`, `UI/`, `README.md`, `BudsTrayApp.csproj` | Current Windows app | `EarbudAssetService.cs` is the runtime asset fetch path; `Data/DeviceModels.json` is embedded (`BudsTrayApp.csproj:29`). |

**Sibling-report cross-check:** ticket 01's report (`01-device-catalog-reconstruction-from-heymelody.md`) independently proved the same version split, the encrypted `heymelody_app_whitelist` container (AES-256-GCM, key = SHA-256 of the APK signing certificate DER, GZIP, Gson `WhitelistContentDO`) and that the 116.9.0 export bundle has 82 entries with `defaultColor` on 3 entries. I re-ran the decryption for this ticket (see §2.4) to check `063C14` specifically.

### 2. Colour ID resolution in official HeyMelody

#### 2.1 Protocol source: command `0x010B` → response `0x810B`

**116.9.0 smali (proven):**
- `PollCommandManager` is `com.oplus.melody.btsdk.protocol.commands.i` (`smali/com/oplus/melody/btsdk/protocol/commands/i.smali`; referenced from `HeadsetCoreService.smali` as `mPollCommandManager:Lcom/oplus/melody/btsdk/protocol/commands/i;`).
- Its giant response dispatcher `D(String, f7.a)` (starts line 692) handles the capability-response case `0x8100` (`:pswitch_28`, line 4578). After parsing remote capabilities, it emits handler message `7`, then runs the init poll sequence (`w`, `d`, … lines 4680–4760) and at lines 4648–4660 checks `b7.d.c(0x10b, address)`; if supported it builds an empty-payload request (`f7.b.a(address, 0x10b, emptyBytes)`) and sends it via `HeadsetCoreService.u0`; if not it logs `getEarBudsColorID UNSUPPORTED cmd=0x10b` (synthetic supplier `D7/f`, case `0x11`).
- `b7.d` (`smali/b7.1/d.smali`, `ProtocolManager`) `c(ILjava/lang/String;)Z` (line 104): returns false for an invalid BT address; returns true if `R6.a.b` contains the command; otherwise checks the per-device capability set. `R6.a.<clinit>` (`smali/R6/a.smali` lines 1340–1475) builds `R6.a.b` from an array that includes **`0x10b`** (line 1405), alongside `0x100, 0x101, 0x102, 0x103, 0x104, 0xf04, 0x10d, 0xf03, 0x105, 0xf00`. So in 116.9.0 the colour query is treated as supported for every valid Bluetooth device, regardless of the remote capability bitmap.
- The `0x810B` response handler is `:pswitch_1e` (line 3629; the packed-switch table maps `0x8100 + 11 = 0x810B` to it). It:
  1. reads the status int from the payload; non-zero logs `handleRecvEarBudsColorID Status is failed…` and returns;
  2. requires payload length `> 1` (otherwise logs `The length of data is 1, not valid when receive Earbuds colorID.`);
  3. reads **one unsigned byte at offset 1** (`LD5/c.p(bytes, 1, 1, false)`) as `colorId`;
  4. sends `Handler.obtainMessage(0x11 /* 17 */, colorId, -1, address)`.
- `HeadsetCoreService$e.handleMessage` (`smali/com/oplus/melody/btsdk/multidevice/HeadsetCoreService$e.smali` lines ~4000–4050) handles message 17: looks up `DeviceInfo` by address, logs `MSG_RECEIVE_COLOR_ID`, calls `DeviceInfo.setColorId(message.arg1)` (line 4043) and broadcasts `BluetoothReceiveData(0x100026 /* 1048614 */, deviceInfo)` (line 4048).
- An exhaustive scan of `DeviceInfo.setColorId(I)` call sites in the 116.9.0 smali finds only four: `HeadsetCoreService$e` (the `0x810B` path above), `C9/a.onChanged` (copies a stored DB colour into `DeviceInfo` when `getColorId() == -1`), and `earphone/L.a1` (`fillDeviceInfoColor`, lines 6123/6322). **No parser derives colour from a DeviceInfo payload other than the `0x810B` response, and no call site parses a colour out of the product-ID integer.**

**116.5.0 sources (same design, proven):**
- `sources/com/oplus/melody/btsdk/protocol/commands/c.java:3372–3378`: `h(String)` logs `getEarBudsColorID UNSUPPORTED cmd=0x…` when `!this.f14726c.c(267, str)`, else sends `this.f14725b.a(str, 267, E5.b.f1586b)` — command 267 = `0x010B`, empty payload.
- `sources/q5/C1354a.java:13–46`: `f22382a` capability-bitfield→command arrays and base set `f22383b = {256, 257, 258, 259, 260, 267, 3840, 3844, 269, 3843, 262}` — includes 267.
- `sources/A5/b.java:35–44`: `ProtocolManager.c(cmd, address)` = valid address && (base set contains cmd || per-device set contains cmd); per-device set is populated from the remote capability bitmap in `commands/c.java:100–152` (`handleRecvRemoteCapability` → `f388a.put(str, set)`).
- `sources/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.java:594–603`: handler case 17 `MSG_RECEIVE_COLOR_ID` → `deviceInfoF11.setColorId(message.arg1)` and `BluetoothReceiveData(1048614, deviceInfo)`.
- WinMelody already defines `CmdQueryColorId = 0x010B` (`Core/Services/OppoProtocol.cs:53`) but never sends it and has no `0x810B` case in `PodManager.cs:93–105` (its handshake only sends `0x0103` and `0x0100`, `PodManager.cs:239–249`).

#### 2.2 `DeviceInfo.getColorId()` and the whitelist `defaultColor` fallback

- `DeviceInfo.mColorId` initialises to `-1` (`sources/com/oplus/melody/btsdk/api/data/DeviceInfo.java:41, 138`).
- `DeviceInfo.getColorId()` (`DeviceInfo.java:211–223`; 116.9.0 `smali/com/oplus/melody/btsdk/api/data/DeviceInfo.smali` line 1820+): if `mColorId < 0`, it looks up the whitelist entry for `(productId, deviceName)` and returns its `SupportDeviceConfig.getDefaultColor()`; otherwise returns `mColorId`. `SupportDeviceConfig` is constructed from `WhitelistConfigDTO` (`btsdk/manager/support/SupportDeviceConfig.java:17–52`).
- `WhitelistConfigDTO.defaultColor` defaults to `-1` when absent (`WhitelistConfigDTO.java:5174`; `copy$default` line 4836).
- `EarphoneUtils.w(int colorId, String productId)` (`sources/com/oplus/melody/model/repository/earphone/K.java:432–450`; 116.9.0 `smali_classes3/com/oplus/melody/model/repository/earphone/N.smali` line 2936, same logic):
  1. `colorId != -1` → return it unchanged;
  2. whitelist entry `Q6.a.f().c(productId, null)` has `defaultColor != -1` → log `resolveProductColor <n> by <pid>` and return it;
  3. otherwise, if brand is `realme`: return `0` when `supportSpp`, else `1`; otherwise return `colorId` (`-1`).
- `I.V0(DeviceInfo)` (`sources/com/oplus/melody/model/repository/earphone/I.java:875–905`; 116.9.0 `L.a1`, line 6025) — called on ACL connect-state change (`sources/l6/g.java:105–119`): if `deviceInfo.getColorId() >= 0` return; else if DB row `melody_equipment` has a colour `>= 0`, copy it into `DeviceInfo` and return; else fetch whitelist by `(productId, deviceName)`; **if `E.r(app)` (package `com.heytap.headset`) or whitelist is null, return**; if realme+SPP return; else `K.w(...)` and, if `>= 0`, `setColorId` and persist via `b1(...)` (`I.java:1093–1108`).
  - `E.r(context)` = package name equals `"com.heytap.headset"` (`sources/com/oplus/melody/common/util/E.java:506–508`); 116.9.0 `S.s(Context)` (`smali/com/oplus/melody/common/util/S.smali` line 3338) is the same check. So in this export APK, `fillDeviceInfoColor` is a no-op; the catalogue fallback only exists inside `DeviceInfo.getColorId()`.
- Database path: `I.R0(addr, colorId, name, pid)` (`I.java:272–296`) resolves `K.w(colorId, pid)` and stores a `melody_equipment` row with `colorId`; `I.K0(DeviceInfo)` (`I.java:556–561`) and `I.n1(...)` (`I.java:1956–1968`) update it from `deviceInfo.getColorId()`. The Room schema is `melody_equipment(macAddress PK, productId, colorId NOT NULL, name, …)` (`sources/com/oplus/melody/model/db/v.java:37`).
- `DeviceCardDO.getDeviceColor` (`sources/V6/C1495a.java:146–150`): `deviceInfo.getColorId()`; if `-1`, falls back to `EarphoneDTO.getColorId()` from the DB. The DB observer `C9/a.onChanged` (116.9.0 `smali_classes3/C9/a.smali` ~4100–4120) likewise copies DB colour into `DeviceInfo` when it is `-1`.
- `Q6.a`/`Q6.b` (`WhitelistRepository` client/server) obtain whitelist entries via content provider `find_whitelist` (`sources/Q6/b.java:49–90`, `common/util/J.java:242–248`), backed by the bundled encrypted whitelist in this build (see report 01).

#### 2.3 Colour validation and request gating

- Signing helper `SmartHomeIotCallHelperServerImpl.n(map, biFunction)` (`sources/com/oplus/melody/model/net/x.java:359–391`; 116.9.0 `smali_classes3/com/oplus/melody/model/net/E.smali` `n` at line 1994): reads `map.get("color")`; parses with `y.b(-1, obj)` (`sources/com/oplus/melody/common/util/y.java:21–41`, returns fallback `-1` for non-numeric); if `< 0 || > 16` it logs `检测到颜色错误：<n> pid=<pid>`; if the parsed value is `-1` it **throws** `c6.l.e(0, msg)` before building headers/signing; if it is `> 16` it logs a warning but continues to sign/send.
- `q4.C1353a` (`DevicePicRepository.b`, `sources/q4/C1353a.java:30–57`): returns early with `requestPicUrls: invalid productId=… colorId=…` when `colorId < 0` or pid is empty; cache key is `pid_color`.
- `R6.j` (`DeviceResUtils`): `b`/`c` return `""` and `h`/`i` return a completed `""` future when colour is `-1` (or pid/address empty) (`sources/R6/j.java:88–100, 139–165`).
- `DeviceCardDO` constructor unconditionally calls `R6.j.b(...)`/`c(...)` (`sources/V6/C1495a.java:142–143`); with colour `-1` those return `""`.

#### 2.4 What this means for `063C14` (proven)

- **116.9.0 export whitelist (decrypted from repo-root APK for this report):** read `res/raw/heymelody_app_whitelist.json` (7,086 bytes, decoded from the APK), AES-256-GCM decrypt with the certificate-DER SHA-256 key (`49:BD:5F:…:8E:3E`), GZIP inflate → 102,363-byte JSON, 82 `compatWhiteList` entries. `defaultColor` occurs exactly **3** times: `060410`, `060810`, `050410`, all `0`. `063C14` (`OnePlus Buds 3`, brand `OnePlus`, `type T1`, `supportSpp true`) has **no `defaultColor`** and no `color`. No colour-name strings exist (`has Metallic=false`).
- **Consequence:** in 116.9.0, `N.w(-1, "063C14") == -1`, and `DeviceInfo.getColorId()` returns `-1` until the `0x810B` handler (or a previously persisted DB colour) sets `mColorId`. The official app would therefore not request any `(control|fetch|picture)` asset for `063C14` without a device-reported colour. `Data/DeviceModels.json` (137 entries) also has no `defaultColor` for `063C14` (and no `color` field anywhere in either dataset).
- The project guide's colour mapping for `063C14` (`3 → Metallic Blue`, `2 → Splendid Silver`, `4 → Space Gray`) is not stored in either catalogue; it must have come from observing downloaded packages/product pages. The low-byte-of-model-ID theory (`HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md:13–35`) is likewise not implemented in HeyMelody; treat it as unverified. (Colour names could come from the server `DiagnosisConfigDTO.colorList` `ColorMap{colorId,name}` schema (`sources/com/oplus/melody/common/data/DiagnosisConfigDTO.java:324–412`), but no consumer or data for it exists in these datasets.)

### 3. Official artwork package families

| Family | API (116.9.0 `net/G.smali`; 116.5.0 `net/z.java`) | Request body (after base fields) | Response model / URL field | Cache key (`filesDir/melody-model-download/…`) | Notes |
|---|---|---|---|---|---|
| `control` | `POST v1/earphone/resource/control` (generic `resource/{type}`) | `productId`, `color` | `ResourceInfoDO`; **control URL = `cartoonUrl` → `animUrl`**, `imgUrl` → `imageUrl`, `url`, `productId`, `sha256` | `control_{pid}_{color}` | `Z7/e` calls `n.k(color, "control", pid)`; `Z7/i` picks `getAnimUrl()` when type equals `"control"`, else `getUrl()` (`Z7/i.smali` ~520–590; 116.5.0 `Y6/d.java:85–91`). |
| `fetch{moduleId}` | `POST v1/earphone/resource/fetch` | `productId`, `color`, `moduleId` | `ResourceFetchDO` `{fileName, resourceDescription, resourceName, resourceUrl, sha256}` | `fetch{moduleId}_{pid}_{color}` | Dispatched when the internal key starts with `fetch`; the supplier parses `substring(5)` as moduleId (`Y6/h.java:224–230`; 116.9.0 `Z7/m.smali` fetch branch); `V6/a.java` default branch calls `m.j(color, moduleId, pid)` then `h.c(dir, getResourceUrl(), getSha256())` (`N8/C0504z.java` default case). Module 14 = detail 3D model (`config.json` `model3D`/`modelWebp`, `S6/d.java`), loaded in `u6/C1476c.java:52–60`; other call sites use modules 3, 4, 5, 7, 10, 12 (e.g. `A9/a.java:555`, `c8/b.java:43`, `l7/l.java:587`, `H4/C1011c.java:149`, `o6/h.java:102`, `TutorialGuideFunctionsActivity.java:58`). |
| `popup` | 116.9.0: `POST v1/earphone/personalize/get_default_theme` via client opcode 2005 (`SmartHomeIotCallHelper.d(color, pid, language)`); 116.5.0 mapping `x.d` → `q(4)` → `s(3)` → `z.i` | `productId`, `language`, `color` | `Z7/i` (cookie 1) receives the hash-validated popup directory `File` (`Z7/m` popup branch supplies it via `LC8/a` case 0x14 → `Z7/a.k(dir)`); if the directory exists it returns it immediately, otherwise it calls `n.d(...)`, then a theme parser (`model/db/l` case 2) and `F9/h`. 116.5.0 popup handler `y6.j` is missing from the jadx tree, so the exact response→download glue is not fully readable | `popup_{pid}_{color}_normal`, `popup_{pid}_{color}_night` (legacy read fallback `popup_{pid}_{color}`) | 116.9.0 dispatch (`Z7/m` popup branch, lines ~175–200) never calls `resource/popup`: it goes through `Z7/i` → `get_default_theme`. `resource/popup` exists in the Retrofit interface and is used by the guide/Python downloader, but the only `n.k` (resource/{type}) call site in 116.9.0 (`Z7/e`) is the non-popup/non-fetch (control) branch. **Treat 116.9.0 popup resolution via default-theme as proven; whether `resource/popup` still works live is unknown.** |
| personal dress / theme popups | `personalize/list_theme`, `list_series`, `list_series_theme`, `get_default_theme` (and download via `AbstractC1564a.c`) | `productId`, `color`, `language`/`seriesId` | `PersonalDressInfoDO` (`animUrl`, `darkAnimUrl`, `animSHA256`, `darkAnimSHA256`, `themeIdentifier`, `title`, …) | `popup_{pid}_{color}_{normal|night}` (themeId empty or `"1"`) or `popup-{pid}-{color}-{themeId}-{normal|night}` (other themes); previews/tone/card in `filesDir/melody-model-dress/<dir>/<destName>`; custom dress `filesDir/custom-dress/popup-{pid}-{color}-{dressId}` | `personaldress/e.java:876–914` and `:917–939`; `h7/C1018a.java:647–660`. Not needed for default hero artwork. |
| picture URLs (non-ZIP) | `v1/earphone/firmwareImage` (`imageInfoList: [{productId, language, color}]`) and `v1/earphone/firmwareCoverImage` (`productId` list) | see left | `DevicePictureInfoDO` (`productId`, `color`, `boxImage`, `connectedImage`, `leftEarImage`, `rightEarImage`, `unconnectedImage`, `upgradeImage`, `listImage` + `…Info` fields) / `CoverImageInfoDO` | in-memory `pid_color → boxImage` map (`o6.j`) | `q4/C1353a.java:30–57` skips colour `< 0`; `zenmode/r.java:61–78` stores `getBoxImage()` into the map; used by scan/device-list (`K4/k.java:615–637`, `ScanViewModel.java:174`, `MyDeviceListViewModel.java:88–89`). Not a replacement for the control package's high-res artwork. |
| built-in fallback | bundled asset in APK | — | `assets/export/melody_ui_img_capsule.webp` (neck: `melody_ui_neck_img_capsule.webp` for type `N`; OWS: `melody_ui_ows_img_capsule.webp`) | copied to `filesDir/android_asset_export/…`, exposed via FileProvider | `sources/R6/j.java:55–86`; 116.9.0 `smali_classes3/t8.1/j.smali:342, 450`. Used when no cached capsule URI exists. |

**`config.json` inside packages (proven schema):**
- Parsing: `R6.A.d(File, Class)` (`sources/R6/A.java:53–60`) reads `<dir>/config.json` with Gson and sets `rootPath = dir.getAbsolutePath()`; base class `S6.i` has `rootPath` and `stringsFile` (`S6/i.java:5–23`). Missing/invalid config throws `parseConfig failed <dir>` (propagates as a failed future in the `thenApplyAsync` stages).
- `control`: `S6.b` (`ControlSourceDO`) fields with JSON names (`S6/b.java:8–45`): `boxImageRes`, `capsuleImageRes`, `capsuleVideoRes`, `detailImageRes`, `discoveryStates` (`S6.f`: connected/connecting/ready/error/pairing/init/backConnected states, `forceDarkAllowed`, `minVersion`), `hearingEnhancementAnimRes`, `hearingEnhancementRes`, `leftImageRes`, `rightImageRes`, `lottieResList`, `leftLottieResList`, `rightLottieResList`. Each resource is `MelodyResourceDO` (`path`, colours, text, margins, `url`, `luminance`, …; `sources/com/oplus/melody/model/zipdata/MelodyResourceDO.java`).
- Path resolution: `C1018a.G/H` (`sources/h7/C1018a.java:180–196`) = `new File(rootPath, resource.path.replace("{NIGHT}", night ? "-night" : ""))` and an exists check. `{DPI}` substitution exists in `C1018a.s` (lines 612–631, `w710dp`/`xxxhdpi`/`xxhdpi` + `-land` fallbacks) for other zip resources.
- Consumers: `R6.h` box image chooses `detailImageRes` when `E.j() >= 38`, else `boxImageRes` (`sources/R6/h.java:45–68`) and capsule video uses `capsuleVideoRes` (`:69–84`); `DetailRepository` fills `DetailSourceDTO.picFilePath` from `detailImageRes` (`B8/g.java:86–113`) and `modelFilePath`/`webpFilePath` from `fetch14` `model3D`/`modelWebp` (`l6/h.java:142–181`); detail screen tries `fetch14` first and falls back to `control` `detailImageRes` (`u6/C1476c.java:43–60`, `RunnableC0851m.java:96–154`).
- Discovery/popup config: `N8/v0.java:55–69` shows `getZipConfig` preferring `{pid}_popup_{color}` (`discoveryStates`), falling back to `{pid}_control_{color}`, or merging popup over control config.

**Package file inventory per the project guide (not re-verified here against a live download):** `HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md:53–75` lists for `control_063C14_3`: `res/image/img_detail.png`, `img_capsule.png`, `img_box.png`, `img_left.png`, `img_right.png`, `res/video/capsule.webp`, `res/raw/*.json` (Lottie); for `popup_063C14_3`: `res/image/connected_box.png`, `connected_buds.png`, `disconnected.png`, `res/video/boot.mp4`. The code proves these are located via `config.json` resource paths, not hardcoded names; actual filenames/paths for `063C14` colour 3 need a live download to verify (the guide's `img_detail.png` etc. are plausible but unconfirmed in this ticket). Note the guide's `popup_063C14_3` directory name lacks the `_normal`/`_night` suffix the app uses.

### 4. Endpoint, region, signing and HTTP rules

#### 4.1 Host and region selection (proven)

- `CountryCodeUtils` (`sources/com/oplus/melody/common/util/C0824f.java:16–73`; 116.9.0 equivalent `com.oplus.melody.common.util.m`, `smali/K6/a.smali:33–46`):
  - Country code = first non-empty of system properties `DynamicAreaHost.USER_PI_REGION`, `DynamicAreaHost.TRACK_OP_REGION`, `ro.vendor.oppo.regionmark`, `ro.build.region`; else `Locale.getDefault().getCountry()`; else `"SG"`; uppercased.
  - `IN` → `in`; EU list (`AT BE BG CH CY CZ DE DK EE ES EUEX FI FR GB GR HR HU IE IS IT LI LT LU LV MT NL NO PL PT RO SE SI SK TR`) → `eu`; `CA`, `US` → `us`; everything else → `sg`.
  - Host = `iot-earbuds-{region}.allawnos.com`; base URL `https://{host}/`.
- HeyMelody picks **one** host per install. WinMelody's loop `["in", "eu", "us", "sg"]` (`EarbudAssetService.cs:19,110–128`) is a WinMelody addition; it is harmless for `in`/`sg` (same key) but its `eu`/`us` attempts use the wrong HMAC key (§4.2).

#### 4.2 Per-host HMAC key selection (proven)

- `GlobalUrlImpl` (`sources/J5/C1107a.java:19–84`, 116.9.0 `smali/K6/a.smali:50–145`):
  - Computes `SHA-256(host)` (lowercase hex).
  - Switches on the digest:
    - `9a5a8431…` (`iot-earbuds-in.allawnos.com`) → key constant #1;
    - `fae5b3fe…` (`iot-earbuds-sg.allawnos.com`) → key constant #1 (same as `in`);
    - `daa3ce44…` (`iot-earbuds-us.allawnos.com`) → key constant #2 (different);
    - `5d2979b1…` (`iot-earbuds-eu.allawnos.com`) → key constant #3 (different);
    - default → logs `getKey unknown <host>` and uses an empty key (Base64-decoding `""`), so signing produces an HMAC with a zero-length key.
  - Constant #1 Base64-decodes to the 24-byte UTF-8 secret already present in `Core/Services/EarbudAssetService.cs:17` and `heymelody_images/heymelody_downloader.py:19` (not repeated here; report is public).
  - The constants are Base64 strings (decoded with `Base64.decode(str, 8)`, the Android URL_SAFE flag, in 116.5.0) and turned into `new SecretKeySpec(bytes, "HmacSha1")` (`sources/com/oplus/melody/model/net/u.java:114`; 116.9.0 `E$b` field `b:Ljavax/crypto/spec/SecretKeySpec;`).
- Consequence: the guide's statement "Secret Key (Base64 decoded …)" is true only for the `in`/`sg` hosts; `eu` and `us` each use a different secret.

#### 4.3 Request body and HMAC-SHA1 signing (proven)

- `SmartHomeIotCallHelperServerImpl` (`sources/com/oplus/melody/model/net/x.java`; 116.9.0 `smali_classes3/com/oplus/melody/model/net/E.smali`):
  - Constructor (`x.java:109–114`; `E.smali` ctor):
    - `versionCode` = `Integer.toString(E.i(app))` / `S.i(app)`. `E.i`/`S.i` returns the value initialised from manifest **`<meta-data android:name="versionCode">`** (`E.java:367–372, 459–488`; 116.9.0 `S.i` line 2209, `S.q` lines 2865–2975 sets `S.j` at line 2974). In the 116.9.0 APK that meta-data is **`16009000`**; in the 116.5.0 resources it is `16005000`. It is **not** `packageInfo.versionCode` (`116009000`) and not the whitelist versionCode (`116009000` = business 16009000 + 100000000, see report 01).
    - `channel` = `E.r(app) ? BaseHealthModule.TRACK_CERVICAL_REMIND : "1"` (`x.java:112`), where `TRACK_CERVICAL_REMIND = "2"` (`sources/com/oplus/melody/alive/component/health/module/BaseHealthModule.java:20`) and `E.r` = package `com.heytap.headset` (`E.java:506–508`). 116.9.0 `E` ctor: `S.s(app) ? "2" : "1"`; `S.s` is the same package check (`S.smali:3338`). Since the repo-root APK's package is `com.heytap.headset`, **116.9.0 sends `channel: "2"`**. The `com.oplus.melody`/other flavours would send `"1"`.
    - key alias `"pall"` (`E.r` field / `x.f15096l`).
  - Body base map (`x.o()`, `x.java:393–399`; 116.9.0 `E.o()` line 2369): `platform: "android"`, `channel`, `versionCode` (strings).
  - Operation parameters are added by each method:
    - `k(color, type, productId)` → `productId`, `color` (string) then `v1/earphone/resource/{type}` (`x.java:328–347`; 116.9.0 `E.k` line 1825).
    - `j(color, moduleId, productId)` → `productId`, `color`, `moduleId` then `v1/earphone/resource/fetch` (`x.java:318–325`).
    - `d(color, productId, language)` → `productId`, `language`, `color` then `v1/earphone/personalize/get_default_theme` (`x.java:146–152` via `q(4)`→`s(3)`→`z.i`).
    - `h`, `i`, `g`, `e`, `l`, `c`, `f` → other endpoints as listed in §3/§4.4.
  - Signing (`x.n`, `x.java:359–391`; 116.9.0 `E.n` line 1994):
    1. colour validation (§2.3);
    2. headers map: `Content-Type: application/json`, `appid: earphone`, `ts: System.currentTimeMillis()` as string, `nonce: UUID.randomUUID().toString()`, `sv: v1`;
    3. `strM = JSON(map)` (116.5.0 `common/util/n.m`; 116.9.0 `common/util/x.i`), UTF-8 bytes;
    4. `Mac.getInstance("HmacSha1")`, init with the host's `SecretKeySpec`, `doFinal(bytes)`, lowercase hex (`y.d`; 116.9.0 `K.c`);
    5. add header `sign: <hex>`, then call the Retrofit method with `(headersMap, bodyString)`.
  - Retrofit interface (`sources/com/oplus/melody/model/net/z.java:10–47`; 116.9.0 `smali_classes3/com/oplus/melody/model/net/G.smali`): `@Hb.j`/`@Ldd/j` = header map; `@Hb.a`/`@Ldd/a` = body string; `@Hb.s("type")`/`@Ldd/s("type")` = path. Since the header map is exactly the six fields above, **`platform`, `channel`, `versionCode` are not HTTP headers** in 116.5.0 or 116.9.0; they are body fields. The guide lists them under "Mandatory HTTP Headers" and WinMelody sends them as headers as well as in the body; extra headers are probably ignored by the server (unknown), but they are not what the official client does.
  - OkHttp client (`sources/com/oplus/melody/model/net/g.java`): connect 10 s, read/write 20 s, `retryOnConnectionFailure=true`, `Proxy.NO_PROXY`, interceptors: `net.e` (Melody-Download-Uuid handling), `net.f` (returns synthetic HTTP 406 `"network request disabled"` when `o6.k.c()` is false), `pb.a` (HttpLoggingInterceptor). No explicit `User-Agent: okhttp/4.11.0` header is set in code; the guide lists that UA but it is not proven from the app code (likely the default OkHttp UA of whatever bundled version).

#### 4.4 Response handling and endpoint list (proven)

- Envelope: `MelodyResponse<T> { code:int, data:T, msg:String }` (`sources/com/oplus/melody/model/net/d.java:5–30`). Success iff `code == 0 || code == 200`, otherwise `MelodyException(code, msg)` (`net/m.java:102–113`).
- Endpoint list (identical in 116.5.0 `net/z.java` and 116.9.0 `net/G.smali`):
  - `POST v1/earphone/resource/fetch` → `ResourceFetchDO`
  - `POST v1/earphone/resource/{type}` → `ResourceInfoDO` (`type` = `control`, `popup`, …)
  - `POST v1/earphone/personalize/list_series` → `List<PersonalDressSeriesInfoDO>`
  - `POST v1/earphone/personalize/list_series_theme` → theme list
  - `POST v1/earphone/personalize/get_default_theme` → default theme
  - `POST v1/earphone/personalize/list_theme` → theme list
  - `POST v1/earphone/firmwareImage` → per-colour `DevicePictureInfoDO` list (`imageInfoList`)
  - `POST v1/earphone/firmwareCoverImage` → cover image list
  - `POST v1/earphone/firmwareInfo`, `POST v1/earphone/policyResources`, `POST v1/earphone/meditate` → non-artwork/firmware/zen.
- `ResourceInfoDO` JSON names (`sources/com/oplus/melody/model/net/data/ResourceInfoDO.java:18–31`; 116.9.0 `smali_classes3/com/oplus/melody/model/net/data/ResourceInfoDO.smali:75–99`):
  - `animUrl` ← **`"cartoonUrl"`** (control ZIP URL)
  - `imageUrl` ← `"imgUrl"`
  - `productId` ← `"productId"`
  - `sha256` ← `"sha256"`
  - `url` ← `"url"` (popup ZIP URL when `resource/popup` is used)
- `ResourceFetchDO` fields (`ResourceFetchDO.java:15–19`): `fileName`, `resourceDescription`, `resourceName`, `resourceUrl`, `sha256`.

#### 4.5 CDN/ZIP download request (proven)

- `x.a(url, sha, algorithm, listener)` (`sources/com/oplus/melody/model/net/x.java:117–136`; 116.9.0 `E.a` line 139): generates a UUID, registers progress listener in `net.g.f15062b`, then `GET` the absolute `url` via `z.l(@Url String, @HeaderMap Map)` (`z.java:44–46`) with only header `Melody-Download-Uuid: <uuid>`. The `net.e` interceptor strips that header before the call and wraps the response body in a progress-reporting body (`net/e.java`, `net/i.java`, `net/j.java`). No HMAC/appid headers are attached to the download GET.
- After response, `C0805m(uuid, expectedSha256, algorithm, url, 1)` is applied (`x.java:135`). Its `apply` body is not decompiled by jadx (`sources/com/oplus/melody/app/discovery/C0805m.java:33–45`), so the exact failure path is not directly readable; what is proven is that the expected `sha256` string and algorithm `"SHA-256"` are passed into the download/validation helper (`Y6/h.c:124`, `Z7/n.c:566`) and that the project guide and Python downloader treat mismatch as a hard failure (delete zip, raise). **Inference:** the helper verifies the downloaded bytes against the expected SHA-256 and throws on mismatch.

#### 4.6 Differences from the integration guide and WinMelody's current code (proven)

| Item | Guide / `heymelody_downloader.py` / current `EarbudAssetService.cs` | Official 116.9.0 APK | Impact |
|---|---|---|---|
| `versionCode` in body | `"116009000"` (`guide:87–90,104,115`; downloader `:20,69`; `EarbudAssetService.cs:18,199,223`) | **`"16009000"`** (manifest meta-data `versionCode`; 116.5.0: `16005000`) | Signature is over body including this value; server tolerance unknown. |
| `channel` in body | `"1"` | **`"2"`** for package `com.heytap.headset` (`"1"` only for other flavours) | Same as above. |
| `platform`/`channel`/`versionCode` in headers | Sent as headers too | Only in JSON body; six headers only | Extra headers probably harmless; do not rely on them. |
| HMAC key | Single `in` key for all regions | `in`/`sg` key #1, `eu` key #3, `us` key #2, unknown → empty key | `eu`/`us` calls in WinMelody are mis-signed. |
| Region usage | Tries `in, eu, us, sg` in order | One region from device country/locale | Multi-region loop is a WinMelody choice; needs per-region keys. |
| Control URL field | Checks `cartoonUrl`, then `url`, then `resourceUrl` | Control = `cartoonUrl` (`animUrl`); popup = `url` | Current order is fine for control only; popup must use `url`. |
| Popup acquisition | `POST v1/earphone/resource/popup` | 116.9.0 code path uses `personalize/get_default_theme` (2005); `resource/popup` not called in app | Verify `resource/popup` live or emulate default-theme flow. |
| Colour default | Hardcoded `"3"` for `063C14` | No catalogue default for `063C14` → `-1` until `0x810B`/DB | Must capture/report colour or use explicit override. |
| SHA-256 mismatch | Logged only, ZIP still extracted (`EarbudAssetService.cs:148–160`) | Cache hit requires ZIP sha + dir hash; temp extract + rename only after verified download | WinMelody currently accepts tampered/corrupt art. |
| Cache layout | `%LOCALAPPDATA%\WinMelody\Assets\{pid}_{color}` (extract target); read checks `{pid}_{color}`, `control_{pid}_{color}`, `popup_{pid}_{color}` | `filesDir/melody-model-download/control_{pid}_{color}`, `popup_{pid}_{color}_{normal|night}`, `fetch{moduleId}_{pid}_{color}` + prefs hashes | Use a manifest/hash file rather than prefs; keep per-package-type keys. |
| Config/assets | Fixed filename candidates (`img_detail.png`, etc.) | `config.json` resource descriptors + `{NIGHT}` substitution | Fixed names may break for other models/colours. |
| UA | `okhttp/4.11.0` | Not set explicitly in code (default OkHttp UA) | Unverified whether relevant. |

### 5. Integrity validation and cache layout

**Cache root and prefs (proven, both versions):**
- Directory: `new File(context.getFilesDir(), "melody-model-download" + File.separator + key)` (`sources/Y6/AbstractC1564a.java:53–55`; 116.9.0 `Z7/a.smali:187–240`).
- SharedPreferences name: `"melody-model-download"` (`R6.q.b("melody-model-download")`; 116.9.0 `Lt8/q;->c("melody-model-download")`). Per key: `<key>.zip` = expected ZIP SHA-256; `<key>` = SHA-256 of the extracted directory content (`C0827i.l(dir)`, `sources/com/oplus/melody/common/util/C0827i.java:218–220`, computed by `k`/`j` at `:166–216`: recursive traversal of files, sorted `File` listing, hashing file contents into one digest; not a digest of names).

**DownloadRepositoryServerImpl.c(key, url, sha256, listener)** (116.5.0 `sources/Y6/h.java:108–165`; 116.9.0 `Z7/n.smali:369–657`, proven):
1. If `url` or `sha256` is empty → failed future `"<key> url or fileSha256 is null"`.
2. If cache dir is a directory and `prefs["<key>.zip"] == sha256` and `prefs["<key>"] == hash(dir)` → return the dir immediately (no download).
3. Else if dir existed (hash or sha mismatch) → delete it.
4. `m.b().a(url, sha256, "SHA-256", listener)` → download + verify helper (116.9.0 `Z7/n.smali:566`).
5. On success (`y6.c` / `Z7/c`): unzip into `cacheDir/<random UUID>` via `C0827i.q` (`sources/com/oplus/melody/common/util/C0827i.java:278–339`: creates dir, reads `ZipInputStream`, rejects any entry whose canonical path does not start with the target canonical path — zip-slip guard), delete old target, rename temp dir into place (`C0827i.n`, `:235–241`), save both prefs (`<key>.zip` = sha256, `<key>` = hash(dir)), delete temp zip and temp dir; return final dir. Failures propagate as failed futures; no partial directory is published because extraction happens in a UUID temp dir and rename is last.
6. If `url` is missing/empty (`Z7/n.c` check before downloading) → failed future.

**Read-side validation (proven):**
- When callers resolve a cache key (`L8/h.java:55–61` case default; `U6/b.java` cases 4/5; 116.9.0 `C8/a.smali` pswitch_8 at line 305 for popup dir check, `Ca/b.smali` pswitch_10 at line 521 for control dir check): the dir `k(key)` is returned, but if `prefs[key]` exists and differs from the current directory hash, the directory is **deleted** (`C0827i.d`/`q.e`) and the returned dir no longer exists. A tampered cache is therefore discarded; offline afterwards yields a failed download rather than serving modified files.

**Dispatch (proven):**
- `AbstractC1564a` (`Y6/AbstractC1564a.java:20,63–111`; 116.9.0 `Z7/a.smali:29–62, 291–790`) defines:
  - `d(color, moduleId, pid)` → key `"fetch" + moduleId + "_" + pid + "_" + K.w(color, pid)`, type `"fetch{moduleId}"`, flag `false`.
  - `e(color, pid)` → key `"control_" + pid + "_" + K.w(color, pid)`, type `"control"`, flag `true` (listener notification for `control_resource`).
  - `h(color, z, pid)` → key `"popup_" + pid + "_" + K.w(color, pid) + "_night"`, type `"popup"`.
  - `i(color, z, pid)` → key `"popup_" + pid + "_" + K.w(color, pid) + "_normal"`, type `"popup"`.
  - `f(color, z, pid)` → `h(...)` if night-mode helper (`C1018a.M` / 116.9.0 `com.oplus.drs.core.d.v`) else `i(...)`; `C1018a.M` (`sources/h7/C1018a.java:230–235`) = if package is not `com.heytap.headset` or `C0730c.f10688l` then `resources.getBoolean(R.bool.melody_model_night_mode)` else `false`. (Overlay: night resources true, default false.)
  - `l(color, pid)` prefetches, in order over `["popup","control"]`: popup `_normal`; popup `_night` only when `!E.r(app)`/`!S.s(app)` (so skipped for `com.heytap.headset`); control. Called after statement/permission flows (`K5/RunnableC1167a.java:71–77`).
- `Y6/h.j` (`116.5.0`, lines 217–238) / `Z7/n.j` (`116.9.0`, line 1069): type starts with `"fetch"` → fetch branch; `"popup"` → popup branch; otherwise → control/generic `resource/{type}` branch. Callers pass `pid` as the file directory's productId.

**Offline nuance (proven, differs by version):**
- 116.5.0 control handler `y6.d.apply` case 0 (`sources/Y6/d.java:64–72`): `file.isDirectory() ? completedFuture(file) : mVarB.k(color, type, pid)…` — if the validated cache directory exists, the metadata API is **not** called; fully offline cache hits work at this layer.
- 116.9.0 control handler `Z7/e.apply` (`smali_classes3/Z7/e.smali`) calls `n.k(color, type, pid)` unconditionally before `Z7/i` → `h.c`; so the metadata API is hit every time and only the ZIP download is skipped when sha/dir hashes match. Offline reuse at this layer depends on in-memory caches (`DetailRepository` `ConcurrentHashMap` keyed `pid&color`, `R6.j` 1-minute `ControlSourceValue`). Popup branch explicitly returns the existing directory without calling `n.d` (`Z7/i` pswitch_0 `if (p1.isDirectory()) return completedFuture(p1)`).

### 6. Behaviour for unknown colour, missing packages, offline, non-063C14 devices

- **Unknown colour (`-1`):** metadata/sign helper throws before network (`x.n`/`E.n`). `DevicePicRepository` skips (`colorId < 0`). `DeviceResUtils` popup/box helpers return `""`; capsule lookup `a(...)` falls back to the APK-bundled capsule (`melody_ui_img_capsule.webp`) even when colour is `-1` because `b()` returns `""`. `K.w` would produce `-1` in directory keys (`control_063C14_-1`), but no download starts because `n.c` receives no valid URL/sha after the failed metadata call (and `x.n` would throw for the metadata call itself).
- **Colour reported outside 0..16:** `-1`/non-numeric throws; `> 16` logs `检测到颜色错误` but proceeds to sign/send (116.5.0 and 116.9.0 identical).
- **Missing package / API error (`code != 0/200`, or null `data`):** helper throws `MelodyException(code,msg)`; `Z7/i` (ResourceInfoDO case) returns 404 error when `ResourceInfoDO == null`; download future fails. Control: `DetailRepository.downloadDefaultSource` catches the exception and returns the in-memory cached `DetailSourceDTO` or `null` (`u6/C1476c.java:43–50`, `N8/v0.java:70–74`); the UI receives `null` (`RunnableC0851m.java:96–154`). Popup: no archive; `C1018a.t` prefers legacy `popup_{pid}_{color}` if it is a directory, else `popup_{pid}_{color}_normal`. Fetch14: `DetailRepository.downloadSource` falls back to `downloadDefaultSource` (control) when fetch fails (`RunnableC0851m.java:111–152`), so the hero image can still come from control.
- **Offline:** validated cache dir is reused when hashes match (116.5.0 control short-circuit; `c()` cache-hit path in both). If not cached/invalid: download fails; control returns in-memory cached source or null; capsule falls back to the bundled `melody_ui_img_capsule.webp`; popup prefetch failures are ignored (`K5/RunnableC1167a.java`, scan popup has a 120 ms timeout and proceeds, `K4/j.java:64–70`). The bundled capsule asset is the only artwork guaranteed offline because it ships inside the APK.
- **Non-`063C14` devices:** everything keys on `(pid, K.w(colour, pid))`; there is no device-specific branch for `063C14` in the asset pipeline. Models whose catalogue entry has `defaultColor` (3/82 export; 9/137 `Data`) can resolve a colour even before the device reports one, via `DeviceInfo.getColorId()`/`K.w`; realme models get `0` (SPP) or `1` (non-SPP) only when no `defaultColor` is present. Models without `defaultColor` (including `063C14`) stay `-1` until `0x810B`/DB sets a colour. Other modules (`fetch14` 3D model, popup, picture URLs) are requested only where feature call sites exist; WinMelody needs the control package for the hero image on all models.

### 7. What WinMelody currently does (gaps)

- `EarbudAssetService` (`Core/Services/EarbudAssetService.cs`):
  - `SecretKey` = `in`/`sg` key only (line 17); `AppVersionCode = "116009000"` (line 18); `Regions = ["in","eu","us","sg"]` (line 19).
  - Colour defaults to `"3"` whenever null/empty (lines 45, 90) — never reports "unknown".
  - Cache dir `%LOCALAPPDATA%\WinMelody\Assets` (lines 34–39); extract target `{productId}_{colorId}` (line 104); lookup checks `{pid}_{color}`, `control_{pid}_{color}`, `popup_{pid}_{color}` (lines 47–52) and fixed filenames + first PNG fallback (lines 58–80).
  - `FetchAndExtractAsync`: queries regions sequentially, `resource/control` only (line 194), body `{platform, channel:"1", versionCode:"116009000", productId, language:"en", color}` (lines 195–203), headers include platform/channel/versionCode/appid/ts/nonce/sv/sign/User-Agent (lines 221–229), HMAC-SHA1 over `JsonSerializer.Serialize(bodyObj)` bytes (lines 205–213). Reads `cartoonUrl` / `url` / `resourceUrl` and `sha256` (lines 241–251).
  - On download: computes SHA-256 and only **logs** mismatch, then still extracts (lines 148–160); `ZipFile.ExtractToDirectory(tempZip, targetDir, overwriteFiles: true)` (line 160) directly into final dir with no hash/manifest; no `config.json` parsing; extracts popup folder never (only query control).
- `Core/Models/DeviceProfileLoader.cs:190–201`: colour = catalog `defaultColor` if present, else `color`, else `"3"`; `DeviceCapabilities.ColorId` defaults `"3"` (`DeviceCapabilities.cs:26`).
- `UI/ViewModels/MainViewModel.cs:342–374`: reads `Capabilities.ColorId` (catalog-derived), checks local hero image via `EarbudAssetService`, otherwise shows `DefaultPlaceholderImage` and fires `EnsureHeroImageAsync`. It never uses a colour reported by the protocol.
- `PodManager`: no `0x010B` send, no `0x810B` parse (only product ID `0x0103` and capability `0x0100` etc.; `PodManager.cs:239–249`).
- `OppoProtocol.ParseProductId` (`OppoProtocol.cs:449–455`) parses the 4-byte product-ID response into 6 hex digits; no colour extraction.

### 8. Recommended constraints and design for WinMelody's asset pipeline

**Product/repo constraints**
1. Do not bundle, commit or redistribute official artwork, APK, decompiled code, signing keys or whitelist dumps; `.gitignore`/`AGENTS.md` rules stay. Keep `Assets/placeholder_earbuds.png` as the default UI asset. Downloaded official packages live only in the per-user local cache for the currently connected device/colour.
2. Treat the embedded HMAC secrets as proprietary material; do not print them in docs/logs or commit new copies. Reference the existing constant in `EarbudAssetService.cs` only if the runtime fetch is kept.
3. Fetch is best-effort and per-device: no shared/public artwork cache, no fetching by arbitrary PID/colour at startup without a connected or user-overridden device (privacy/load/ToS caution).

**Colour resolution**
1. Add `CmdQueryColorId = 0x010B` (already defined) to the post-capability handshake: send empty payload after `0x8100` capability response (as official 116.9.0 does), once per connection/address. Parse `0x810B`: require payload length ≥ 2, `payload[0] == 0`, colour = `payload[1]` (0..16); ignore/log otherwise.
2. Store `ReportedColorId` on the per-device state (keyed by Bluetooth address, persisted alongside the device record, not in the catalogue).
3. Resolution order for UI/asset requests: `ReportedColorId` (from 0x810B) → persisted per-MAC colour → explicit user override (if the user set one; for the single test device `063C14` an override of `3` is acceptable only as clearly labelled manual/test-device data) → catalogue `defaultColor` **only if present** → no colour (`null`), never silently `"3"`. For realme compatibility (only relevant if the 137-entry catalogue remains), reproduce `0` for SPP and `1` for non-SPP only when brand is realme and no `defaultColor`.
4. Block artwork requests when resolved colour is null or outside 0..16; show placeholder plus "Set colour" affordance (0..16 choices, with observed names for known models like `063C14` marked unverified). Log/report when 0x010B is unanswered or returns status != 0.

**Network client**
1. Pick region from Windows region/locale using the same mapping (`IN→in`, EU list→`eu`, `CA/US→us`, else `sg`) or make region an option; if multiple regions are attempted, select the matching HMAC key per host (`in`/`sg` key #1, `eu` key #3, `us` key #2); never sign `eu`/`us` with key #1. (Alternatively restrict to `sg`/`in` initially.)
2. Body signing: serialize exact body bytes once, HMAC-SHA1 with host key, lowercase hex. Body base: `platform:"android"`, `channel:"2"` for an export-equivalent (`com.heytap.headset`) client, `versionCode:"16009000"` (116.9.0 business version); add `productId`, `color` as strings. Headers: `Content-Type: application/json`, `appid: earphone`, `ts`, `nonce`, `sv: v1`, `sign`. Keep `platform/channel/versionCode` out of headers or leave harmlessly; define one canonical JSON serializer and unit-test its bytes.
3. Endpoints: control `POST /v1/earphone/resource/control` → use `cartoonUrl` + `sha256`; fetch `POST /v1/earphone/resource/fetch` with `moduleId` → `resourceUrl` + `sha256`; popup: either verify `resource/popup` live (`url` + `sha256`) or implement the 116.9.0-equivalent default-theme flow; do not assume `resource/popup` without verification. Accept HTTP 200 only when JSON `code` is `0` or `200`; surface `msg`/code.
4. ZIP download: plain HTTPS GET of the returned URL; require expected `sha256` (reject missing/empty); stream to temp file; compute SHA-256; on mismatch delete and fail (never extract). Timeouts/cancellation/retry/backoff; cap ZIP/file size.

**Cache and extraction**
1. Use a dedicated cache root (e.g. `%LOCALAPPDATA%\WinMelody\Assets\melody-model-download\<key>\`) with keys `control_{pid}_{color}`, `popup_{pid}_{color}_{normal|night}`, `fetch{moduleId}_{pid}_{color}`; store a JSON manifest per key: package type, pid, colour, expected sha256, actual sha256, directory hash, source URL, region, timestamp, file list, schema version.
2. Extract only into a fresh temp directory under the cache root; validate each ZIP entry against zip-slip; then atomically move to final key dir and write manifest. On read, verify manifest and directory hash; on mismatch/tamper delete and refetch. Keep a leftover-temp cleanup pass.
3. Parse `config.json` (`ControlSourceDO` / `DetailModelZipConfig`) and resolve asset paths via `MelodyResourceDO.path` with `{NIGHT}` substitution; choose `detailImageRes` as the main hero, `boxImageRes` as fallback; expose other resources later; never rely on `img_detail.png` hardcoding across models.
4. Optional secondary packages (`fetch14` 3D model, popup `_normal`/`_night`) only when a feature needs them and only for a resolved colour; keep popup default-theme/`resource/popup` verification separate from MVP.

**Failure states/UX**
1. Unknown/unreported colour → placeholder + colour selector; never request artwork for `-1`.
2. Package missing/404/non-zero code → placeholder; cache negative result short-term (e.g. per-session/short TTL) to avoid request storms; allow retry.
3. Offline → if manifest-valid cache exists, show it; otherwise placeholder, no blocking spinner; never show another colour's artwork as fallback (only neutral WinMelody placeholder).
4. SHA/integrity failure → delete bad data, log a diagnostic code (no secrets), show placeholder.

### 9. Verification steps

1. **Protocol capture on OnePlus Buds 3 (`063C14`):** after `0x0100`→`0x8100`, send `0x010B` empty payload; log raw `0x810B` response, verify status byte `0`, length ≥ 2, colour byte (expected `3` if the user's unit is Metallic Blue) and that `DeviceInfo`/state/persisted colour receive it. Repeat on reconnect to confirm it is reported each session. If the device does not answer or returns non-zero status, record that and rely on manual override (this is the main hardware unknown).
2. **Signing unit tests:** golden tests for (a) exact body bytes → lowercase HMAC-SHA1 hex for known body strings; (b) region mapping for sample country codes and host→key selection; (c) body includes `"channel":"2"`/`"versionCode":"16009000"` for 116.9.0-equivalent profile; (d) colour validation (`-1` rejected pre-network, `0..16` accepted, `>16` warning).
3. **Live API smoke test (manual, not committed):** with an explicit colour (e.g. `063C14`/`3` test override) call `resource/control` once; confirm `code:0`, `data.cartoonUrl`, `data.sha256`; download ZIP, verify SHA-256, inspect `config.json` keys and actual image paths; compare against the guide's file list. Separately check `resource/popup` and `personalize/get_default_theme` once to settle the popup path (record only status/field presence, not artwork).
4. **Cache/integrity tests:** corrupt downloaded ZIP → rejected, nothing extracted; tamper extracted file → next read deletes dir and refetches; zip with `../` entry → rejected; kill network mid-download → temp file/dir cleaned, old valid cache untouched; cache hit offline (valid manifest) → artwork shown; cache miss offline → placeholder.
5. **UI/state tests:** unreported colour → placeholder + selector; colour override persisted per MAC; switching devices shows per-device colour/art; non-`063C14` model with no defaultColor does not fall back to colour 3.
6. **Cross-check catalogue:** assert `063C14` has no `defaultColor` in `Data/DeviceModels.json`; assert only the 9 listed entries do; if the dataset is later replaced by an independently reconstructed catalogue, keep `defaultColor` handling data-driven (absent = unknown).

---

## Open questions / evidence still needed

1. **Does a physical `063C14` answer `0x010B`?** The official code sends it after `0x8100` and treats it as base-supported, but no HCI/SPP capture or device log exists in the workspace. Need a real capture of `0x810B` (status/length/colour value) on the test device, and check whether it stays `3` across firmware versions.
2. **What does `0x810B` return for non-`063C14` models,** and do any firmwares omit it or return multi-byte/other encodings? The parser assumes 1 byte at offset 1; only hardware testing across models can confirm.
3. **Server tolerance for older request fields:** does the asset API still accept `versionCode:"116009000"` and `channel:"1"` signed with the `in` key (as the guide/Python downloader/current WinMelody do), or does it validate `16009000`/`"2"`? A controlled live metadata request would settle it; otherwise use the 116.9.0-exact values.
4. **Popup path in 116.9.0:** confirm what `v1/earphone/personalize/get_default_theme` returns and how `Z7/i`/`F9/h` turn it into `popup_{pid}_{color}_{normal|night}` (the 116.5.0 popup handler `y6.j` and parts of `F9/h` could not be cleanly decompiled/identified); and whether `POST /v1/earphone/resource/popup` still responds successfully. Until verified, keep popup out of the critical path.
5. **ZIP SHA-256 verification failure path:** `C0805m.apply` (116.5.0) / 116.9.0 equivalent were not decompiled; prove that mismatch deletes the temp file and fails the future (the guide and downloader do, but the app body is unread), and determine whether the algorithm string is always `"SHA-256"` for resource ZIPs.
6. **Night-mode selection helper in 116.9.0:** `Z7/a.f` calls `com.oplus.drs.core.d.v(Context)`; I did not locate/read that method in the obfuscated classes. In 116.5.0 it is `C1018a.M` (package guard + `R.bool.melody_model_night_mode`); verify 116.9.0 equivalence before relying on `_night` popup selection.
7. **Actual package inventory for `063C14` colour 3** (filenames under `res/image`, `res/video`, Lottie JSON, whether `res/raw/*.json` matches the guide) is only documented by the project guide, not re-downloaded/verified in this ticket. Also which `detailImageRes`/`boxImageRes` values `config.json` actually uses for `063C14`.
8. **Colour names and mapping (`3`/`2`/`4` for `063C14`):** no primary source in either APK/catalogue; product pages or downloaded asset package inspection needed if WinMelody wants display names. If colour override UI is built, names should be marked unverified.
9. **Server-side semantics of `resource/control` vs colour validity:** are colours outside the device's real set (e.g. `0`, `16`, unknown for that model) served default art, 404, or a different colour? No live probing done; WinMelody should avoid probing arbitrary colours.
10. **116.9.0 export whitelist vs `Data/DeviceModels.json`** for other models: report 01 covers the differences; for colour handling only the `defaultColor` 3-entry fact matters, but if WinMelody later adopts a different catalogue, re-check which entries carry `defaultColor`.
11. **`ResourceUtils` DPI placeholder**: control `config.json` paths use `G/H` (`{NIGHT}` only); whether any control package paths contain `{DPI}` (resolved by `C1018a.s` for other zip types) is unverified for `063C14`; parser should handle both placeholders defensively.

---

## Sources

### Workspace files (WinMelody; public / local)

- `Core/Services/EarbudAssetService.cs:15–258` — current asset fetch pipeline (key, versionCode, regions at 17–19; default colour at 45, 90; cache dirs/asset candidates at 34–85; fetch at 99–189; request/sign/response at 191–257; SHA mismatch only logged at 148–160).
- `Core/Services/IEarbudAssetService.cs:7–12` — asset service interface.
- `Core/Services/OppoProtocol.cs:19–140` (constants; `CmdQueryColorId` at 53), `:449–455` (`ParseProductId`).
- `Core/Services/PodManager.cs:90–119` (response switch, no `0x810B`), `:234–249` (handshake sends `0x0103` and `0x0100`).
- `Core/Models/DeviceProfileLoader.cs:137–143`, `:190–201` (default colour `"3"`, `defaultColor`/`color` mapping).
- `Core/Models/DeviceCapabilities.cs:26` (`ColorId` default `"3"`).
- `UI/ViewModels/MainViewModel.cs:342–374` (uses `Capabilities.ColorId`, placeholder, `EnsureHeroImageAsync`).
- `Data/DeviceModels.json` — 137 entries, top-level `versionCode: 16007000`; `063C14` entry has no `defaultColor`/`color`; 9 entries with `defaultColor`: `060410`, `060810`, `061010`, `060412`, `062C10`, `050410`, `050010`, `050810`, `050414`. SHA-256 identical to `OppoPodsManager-main/Data/DeviceModels.json`.
- `BudsTrayApp.csproj:23–37` — embeds `Data/*.json`, placeholder asset.
- `README.md:28, 62, 82` — artwork not bundled; local-only material rules.
- `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md:9–169` (PID/colour spec at 13–45; package/file catalog at 49–75; API/headers/body/HMAC/response at 78–130; downloader usage at 134–169).
- `heymelody_images/heymelody_downloader.py:19–173` (key/version constants 19–21; headers/signing 31–53; metadata 55–98; SHA-256 verify + extract 100–142; control+popup download 144–168).
- `OppoPodsManager-main/` — searched, contains no asset-download code (only static `Assets/`), so the fetch service is WinMelody-specific.

### 116.5.0 decompiled tree (`D:\WinMelody\sources\`, `resources\`; local-only)

- Version evidence: `sources/kotlin/coroutines/jvm/internal/DebugProbesKt.java:10`; `resources/AndroidManifest.xml` (package `com.heytap.headset`, `versionCode="116005000"`, `versionName="116.5.0"`, meta-data `versionCode=16005000`, `versionCommit=6da35a5`, `versionDate=260323`); `resources/res/values/bools.xml:22`; `resources/res/values-night/bools.xml:4`.
- Global URL / region / key: `sources/J5/C1107a.java:19–84`; `sources/com/oplus/melody/common/util/C0824f.java:16–73`.
- Network layer: `sources/com/oplus/melody/model/net/x.java:109–415`; `z.java:10–47`; `u.java:44–114`; `g.java`; `e.java`; `i.java`; `j.java`; `n.java:16–95`; `m.java:102–135`; `d.java`; `c.java`.
- DTOs: `sources/com/oplus/melody/model/net/data/ResourceInfoDO.java:18–31`; `ResourceFetchDO.java:15–19`; `DevicePictureInfoDO.java:18–33`; `PersonalDressInfoDO.java` (metadata fields); `sources/com/oplus/melody/model/zipdata/MelodyResourceDO.java`.
- Download/cache: `sources/Y6/AbstractC1564a.java:20–111`; `sources/Y6/h.java:34–239`; `sources/Y6/d.java:64–91`; `sources/Y6/b.java`; `sources/U6/b.java:54–67`; `sources/L8/h.java:55–61`; `sources/A9/a.java:550–581`; `sources/com/oplus/melody/common/util/C0827i.java:152–339`.
- Pipe consumers: `sources/u6/C1476c.java:22–93`; `sources/u6/C1475b.java:20–54`; `sources/u6/C1477d.java`; `sources/com/oplus/melody/model/repository/earphone/RunnableC0851m.java:96–154`; `sources/B8/g.java:86–113`; `sources/l6/h.java:142–181`; `sources/S6/b.java:8–141`; `S6/d.java:9–28`; `S6/i.java:5–23`; `S6/f.java`; `sources/R6/A.java:25–60`; `sources/R6/h.java:45–95`; `sources/R6/j.java:55–212`; `sources/h7/C1018a.java:180–196, 230–235, 612–660`; `sources/V6/C1495a.java:56–150`; `sources/V6/a.java` (fetch default branch); `sources/N8/C0504z.java` (default branch); `sources/N8/v0.java:55–74`; `sources/com/oplus/melody/model/repository/personaldress/e.java:876–939`; `sources/q4/C1353a.java:27–57`; `sources/com/oplus/melody/model/repository/zenmode/r.java:61–78`; `sources/K4/k.java:600–650`; `sources/K4/j.java:56–72`; `sources/K5/RunnableC1167a.java:71–77`.
- Colour resolution: `sources/com/oplus/melody/btsdk/api/data/DeviceInfo.java:41,138,211–223,594–607`; `btsdk/multidevice/HeadsetCoreService.java:594–603`; `btsdk/protocol/commands/c.java:100–152, 3372–3378`; `q5/C1354a.java:13–46`; `A5/b.java:35–44`; `btsdk/manager/support/SupportDeviceConfig.java:17–52`; `model/repository/earphone/K.java:432–450`; `I.java:272–296, 556–561, 875–905, 1093–1108, 1956–1968`; `common/data/WhitelistConfigDTO.java:4836, 5174`; `common/util/E.java:367–372, 459–488, 506–516`; `alive/component/health/module/BaseHealthModule.java:20`; `Q6/a.java`, `Q6/b.java:49–90`; `common/util/J.java:242–248`; `l6/g.java:105–119`; `d6/C0898a.java:74–76`; `common/data/DiagnosisConfigDTO.java:324–412`; `common/util/y.java:21–86`; `common/util/E.java:233–248, 506–520`.

### 116.9.0 APK (repo-root, decoded temporarily; smali paths relative to apktool output)

- `apktool.yml`: `versionCode: 116009000`, `versionName: 116.9.0`; decoded `AndroidManifest.xml`: `package="com.heytap.headset"`, meta-data `versionCode=16009000`, `ColumbusPublishVersion=16.9.0`, `versionCommit=55ee1af`, `versionDate=260723`.
- `smali/K6/a.smali` (`GlobalUrlImpl`) lines 33–46 (region host), 50–72 (host SHA-256), 84–145 (key switch/unknown).
- `smali/com/oplus/melody/common/util/S.smali` lines 2209–2227 (`i`), 2865–2975 (`q`, meta-data `versionCode` → `S.j` at 2974), 3338+ (`s`: package `com.heytap.headset`).
- `smali/R6/a.smali` lines 1340–1475 (base command set incl. `0x10b` at 1405).
- `smali/b7.1/d.smali` lines 104+ (`ProtocolManager.c`).
- `smali/com/oplus/melody/btsdk/protocol/commands/i.smali` (`PollCommandManager`): `D(String, f7.a)` from line 692; `0x810B` handler `:pswitch_1e` at 3629 (status/length/byte parse, handler message `0x11`); `0x8100` handler `:pswitch_28` at 4578, colour request at 4653–4660, init poll list at 4680–4760; packed-switch table at end of `D`.
- `smali/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.smali` (`mPollCommandManager` field); `HeadsetCoreService$e.smali` ~4000–4050 (message 17 handler, `setColorId` at 4043, `0x100026` broadcast at 4048).
- `smali/com/oplus/melody/btsdk/api/data/DeviceInfo.smali` `getColorId` at line 1820+.
- `smali_classes3/com/oplus/melody/model/repository/earphone/N.smali` line 2936+ (`w`); `L.smali` line 6025+ (`a1`, `setColorId` at 6123/6322); `smali_classes3/C9/a.smali` ~4080–4125 (DB→DeviceInfo colour copy, `setColorId` at 4116).
- `smali_classes3/com/oplus/melody/model/net/E.smali` (`SmartHomeIotCallHelperServerImpl`): ctor (versionCode/channel/"pall"), `a` at 139, `d` at 306, `k` at 1825, `n` at 1994 (colour check, headers, HmacSha1), `o` at 2369.
- `smali_classes3/com/oplus/melody/model/net/G.smali` (Retrofit endpoints at lines 32, 61, 96, 125, 154, 183, 212, 241, 270, 299, 328); `net/n.smali` (opcodes 2001–2013); `net/C.smali`, `net/e.1.smali` (`Melody-Download-Uuid`); `net/data/ResourceInfoDO.smali:75–99` (`cartoonUrl`, `imgUrl`, `productId`, `sha256`, `url`).
- `smali_classes3/Z7/a.smali` (`DownloadRepository`): clinit 29–62 (`popup`,`control`), `k` 187–240, `d` 291–383, `e` 385–464, `f/h/i` 465–596, `l` 689–790.
- `smali_classes3/Z7/n.smali` (`DownloadRepositoryServerImpl`): `c` 369–657, `j` 1069+; `Z7/m.smali` `get` 56–260 (dispatch fetch/popup/control); `Z7/e.smali` (control: `n.k` then `Z7/i`); `Z7/i.smali` (popup `File`→`n.d`/get_default_theme path; `ResourceInfoDO`→`getAnimUrl` for `control`/`getUrl` otherwise + `c(dir,url,sha)`); `Z7/c.smali` (unzip/temp UUID/prefs `melody-model-download`+`.zip`+dir hash); `Z7/f.smali`, `Z7/j.smali`.
- `smali_classes3/C8/a.smali` `:pswitch_8` at 305 (validated control dir), `smali_classes3/Ca/b.smali` `:pswitch_10` at 521 (validated popup dir, hash delete), `smali_classes3/t8.1/j.smali:342,450` (bundled capsule assets / `android_asset_export/`).

### URLs

- None fetched for this report. Host pattern from code: `https://iot-earbuds-{region}.allawnos.com/` with regions `in`, `eu`, `us`, `sg` (no live request was made).
