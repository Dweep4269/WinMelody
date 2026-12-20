# Touch/key remapping feasibility

Ticket: 03 — Touch/key remapping feasibility (research)
Target app: HeyMelody 116.9.0 (`com.heytap.headset`, versionCode 116009000) and WinMelody (`BudsTrayApp` prototype).
Evidence labels: **[Proven]** = directly present in the cited primary source; **[Inferred]** = follows from cited facts but was not executed on hardware; **[Unverified]** = needs a device test or an artifact not present locally.
No code, data, catalog, map or issue file was changed for this report. All decompiled files were read as data.

## Answer

**Verdict: INCLUDE — touch/key remapping is real, protocol-exposed and already defined for OnePlus Buds 3 (`063C14`).** Confidence: **high** that the official app has the protocol and per-device definitions; **medium** that `063C14` firmware answers the query and accepts writes until a read-only hardware capture confirms it.

- **Official HeyMelody 116.9.0 exposes per-gesture remapping over Bluetooth.** It queries a 4-byte record list with **`0x0108`** (`getKeyFunction`) → response **`0x8108`**, and writes records with **`0x0401`** (`setKeyFunction`) → response **`0x8401`**. The feature is gated by **capability bitmap bit 3** (`0x0108`, `0x0401`, `0x0416`). **[Proven]** — §1.
- **`063C14` has concrete per-device gesture definitions.** Its catalog entry defines music/touch controls for **single tap (action 1), double tap (2), triple tap (3), slide/scroll (5) and long-press noise-mode selection (27)**, plus two **call-control** entries (answer/end, reject). The same action layout is shared by five other recent models. **[Proven]** for the data; **[Inferred]** that the runtime capability bit is set — §3.
- **WinMelody's “0 keyFunction entries” is a local gating/command-ID mismatch, not evidence that the buds lack the feature.** `DeviceProfileLoader` gates on a `function.keyFunction` flag that exists in **0 of 137** entries, and `OppoProtocol.CmdSetKeyFunction` is `0x0402`, which in 116.9.0 is a **free-music** command, not key-function set. The existing query payload/parser already match the official code. **[Proven]** — §6.
- **The `coui_*_gesture_guidance*.json` assets are not configuration.** They are generic COUI Lottie animations (“click”, “long-press”, “slide left”), carry no device IDs or protocol values, and are not referenced by Melody code or data. **[Proven]** Per-model control-package Lottie files described by the local integration guide are likewise presentation assets. **[Inferred]** — §5.
- **What closes it as out of scope:** a capture from `063C14` showing (a) the `0x8100` capability bitmap has bit 3 clear and/or `0x0108` returns a non-zero status or `count = 0`, **and** (b) `0x0401` returns a non-zero status or does not change/report the mapping. Because `063C14` is WinMelody's only hardware-verified model, that would justify dropping remapping rather than shipping an unverified feature. **[Unverified]** — see “Open questions / evidence still needed”.

| Question | Short answer | Status |
|---|---|---|
| Protocol command to read mappings | `0x0108` → `0x8108` | Proven |
| Protocol command to write mappings | **`0x0401`** → `0x8401` (not `0x0402`) | Proven |
| Capability gate | `0x8100` bitmap bit 3 | Proven |
| `063C14` per-device gesture definitions | Present in catalog (`control` ×5, `callControl` ×2) | Proven for catalog; runtime **[Unverified]** |
| Storage of current configuration | On the earbuds; app caches the `0x8108` result | Proven |
| `coui_*_gesture_guidance*.json` are config | No — generic Lottie UI assets | Proven |
| WinMelody already sends query by default | No — blocked by missing `keyFunction` JSON flag | Proven |

---

## 1. Protocol surface in HeyMelody 116.9.0

### 1.1 Summary

| Purpose | Command (decimal) | Response | Payload / shape | Primary evidence |
|---|---|---|---|---|
| Query key functions | `0x0108` (264) | `0x8108` | Request: `[count][ids…]` = `[3,2,3,1]` or `[2,3,1]`; response: `[status=0][count][deviceType, deviceButton, buttonAction, function] × count` | `sources/com/oplus/melody/btsdk/protocol/commands/c.java:3602-3626`; APK `classes.dex` `PollCommandManager` (`commands/i.smali:7876-8118`, `:3839-3961`, switch at `:4792-4801`) |
| Set key functions | **`0x0401`** (1025) | **`0x8401`** | Request: `[count][deviceType, deviceButton, buttonAction, function] × count` | `sources/w5/C1512a.java:542-580`; `sources/com/oplus/melody/btsdk/manager/service/BluetoothService.java:177-179`; `sources/com/oplus/melody/btsdk/api/data/SetCommandStateInfo.java:59-61`; APK `classes.dex` `HeadsetCoreService.Q0` (`HeadsetCoreService.smali:4690-4894`) and response tables (`:12076-12107`, `:12630-12634`) |
| Capability declaration | bit 3 of `0x8100` bitmap | — | Maps to `{0x0108, 0x0401, 0x0416}` | `sources/q5/C1354a.java:15`; APK `classes.dex` `R6/a.smali:19-28`; `sources/A5/b.java:35-44` |
| `0x0402` (1026) | **not key-function set** | — | Capability bit 6; response parser calls it “free music command” (msg 8, `SimpleStateInfo`) | `classes.dex` `HeadsetCoreService.smali:11509, 12142-12185`; `R6/a.smali:41-46` |

### 1.2 Capability gate

- `Protocol` (`sources/q5/C1354a.java:15`; identical `classes.dex` `R6/a.smali:19-46`) maps each capability bit to command IDs. Index 3 (fourth row, i.e. bitmap bit 3, value `0x08`) is `{264, 1025, 1046}` = `{0x0108, 0x0401, 0x0416}`. Index 6 (bit 6, `0x40`) is `{1026}` = `{0x0402}`. **[Proven]**
- `A5.b.c(cmd, addr)` (`ProtocolManager`, `sources/A5/b.java:35-44`) returns true only for a small hard-coded set (`f22383b`, which does **not** include 264 or 1025) or when the device's parsed capability set contains `cmd`. Both the query (`c.java:3603`) and the set (`C1512a.java:559`) call this check. **[Proven]**
- The capability response handler in the SDK automatically calls `PollCommandManager.r(0x108, addr)` after capability negotiation; `r()` itself performs the capability check (`classes.dex` `commands/i.smali:4704-4707`, `:7876-7920`). **[Proven]**

### 1.3 Query `0x0108` / response `0x8108`

- **Request payload** (`sources/com/oplus/melody/btsdk/protocol/commands/c.java:3602-3626`): starts with a count byte, then adds `2` when `E.r(app)` is false, then `3`, then `1`. That yields `[3, 2, 3, 1]` by default, or `[2, 3, 1]` if the helper is true. WinMelody's fixed payload `{0x03, 0x02, 0x03, 0x01}` (`Core/Services/OppoProtocol.cs:312`) matches the first form. (If one form is rejected on hardware, try the other.) **[Proven]**
- **Response parsing** (`classes.dex` `commands/i.smali:3839-3961`): status is the first payload byte (must be 0); second byte is `count`; then `count` consecutive 4-byte records parsed as `KeyFunctionInfo(deviceType, button, buttonAction, function)`. The dispatcher table (`:4792-4801`) maps `0x8108` to that branch. WinMelody's `ParseKeyFunctions` (`OppoProtocol.cs:314-324`) is byte-for-byte equivalent in layout. **[Proven]**
- **Delivery path**: parser → message 11 → `HeadsetCoreService` case 11 (`sources/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.java:535-544`) → `DeviceInfo.setKeyFunctions` (`DeviceInfo.java:72, 346-347, 735-740`) → repository `refreshKeyFunction` (`sources/com/oplus/melody/model/repository/earphone/C0844f.java:37-48`) → `EarphoneDTO.keyFunctionInfoList`. **[Proven]**

### 1.4 Set `0x0401` / response `0x8401` — and the `0x0402` correction

- The main remap UI (`BaseEarControlFragment`) constructs **one** `KeyFunctionInfoDTO(deviceType, button, buttonAction, function)`, wraps it in a 1-element list and calls the repository setter with **`0x401`** (`classes3` smali `com/oplus/melody/ui/component/control/a.smali:4921-4987`, constant at `:4983`). **[Proven]**
- The repository/SDK path defaults to the same value: `BluetoothService` case 1021 reads `param_protocol` with default **1025** (`sources/.../BluetoothService.java:177-179`; `classes.dex` `BluetoothService$a.smali:3319-3383`, constant `0x401` at `:3333`). The other callers — Spotify Tap (`sources/com/oplus/melody/spy/SpyTapViewModel.java:19-25`) and long-press volume (`sources/com/oplus/melody/ui/component/detail/longpressvolume/LongPressVolumeViewModel.java:28-35`) — also pass **1025**. **[Proven]**
- `SetManager.U` (`sources/w5/C1512a.java:542-580`) and the equivalent `classes.dex` `HeadsetCoreService.Q0` (`HeadsetCoreService.smali:4690-4894`) check capability for the passed command ID, build `[count][items…]` (1 + 4×N bytes), send it, and immediately re-query `0x0108` (`C1512a.java:579`; smali `:4881-4889`). **[Proven]**
- Response tracking: `SetCommandStateInfo.isKeyFunctionRsp()` tests `mResponseCommand == 33793` = **`0x8401`** (`SetCommandStateInfo.java:59-61`); the `classes.dex` response parser handles `0x8401` as “key function response” (`HeadsetCoreService.smali:12076-12107`, table `:12630-12634`). WinMelody's `SendSet` expects `cmd | 0x8000` (`Core/Transport/PacketDispatcher.cs:131-154`), so `0x0401` pairs naturally with `0x8401`. **[Proven]**
- **`0x0402` is not the setter in 116.9.0.** It appears only in capability bit 6 and in a `HeadsetCoreService` branch that answers with a synthetic packet and logs “Receive free music command” (msg 8, `SimpleStateInfo`) (`HeadsetCoreService.smali:11509, 12142-12185`). No caller sends a key-function payload on 1026. `0x0416` is listed with `0x0108`/`0x0401` in bit 3 but has no literal call site in the decompiled code — purpose unknown. **[Proven for 0x0402; 0x0416 Unverified]**
- **Why WinMelody has `0x0402`:** the ported code and its upstream snapshot both declare `CmdSetKeyFunction = 0x0402` (`Core/Services/OppoProtocol.cs:85`; `OppoPodsManager-main/Protocol/OppoProtocol.cs:99, 379`), while the same upstream file correctly cites `PollCommandManager.r(264, addr)` for the query (`OppoPodsManager-main/Protocol/OppoProtocol.cs:360-366`). This looks like an upstream misread, not a different wire framing: WinMelody's query and parser already match 116.9.0. **[Inferred]**

### 1.5 Record format (`KeyFunctionInfo`)

- Four bytes on the wire, in order: `deviceType` (offset 0), `button` (1), `buttonAction` (2), `function` (3); `LENGTH_KEY_FUNCTION_ITEM = 4`; setters/getters mirror these fields (`sources/com/oplus/melody/btsdk/api/data/KeyFunctionInfo.java:11-20, 34-55, 62-80, 90-102`). WinMelody's `KeyFunctionItem` (`Core/Models/KeyFunctionItem.cs:6-24`) has the same four bytes; its doc comment's “0x0402” is the only wrong part. **[Proven]**
- Official callers write **partial lists** (one record from the remap UI; one or two records for Spotify Tap), not the whole table (`BaseEarControlFragment` smali `:4921-4935`; `sources/x6/f.java:194-199`). So a single-gesture update is the official pattern. **[Proven]**

---

## 2. Gesture and function enumerations

### 2.1 Record fields

| Field | Meaning | Evidence |
|---|---|---|
| `deviceType` | `1` = left, `2` = right; `4` = forced for call-button records and treated as wildcard for “any ear” in Control Guide; `0xFF` fallback | Left/right fragments return `0`/`1` (`sources/j7/C1115g.java:6-10`, `sources/j7/C1119k.java:6-10`) which `u()` maps `0→1, 1→2, 2→4, else 0xFF`; `showEar==1` forces `2`; `button==6` forces `4` (`control/a.smali:4706-4780, 4840-4846`). SpyTap sends `1`/`2` (`sources/x6/f.java:194-199`). Wildcard check: `sources/l7/l.java:270`. |
| `button` | `1` = music/touch surface (actions 1–28, except unmapped 21/24 where the switch yields 0); `6` = call-control surface (actions 29–40), with `deviceType` forced to 4 | `control/a.smali:4816-4847, 5142-5181`; WinMelody's naming `Button=1`/`6` matches (`OppoPodsManager-main/Views/MainWindow.axaml.cs:227-228`) |
| `buttonAction` | Gesture code derived from whitelist `action` (table 2.2) | `control/a.smali:4852-4921, 5261-5297` |
| `function` | Function code sent to the earbud, derived from the selected label text via `DeviceControlPreferenceUtils.getFunctionCommand` | `control/a.smali:4789-4798`; `sources/n7/a.java:31-105` |

### 2.2 Whitelist `action` → wire `(deviceType, button, buttonAction)` mapping

Source: `classes3` smali `com/oplus/melody/ui/component/control/a.smali` method `u(...)` (`:4647-5298`), tables `:5142-5297`; cross-checked by the option-matching code in `smali_classes3/G8/g.smali:2440-2545, 7262-7288`. **[Proven]**

| Whitelist `action` | Gesture (UI meaning) | Wire `button` | Wire `buttonAction` | Notes |
|---|---|---|---|---|
| 1 | Single tap | 1 | 1 | Preference `key_single_click` (`control/a.java:430`) |
| 2 | Double tap | 1 | 2 | `key_double_click` (`:431`); SpyTap uses action 2 for double-tap (`x6/f.java:981, 1058-1102`) |
| 3 | Triple tap | 1 | 3 | `key_triple_click` (`:432`) |
| 4 | Press & hold (long press) | 1 | 4 | `key_long_click` (`:443`) |
| 5 | Slide / scroll | 1 | 5 | Preference `key_scroll` (`:442`); `G8/g.smali` maps action 5 to field `J` (table `:7230-7238`, body `:1607-1612`) |
| 6 | Super-long press | 1 | 6 | `key_super_long_click` (`:446`); action 6 → field `N` (`G8/g.smali:1777-1783`) |
| 7–10 | Further gestures defined by firmware | 1 | same as action | Falls through default branch |
| 11 | Long-press variant | 1 | 4 | `:4860-4864, 4906-4911` |
| 12–15 | Further gesture variants | 1 | same as action | Default branch |
| 16 / 17 / 18 | Single / double / triple (second numbering) | 1 | 1 / 2 / 3 | `pswitch_data_1` (`:5261-5268`) |
| 19 / 20 | Long press / long-press noise multi-select | 1 | 4 | 20 maps to `key_long_click_noise` field `L` (`G8/g.smali:1786-1792, 7242-7247`) |
| 21, 24 | Unmapped / special in this table (`button = 0`) | 0 | action | Not in `063C14`; meaning not determined |
| 22 | Long-press noise variant | 1 | 6 | `:4868-4872, 4906-4911` |
| 23, 25 | Firmware-defined generic actions | 1 | same as action | Default branch; not in `063C14` |
| 26 | Double tap variant | 1 | 2 | `pswitch_data_2` (`:5284-5297`) |
| **27** | **Long-press noise-mode multi-select** | **1** | **4** | `:5277-5278`; UI maps 27 to `key_long_click_noise` (`G8/g.smali:7249-7264`, field `L` at `:1786-1792`) |
| 28 | Single tap variant | 1 | 1 | `:5280-5281` |
| 29, 32 | Call control (answer/end) | 6 | 2 / 1 | `deviceType` forced to 4; button 6 (`:5142-5181, 4840-4846`) |
| 30, 33, 36 | Call control | 6 | 3 / 2 / 2 | Same |
| 31, 35 | Call control (long-press-class) | 6 | 6 | Same |
| 34 | Call control (triple-class) | 6 | 3 | Same |
| 37–40 | Reserved call-control range | 6 | action | `pswitch_1` for 29–40; default second switch |

Additional gesture-only names visible in UI strings and documented by the whitelist schema: single tap, double tap, triple tap, touch-and-hold, slide, super-long-press (`resources/res/values/strings.xml`: `melody_ui_earphone_function_control_single_click`, `_long_press`, `_slide`, `_super_long_press`, etc.). **[Proven]**

### 2.3 Wire `function` codes (label → byte)

Source: `DeviceControlPreferenceUtils.getFunctionCommand` (`sources/n7/a.java:31-105`). **[Proven]**

| Label (string resource) | Wire `function` |
|---|---|
| None | 0 |
| Play / pause | 1 |
| Listening music | 2 |
| Voice assistant (Breeno / Google / voice assistant) | 3 |
| Previous track | 4 only on `OnePlus Buds` / `OnePlus Buds Z`, otherwise **5** (`j1.z(productId)`, `sources/androidx/media3/session/j1.java:947-949`) |
| Next track | 5 on those two old models, otherwise **6** |
| Adjust volume | 7 |
| Noise control switch | 8 |
| Play collection music | 9 |
| Switch song | 10 |
| Increase volume | 11 |
| Decrease volume | 12 |
| Switch device | 13 |
| Game mode | 17 |
| Zen mode | 18 |
| Collect music | 22 |
| AI summary | 25 |
| AI translation (app) / real-time title | 26 / 27 |
| Reject call | 28 |
| Answer / hang up call | 29 |
| Spotify Tap | 32 (and 33 is sent by SpyTap when disabling: `sources/x6/f.java:194-199`) |

This matches the constants OppoPodsManager uses (`TouchFunctionPlayPause=1, Voice=3, Game=17, Volume=7, SongSwitch=10, Noise=8, None=0`, prev/next pair `(4,5)` for old OnePlus Buds/Z else `(5,6)`; `OppoPodsManager-main/Views/MainWindow.axaml.cs:225-242, 1818-1842`). **[Proven]**

### 2.4 Whitelist `support` bitmask values (what options a gesture offers)

Whitelist `Control` fields: `action`, `button`, `defaultFunction`, `ear`, `entryStrModify`, `group`, `minSelectCount`, `showEar`, `support` (`sources/com/oplus/melody/common/data/WhitelistConfigDTO.java:263-273`). The array in `DeviceControlPreferenceUtils` (`n7/a.java:26`) and the `getFunctionString` switch (`n7/a.java:107-193`) map each set bit to a selectable function label; the UI loops over the array, keeps entries whose bit is set in `support`, applies capability filters (LE audio, AI-translation compat, SpyTap support), then shows the label list (`G8/g.smali:1920-2150`). **[Proven]**

| Bit value | Label | Bit value | Label |
|---|---|---|---|
| 512 | None | 1024 | Adjust volume |
| 4 | Play / pause | 2048 | Switch song |
| 32 | Previous track | 4096 | Switch device |
| 64 | Next track | 8192 | Game mode |
| 1 | Voice assistant | 16384 | Enter pairing |
| 2 | Listening music (filtered out in normal picker) | 32768 | Collect music |
| 8 | Increase volume | 65536 | Zen mode |
| 16 | Decrease volume | 131072 | AI summary |
| 128 | Noise control switch | 262144 | Reject call |
| 256 | Play collection music | 524288 | Answer / end call |
| 8388608 | Spotify Tap | 1048576 / 2097152 | AI translation |
| 4194304 | Clear pairing history | | |

Note the two numberings: `support` and `defaultFunction` use these bit-value function IDs, while the byte written on the wire is the legacy code produced by `getFunctionCommand` when the user picks the corresponding label (`u()`, `control/a.smali:4789-4798`). **[Proven]**

---

## 3. Per-device definitions and `063C14`

### 3.1 Catalog coverage

- `Data/DeviceModels.json` (`whiteList` starts at line 4022; catalog `versionCode` 16007000 at line 15058) contains **137** models. **80** have `function.control`, **47** have `function.callControl`, **1** has `musicControl`, **3** have versioned `controlList`, **63** have `controlGuideSupport`, **6** have `supportPinch`, **8** have `longPressType`, **2** have `longPressVolume`, **14** have `controlAutoVolumeSupport`, **0** have any `keyFunction` field. **[Proven]**
- Distinct `control` actions present across the catalog: `1–8, 11–18, 20, 25, 26, 27`; 45 models include at least one action above 10. This is a modern, actively used part of the whitelist schema, not a legacy leftover. **[Proven]**
- Whitelist lookup is by product ID / device name (`sources/x5/C1540a.java:32-46`; `sources/com/oplus/melody/common/util/J.java:31-72`), served from the app's whitelist DB/content provider (`sources/Q6/b.java:49-90, 122-138`); the bundled asset `resources/res/raw/heymelody_app_whitelist.json` is 6,922 bytes of non-plaintext (encrypted/compressed) data. **[Proven]**

### 3.2 OnePlus Buds 3 (`063C14`) entry

Entry at `Data/DeviceModels.json:11866-11873`: `id: "063C14"`, `name: "OnePlus Buds 3"`, `brand: "OnePlus"`, `type: "T1"`, `supportSpp: true`, `podsVersion: 14001001`, `uuid: 0000079A-D102-11E1-9B23-00025B00A5A5`. Its `function.control` (`:11794-11825`) and `function.callControl` (`:11762-11775`):

| List | `action` | `support` (decoded by §2.4) | Decoded selectable options | Wire record implied by §2.2 |
|---|---|---|---|---|
| control | 1 | 516 = 512 + 4 | None, Play/Pause | `(deviceType 1/2, button 1, buttonAction 1, function 0 or 1)` |
| control | 2 | 8805 = 8192 + 512 + 64 + 32 + 4 + 1 | None, Play/Pause, Voice assistant, Previous, Next, Game mode | `(1/2, 1, 2, function 0/1/3/5/6/17)` |
| control | 3 | 8801 = 8192 + 512 + 64 + 32 + 1 | None, Voice assistant, Previous, Next, Game mode | `(1/2, 1, 3, function 0/3/5/6/17)` |
| control | 27 | (none; `minSelectCount: 1`) | ANC/Transparency/Off modes to include in long-press cycle (multi-select preference `key_long_click_noise`; action 27 maps to that field in `G8/g.smali:1786-1792, 7249-7264`). Its handler `s()` writes a `NoiseReductionInfoDTO` through `EarphoneRepository.y0`, not a `0x0401` record (`I.java:2215-2216`). The generic `u()` table would encode action 27 as `buttonAction 4` if a single record were sent. | Mode subset goes via the noise-reduction support/long-press API (`0x0404` family); optional/existing `(1/2, 1, 4, 8)` long-press-noise record is **[Unverified]** on hardware |
| control | 5 | 3584 = 2048 + 1024 + 512 | None, Adjust volume, Switch song | `(1/2, 1, 5, function 0/7/10)` |
| callControl | 29 | 524288 | Answer / end call | `(4, 6, 2, 29)` |
| callControl | 31 | 262144 | Reject call | `(4, 6, 6, 28)` |

All `063C14` control entries have `ear: 2` and `showEar: 0` (so the left/right tab selects `deviceType` 1 or 2). It has `controlGuideSupport: 1` and `controlAutoVolumeSupport: 1`, no `controlList`, no `supportPinch`, no `longPressVolume`, no `spyTap`. Six models share the exact `1,2,3,27,5` action layout: `063C14`, `066810` (OPPO Enco X3i), `068C10`/`06C010` (OPPO Enco Free4 variants), `06BC10` (OPPO Enco X3s), `065414` (OnePlus Buds 4). **[Proven for data; decoded option labels are a direct application of §2.2/§2.4 and therefore Inferred only in the sense of not being verified on hardware]**

Example expected wire records for `063C14` after changing right-ear double-tap to “Next track”: `deviceType=2, button=1, buttonAction=2, function=6` (because `063C14` is not `OnePlus Buds`/`Z`, so “Next” maps to 6). Changing left-ear slide to “Switch song”: `(1, 1, 5, 10)`. **[Inferred from cited mapping]**

### 3.3 Caveats

- The catalog's `versionCode` is `16007000`, while the APK is 116.9.0 (116009000). The APK's bundled whitelist asset is encrypted, so this report could not diff the bundled/runtime 116.9.0 whitelist against `Data/DeviceModels.json`. The action IDs in `063C14`'s entry are all handled by the 116.9.0 UI code (§2.2), so the layout is compatible; whether 116.9.0 ships additional `063C14` actions is **[Unverified]**.
- The runtime capability bitmap (`0x8100`) is reported by the earbuds, not by the whitelist. No local log contains a capability or key-function exchange (verified by searching `WinMelody*.log` for `Capability`, `8100`, `8108`, `KeyFunction`, `Touch`). **[Unverified]**

---

## 4. Where gesture configuration lives

- **Source of truth: the earbuds.** The app reads the current record list with `0x0108` (capability handler and after every set; `commands/i.smali:4704-4707`; `C1512a.java:579`; `I.java:412-417` sends action code 1045 = get key function). **[Proven]**
- **App-side cache:** `DeviceInfo.mKeyFunctionList` (`DeviceInfo.java:72, 735-740`) → `EarphoneDTO.keyFunctionInfoList` (`EarphoneDTO.java:79, 1316-1317`) via `refreshKeyFunction` (`C0844f.java:37-48`); the list round-trips through the multi-process/device-state layer (`I.java:1505-1512`). It is not a local independent override store: after a write the app immediately re-queries `0x0108`. **[Proven]**
- **Selectable options per gesture** come from the app's whitelist (`WhitelistConfigDTO.Function.control`, `callControl`, `musicControl`, `controlList`; `WhitelistConfigDTO.java:1044-1052, 1111`), resolved via `SupportConfigManager` (`x5/C1540a.java:32-46`). Firmware-versioned overrides (`controlList` sorted and chosen by device firmware version) exist in `A8/g.java:141-161` and are used by 3 models; `063C14` has none. **[Proven]**
- **Long-press noise modes** (`action 27`) are not just a key-function record: the multi-select handler builds a `NoiseReductionInfoDTO` and sends it through the noise-reduction support path (`BaseEarControlFragment.s` smali `:3486-3518` → `I.java:2215-2216`), the same family as WinMelody's existing `SendLongPressNoise` (`0x0404` payload `{noiseType(3 left / 4 right), modeMask…}`, `Core/Services/PodManager.cs:371-376`; official `PollCommandManager.t`, `sources/.../commands/c.java:3628-3651`). **[Proven for the app path; exact combination with `0x0401` writes on `063C14` is Unverified]**
- **Control Guide** (tutorial that validates a real gesture on the buds) is separate: it consumes `UserInteractionEventInfo` from active-report `0x0204` subtype `0xF1` (`(deviceType, button, buttonAction, function, scene[, options])`, `sources/.../commands/UserInteractionEventInfo.java:39-86`) and compares it with per-product guide config (`l7.C1207b` pages: action/earType/button/step; `sources/l7/l.java:255-298`; `sources/m7/b.java:75-105`). It is a verification/tutorial UI, not where remapping is stored. **[Proven]**

---

## 5. UI/guidance assets vs configurable protocol commands

- `resources/assets/coui_click_gesture_guidance*.json`, `coui_press_gesture_guidance*.json`, `coui_slide_gesture_guidance*.json` (plus `_dark`/`_image` variants): Lottie `v5.9.6`, 260×260 (slide 542×260), 2–3 shape layers, top-level names `点击 4` (click), `长按增大外圈` (long-press: enlarge outer ring), `左滑` (slide left). No device IDs, no command IDs, no function codes. A full search of all decoded smali and `resources/res/values/public.xml` finds no reference to these asset names from Melody code; they are generic COUI library gesture-guidance animations. **[Proven]**
- Other `resources/assets/coui_*` and `resources/assets/export/*.webp` are unrelated loading/artwork assets. **[Proven]**
- Official per-model control packages (`control_<pid>_<color>`) reportedly include `res/raw/*.json` Lottie gesture animations for the touch-control settings screen (`heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md:53-64, 160-168`); those are illustrative UI animations tied to a product/colour asset package, not protocol configuration. No downloaded `063C14` package is present locally (`heymelody_images/` holds only the guide and downloader script), so this is **[Inferred]** as to contents.
- `BaseEarControlFragment` does load a Lottie view for the earbud illustration and picks a Lottie resource by resource `type`/`button` (`sources/j7/C1113e.java:242-283`), confirming animation files and remap logic are separate layers. **[Proven]**

---

## 6. WinMelody today vs. what is missing

| Item | Current state | Evidence |
|---|---|---|
| Record model | 4-byte `KeyFunctionItem` `(DeviceType, DeviceButton, ButtonAction, Function)` | `Core/Models/KeyFunctionItem.cs:6-24` |
| Query command + payload | `CmdQueryFunctionKey = 0x0108`; payload `{03,02,03,01}`; matches official default form | `Core/Services/OppoProtocol.cs:50-51, 312` |
| Response parser | `0x8108` → status 0, count, 4-byte records; wired to `ParseKeyFunctionResponse` → `State.KeyFunctions` | `Core/Services/OppoProtocol.cs:314-324`; `Core/Transport/PacketDispatcher.cs` / `PodManager.cs:104`; `Core/Services/PodManager.Parsing.cs:121-128` |
| Set command | **`0x0402` — wrong for 116.9.0; should be `0x0401`** (expect `0x8401`) | `Core/Services/OppoProtocol.cs:85`; `Core/Services/PodManager.cs:365-369`; `Core/Models/KeyFunctionItem.cs:4` |
| Capability/profile gate | `Caps.HasKeyFunction = FlagOn(func, "keyFunction")`; the key does not exist in any of the 137 catalog entries → always false → `SendQueryKeyFunction` never runs on connect | `Core/Models/DeviceProfileLoader.cs:259`; `Core/Models/DeviceCapabilities.cs:51`; `Data/DeviceModels.json` (0 matches for `"keyFunction"`); `Core/Services/PodManager.cs:270-278, 358-363` |
| Runtime capability check | `State.SupportedCommands` already decodes bit 3 into `{0x0108, 0x0401, 0x0416}` and bit 6 into `{0x0402}`; no key-function decision uses it | `Core/Services/OppoProtocol.cs:231-254`; `Core/Services/PodManager.Parsing.cs:37-50, 80-82` |
| Catalog gesture definitions | `function.control` / `callControl` / `musicControl` / `controlList` are not parsed at all in `Core/`; `WhitelistConfigDTO.cs` schema is only in decompiled sources | grep of `Core/` for `"control"`, `callControl`, `musicControl`, `controlList` → no matches |
| UI | No touch-controls UI; `KeyFunctions` is only populated and never rendered | `UI/` contains only tray + main view-model; no `KeyFunction`/gesture references |
| Long-press ANC modes | `SendLongPressNoise` exists (`0x0404` with mode bitmask) but is gated behind nothing and not wired to `HasKeyFunction`/control state | `Core/Services/PodManager.cs:371-376` |

**Net:** WinMelody already has most of the wire-level plumbing from the OppoPodsManager port (query payload, response parser, record model, tracked-set helper). The zero records come from a non-existent JSON flag that suppresses the query, plus an incorrect set command ID that would only surface once someone tries to write.

---

## 7. Realistic effort (if included)

Sized for a `063C14`-first implementation in WinMelody, capability-driven for other models. No code was written for this estimate.

| Workstream | Scope | Rough effort |
|---|---|---|
| 1. Core protocol correction | Fix `CmdSetKeyFunction` to `0x0401` (track `0x8401` status); gate query/UI on runtime capability bit 3 (`SupportedCommands.Contains(0x0108)` and `0x0401`) and/or presence of `function.control`; trigger `0x0108` on connect/capability and after writes; optionally fall back to `[2,3,1]` query payload if the longer form fails. Existing parser/model already fit. | 0.5–1 day |
| 2. Catalog + mappings | Parse `function.control` / `callControl` / `musicControl` / `controlList`/`entryStrModify` from the regenerated device catalog; port action→`(button, buttonAction)` and two function-code tables (§2.2–§2.4) as our own data/constants; build option lists from `support` masks; model long-press noise separately. | 2–3 days |
| 3. WinMelody UI | Per-ear gesture rows for supported actions (single/double/triple/slide; long-press ANC-mode multi-select); progress/disabled while write pending; re-render from `State.KeyFunctions` after re-query; error surface for unsupported/timeout. | 2–4 days |
| 4. Hardware verification | Read-only `0x8100` + `0x0108` capture on `063C14`; one reversible write (`0x0401`, e.g. right double-tap → Next) and revert; verify long-press ANC-mask path; document firmware-specific behaviour. | 0.5–1 day |

**Bottom line:** about **1–2 focused developer-weeks** for `063C14` parity with HeyMelody, of which the first half-day is the read-only capture that decides go/no-go. Supporting all 80 models' newer action families (11–36, pinch, super-long) is extra but should fall out of the same tables; only `063C14` would carry hardware proof.

---

## 8. Proven, inferred, missing

**Proven**
- Official app sends `0x0108` (query) and `0x0401` (set), expects `0x8108`/`0x8401`, gated on capability bit 3 `{0x0108, 0x0401, 0x0416}`.
- `0x0402` belongs to capability bit 6 and is handled as “free music command”, not key-function set.
- Record layout `(deviceType, button, buttonAction, function)` on wire; partial list writes are standard.
- Action→wire mapping, wire function codes, and support-mask function values in 116.9.0.
- `063C14` catalog entry contains `control` actions `{1,2,3,5,27}` and `callControl` `{29,31}`, with concrete support masks.
- Current device configuration is read back from the earbuds; the app only caches it.
- `coui_*_gesture_guidance*.json` are device-agnostic COUI Lottie UI assets, not configuration.

**Inferred**
- `063C14` firmware sets capability bit 3 and returns records for the catalog-defined gestures (strongly suggested by `controlGuideSupport: 1` and control definitions, not observed).
- `0x0401` accepts a one-record update on `063C14` and `0x0108` reflects it (official app relies on this; not observed locally).
- WinMelody's `0x0402` is an OppoPodsManager transcription error; its wire framing otherwise matches 116.9.0.
- Decoded option labels for `063C14` (§3.2) follow the official label/value tables; exact UI wording/limits per firmware are not observed.

**Missing / unverified**
- Actual `0x8100` capability bytes and `0x8108` payload for `063C14` (firmware `14001001`).
- Whether the bundled/runtime 116.9.0 whitelist matches `Data/DeviceModels.json` `versionCode 16007000` for `063C14`.
- Meaning/use of `0x0416` (only listed in bit 3, no call site found).
- Exact interaction between a `0x0401` long-press record and the `0x0404` ANC-mode mask on `063C14`.
- Multi-model verification beyond `063C14` (no hardware).

---

## Open questions / evidence still needed

1. **Read-only hardware capture on `063C14` (settles go/no-go, non-destructive).**
   - Connect over SPP/RFCOMM with WinMelody's existing transport, capture `0x8100` capability response. WinMelody already logs `Bitmap: hex=… bits=…` (`PodManager.Parsing.cs:37-50`). Check **bit 3** of the bitmap (first bitmap byte `& 0x08`, i.e. `SupportedCommands` contains `0x0108` and `0x0401`).
   - Send `0x0108` with `{03,02,03,01}` (already defined in `OppoProtocol.KeyFunctionQueryPayload()`), capture `0x8108`. Expect status `00`, count ≥ 1, then `count × 4` bytes. If status ≠ 0 or no reply, try `{02,03,01}`.
   - Record actual `(deviceType, button, buttonAction, function)` tuples. Expected shape from §3.2: records for device types 1 and 2, button 1, actions 1/2/3/4/5, and button 6 / deviceType 4 for call controls; `0x0108` returns the **currently configured** functions, so values may differ from the catalog defaults.
2. **Reversible write test on `063C14`.**
   - Send a 1-record list on **`0x0401`** (e.g. left-ear double-tap → Next: `(1, 1, 2, 6)`), expect `0x8401` status 0, then re-query `0x0108` and confirm the tuple changed; change it back. If the write is ignored, try `0x0416` as the only other command in capability bit 3, and confirm `0x0402` is not the setter (it should not be used).
   - Test the long-press ANC-mode path separately (the `0x0404` `{3|4, mask…}` payload already implemented as `SendLongPressNoise`), and verify whether a `buttonAction=4, function=8` record must exist for it.
3. **Confirm catalog currency.** Diff `Data/DeviceModels.json` `063C14` `function.control`/`callControl` against the live 116.9.0 runtime whitelist (or downloaded app DB): does 116.9.0 add actions 16–20/pinch/super-long or change support masks for `063C14`? This affects option lists only if the hardware query returns records the catalog does not describe (e.g. `buttonAction` 6 or function 32).
4. **`0x0416` purpose.** Search a newer SDK/jadx pass or capture official-app traffic for command 1046 if `0x0401` alone is insufficient.
5. **Multi-model scope.** Decide later whether non-`063C14` models' newer action families (11–36, pinch/super-long, `controlList` version overrides) get UI parity; this does not block the `063C14` go decision.

**Closure condition (drop as out of scope):** `063C14` capability bitmap has bit 3 clear **and** explicit confirmation that `0x0108` returns non-zero status / zero records (or no response) on both query payload forms; or the write test shows `0x0401`/`0x0416` returns a non-zero status or has no observable effect. In that case drop touch/key remapping from WinMelody scope rather than ship an unverified feature for unowned hardware.

---

## Sources

### Official app — decompiled Java (`sources/`, jadx)
- `sources/com/oplus/melody/btsdk/api/data/KeyFunctionInfo.java:11-20, 34-55, 62-80, 90-102` — 4-byte record layout and accessors.
- `sources/com/oplus/melody/btsdk/api/data/DeviceInfo.java:72, 346-347, 735-740` — `mKeyFunctionList`, `getKeyFunctionInfo()`, `setKeyFunctions()`.
- `sources/com/oplus/melody/btsdk/api/data/SetCommandStateInfo.java:59-61` — `isKeyFunctionRsp()` tests `0x8401` (33793).
- `sources/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.java:535-544` — message 11 `MSG_RECEIVE_KEY_FUNCTION_INFO` → `setKeyFunctions` → `BluetoothReceiveData(1048602, …)`.
- `sources/com/oplus/melody/btsdk/protocol/commands/c.java:3602-3626` — `getKeyFunction` query (`s(int, String)`): capability check, payload `[count, 2?, 3, 1]`.
- `sources/com/oplus/melody/btsdk/protocol/commands/c.java:3628-3651` — long-press noise queries on `0x010C` (`{2,3}`/`{2,4}`).
- `sources/com/oplus/melody/btsdk/protocol/commands/UserInteractionEventInfo.java:39-86` — active-report `0xF1` event fields (`deviceType`, `button`, `buttonAction`, `function`, `scene`, options).
- `sources/com/oplus/melody/btsdk/manager/service/BluetoothService.java:177-179` — action code 1021 → `r11.U(addr, param_protocol default 1025, key function list)`; `:249-251` — action code 1045 → get key function default 264.
- `sources/w5/C1512a.java:542-580` — `SetManager.U` (`setKeyFunction`): capability check, `[count][4-byte×N]` payload, send, then `s(264, addr)`.
- `sources/w5/C1512a.java:1147-1149` — `x(int, String)` forwards to poll `s(i9, str)`.
- `sources/q5/C1354a.java:12-15` — `Protocol` capability table: bit 3 `{264, 1025, 1046}`, bit 6 `{1026}`.
- `sources/A5/b.java:35-44` — `ProtocolManager.c(cmd, addr)` capability membership check.
- `sources/com/oplus/melody/common/data/WhitelistConfigDTO.java:263-273` — `Control` fields; `:1044-1052, 1105, 1111, 1133, 1135` — `Function` fields (`callControl`, `control`, `controlGuideSupport`, `controlList`, `longPressType`, `musicControl`, `spyTap`, `supportPinch`).
- `sources/x5/C1540a.java:32-46` — `SupportConfigManager` whitelist lookup.
- `sources/Q6/b.java:49-90, 122-138` — whitelist repository / content provider access.
- `sources/com/oplus/melody/common/util/J.java:31-72` — whitelist matching by PID/name.
- `sources/com/oplus/melody/model/repository/earphone/KeyFunctionInfoDTO.java:14-40, 118-120` — DTO.
- `sources/com/oplus/melody/model/repository/earphone/I.java:412-417` — action 1045 intent; `:1505-1512` — multi-process receive; `:2006-2014` — `p0(...)` setKeyFunctions → `discovery.B`; `:2215-2216` — `y0` noise-reduction support path.
- `sources/com/oplus/melody/model/repository/earphone/AbstractC0840b.java:184, 204, 222` — repository abstract methods (`p0`, `u0`, `y0`).
- `sources/com/oplus/melody/app/discovery/B.java:61-69` — action 1021 intent with `param_protocol` and `param_key_function_info`, 5 s timeout.
- `sources/com/oplus/melody/model/repository/earphone/C0844f.java:37-48` — `refreshKeyFunction`.
- `sources/com/oplus/melody/model/repository/earphone/EarphoneDTO.java:79, 1316-1317` — `keyFunctionInfoList`.
- `sources/com/oplus/melody/ui/component/control/EarControlActivity.java:32-42` — picks `EarControlFragment` for normal (non-`N`) devices.
- `sources/j7/C1113e.java:184-205, 242-283` — `EarControlFragment` left/right tabs and Lottie resource choice.
- `sources/j7/C1115g.java:6-10`, `sources/j7/C1119k.java:6-10` — left/right fragments return 0/1.
- `sources/com/oplus/melody/ui/component/control/a.java:67, 238-245, 428-458, 509-533` — `BaseEarControlFragment`: preference keys, click → `(button, action)`, jadx placeholders for `s`/`u`.
- `sources/A8/g.java:124-172` — `EarControlVO` built from `control`/`callControl`/`musicControl`/`controlList`.
- `sources/n7/a.java:26-29, 31-105, 107-193` — `DeviceControlPreferenceUtils`: support-bit array, `getFunctionCommand` (label → wire function), `getFunctionString` (bit value → label).
- `sources/x6/f.java:194-199, 756-964, 966-1148` — `SpyTapFragment`: builds `KeyFunctionInfoDTO(1/2, 1, 1..4, 32/33)`, reads back key functions.
- `sources/com/oplus/melody/spy/SpyTapViewModel.java:19-25` — `p0(1025, …)`.
- `sources/com/oplus/melody/ui/component/detail/longpressvolume/LongPressVolumeViewModel.java:28-35` — `new KeyFunctionInfoDTO(i10, 1, 4, i9)` via 1025.
- `sources/androidx/media3/session/j1.java:947-949` — `z(productId)` true for `OnePlus Buds` / `OnePlus Buds Z`.
- `sources/l7/l.java:255-298` — Control Guide compares `UserInteractionEvent` with required action/deviceType/button.
- `sources/l7/C1207b.java:6-16`, `sources/l7/n.java:8-27`, `sources/com/oplus/melody/ui/component/control/guide/ControlGuideViewModel.java:38-54` — Control Guide config/VO.
- `sources/com/oplus/melody/model/repository/zenmode/g.java:79-91` — whitelist `Control` → UI VO mapping.

### Official APK — `classes.dex` copies not fully covered by jadx
Decoded read-only from `com.heytap.headset_116.9.0-116009000_minAPI24(arm64-v8a,armeabi-v7a)(nodpi)_apkmirror.com.apk` with `apktool d -r -f -o <temp> <apk>` (no resources decoded). Paths below are relative to the apktool output; classes.dex holds a second, less-obfuscated copy of the SDK alongside the classes3 copy that jadx shows for some managers. No files were added to the repo.
- `smali/R6/a.smali:19-46` — `Protocol` static table: `{0x108, 0x401, 0x416}` (bit 3), `{0x402}` (bit 6).
- `smali/com/oplus/melody/btsdk/protocol/commands/i.smali` (`PollCommandManager`): `:7876-8118` `r(int, String)` query payload/capability check; `:3839-3961` `0x8108` parse (status, count, 4-byte items); `:4792-4801` dispatcher switch `0x8100..0x8108`; `:4704-4707` automatic `r(0x108, addr)` after capability handling.
- `smali/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.smali`: `:4690-4894` `Q0(int, String, ArrayList)` — `setKeyFunction` build/send + re-query `0x108`; `:12076-12107` `:pswitch_27` — “key function response” (`0x8401`); `:12630-12634` response table (`0x8400` find mode, `0x8401` key function); `:11509, 12142-12185` `0x0402` branch — “Receive free music command” (msg 8, `SimpleStateInfo`).
- `smali/com/oplus/melody/btsdk/manager/service/BluetoothService$a.smali:3319-3383` — action 1021 handler; default protocol `0x401` at `:3333`.
- `smali/D7/Y.smali` — `setKeyFunction UNSUPPORTED cmd=0x…` logging supplier.
- `smali_classes3/com/oplus/melody/ui/component/control/a.smali` (`BaseEarControlFragment`): `:4647-5298` `u(Preference, String)` — `getAction` switch (`:4801-4848`), call-button → deviceType 4 (`:4840-4846`), `KeyFunctionInfoDTO` construction (`:4848-4921`), **set protocol constant `0x401` (`:4983-4987`)**, packed-switch tables (`:5142-5297`: actions 1–40 → button/buttonAction).
- `smali_classes3/com/oplus/melody/ui/component/control/a.smali:2989-4643` — `s(Preference, List)` long-press noise multi-select path → `NoiseReductionInfoDTO` → repository (`:3486-3518`).
- `smali_classes3/G8/g.smali:1920-2150` — builds option labels from `support` & `K8/a.a` bit array; `:1541-1790, 2440-2545` — action → preference field mapping; tables `:7222-7288` (action 1→single, 2→double, 3→triple, 4→long, 5→scroll `J`, 6→super-long, 27→`L` `key_long_click_noise`).
- `smali_classes3/K8/a.smali:13-95, 100-1220, 1220-2078` — `DeviceControlPreferenceUtils` arrays and methods (same as `sources/n7/a.java`).
- `smali_classes3/com/oplus/melody/model/repository/earphone/L.smali:15652-15764` — `u0(String, Context, List, int)` setKeyFunctions helper.

### App resources / catalog / assets
- `Data/DeviceModels.json:4022` (`whiteList`), `:11762-11775` (`063C14` `callControl`), `:11794-11825` (`063C14` `control`), `:11866-11873` (`063C14` identity), `:15058` (`versionCode 16007000`).
- `resources/res/raw/heymelody_app_whitelist.json` — 6,922 bytes, non-plaintext (encrypted/compressed); header starts `c0 47 9c cc …`.
- `resources/res/values/strings.xml` — gesture and function label strings (e.g. `melody_ui_earphone_function_control_single_click`, `_long_press`, `_slide`, `_super_long_press`, `melody_spy_tap_*`, `melody_common_earphone_function_control_collect_music`, `melody_ui_earphone_function_control_last_song`, `_next_song`, `_adjust_volume`, `_switch_song`, `_game_mode`, `melody_ui_earphone_function_control_none`, `_play_pause`, `_play_collection_music`, `_increace_volume`, `_decreace_volume`, `_switch_device`, `melody_ui_zen_mode_title`, `melody_ui_ai_summary_title`, `melody_ui_ai_translation_application`, `melody_ui_ai_translation_real_time_title`, `melody_ui_guide_reject_the_phone`, `melody_ui_guide_answer_hang_up_the_phone`, `melody_ui_earphone_sound_noise_switch`).
- `resources/res/xml/melody_ui_setting_earphone_control.xml:1-120` — preference keys (`key_single_click`, `key_double_click`, `key_triple_click`, `key_scroll`, `key_long_click`, `key_long_click_noise`, `key_long_click_volume`, `key_super_long_click`, call variants).
- `resources/assets/coui_click_gesture_guidance*.json`, `coui_press_gesture_guidance*.json`, `coui_slide_gesture_guidance*.json` — generic COUI Lottie assets (names `点击 4`, `长按增大外圈`, `左滑`; 260×260 / 542×260; Lottie 5.9.6; no device or command references).
- `resources/assets/export/*.webp` — capsule artwork assets, unrelated.

### WinMelody and reference snapshot (current state)
- `Core/Models/KeyFunctionItem.cs:4-24` — record model and “0x8108 / 0x0402” comment.
- `Core/Models/DeviceCapabilities.cs:51` — `HasKeyFunction`.
- `Core/Models/DeviceProfileLoader.cs:259` — `Caps.HasKeyFunction = FlagOn(func, "keyFunction")`; `FlagOn` returns false when the property is absent.
- `Core/Models/PodState.cs:20, 40` — `SupportedCommands`, `KeyFunctions`.
- `Core/Services/OppoProtocol.cs:50-51, 85, 231-254, 312-338` — query/response constants, wrong set constant `0x0402`, capability table, payload/codec.
- `Core/Services/PodManager.cs:47-61, 104, 270-278, 358-376` — tracked set/query logic, gating, key-function send and long-press noise helper.
- `Core/Services/PodManager.Parsing.cs:37-50, 80-82, 121-128` — capability bitmap logging and `0x8108` parsing.
- `Core/Services/IPodManager.cs:46-47` — `SendQueryKeyFunction`, `SendKeyFunctionChange`.
- `Core/Models/UserInteractionEventInfo.cs:37-59` — WinMelody's event-side action names (not part of the remap write path).
- `Core/Transport/PacketDispatcher.cs:131-154` — `frame.Cmd & 0x8000` response matching.
- `OppoPodsManager-main/Protocol/OppoProtocol.cs:57-58, 99, 360-392` — upstream constants/comments (`0x0402`, query payload/parse).
- `OppoPodsManager-main/Views/MainWindow.axaml.cs:225-242, 1765-1904` — upstream touch-control constants and remap logic (same action/function numbering as §2).
- `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md:53-64, 160-168` — project-authored note that `control_<pid>_<color>` packages contain Lottie gesture animations (secondary; no downloaded package locally).
- `WinMelody*.log` — searched for `Capability`, `8100`, `8108`, `KeyFunction`, `Touch`, `Gesture`: no matches (no local capture of `0x8100`/`0x8108`).
