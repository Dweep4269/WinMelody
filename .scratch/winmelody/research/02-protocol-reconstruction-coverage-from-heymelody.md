# Protocol reconstruction coverage from HeyMelody

Ticket: **02 — Protocol reconstruction coverage from HeyMelody** (parent: wayfinder map `.scratch/winmelody/map.md`).
Scope: compare what official HeyMelody 116.9.0's decompiled sources/resources establish about the OPOv1 Bluetooth protocol against the ported backend in `Core/Services/OppoProtocol*.cs`, `Core/Services/PodManager*.cs`, `Core/Protocol/*`, `Core/Transport/*`, `Core/Services/IPodManager.cs`, and the parity list in `OppoPodsManager-main/README.md`. Touch/key remapping is out of depth (ticket 03).
Method: read-only inspection of the working tree on 2026-12-20 (no network, no git, no code changes).

Path abbreviations used throughout:

| Alias | Path (relative to `D:\WinMelody\`) |
|---|---|
| `c.java` | `sources/com/oplus/melody/btsdk/protocol/commands/c.java` (compiled from `PollCommandManager`) |
| `commands/b.java` | `sources/com/oplus/melody/btsdk/protocol/commands/b.java` (`NotificationCommandManager`) |
| `commands/d.java` | `sources/com/oplus/melody/btsdk/protocol/commands/d.java` (`SetCommandManager`) |
| `BtOperate` | `sources/W5/C1512a.java` (compiled from `BtOperate`) |
| `BluetoothService` | `sources/com/oplus/melody/btsdk/manager/service/BluetoothService.java` |
| `HeadsetCoreService` | `sources/com/oplus/melody/btsdk/multidevice/HeadsetCoreService.java` |
| `CommandUtil` | `sources/androidx/media3/session/j1.java` (renamed; `parse*` helpers) |
| `TLVDataProcessor` | `sources/u5/b.java` |
| `OPOv1Wrapper` | `sources/v5/a.java` |
| `PacketFactory` / `Packet` | `sources/E5/b.java` / `sources/E5/a.java` |
| `GattDevice` / `GattConnection` / `GattWriteCommand` | `sources/N5/h.java` / `sources/N5/f.java` / `sources/N5/j.java` |
| `BaseBRDevice` | `sources/P5/b.java` |
| `DeviceInteractionImpl` / `Protocol` | `sources/q5/c.java` / `sources/q5/C1354a.java` |
| `MessageTransceiver` / `DeviceConnectionImpl` | `sources/u5/a.java` / `sources/l5/a.java` |
| `api/data/*` | `sources/com/oplus/melody/btsdk/api/data/*` |
| `WhitelistUtils` | `sources/com/oplus/melody/common/util/J.java` |
| `EarphoneRepository` | `sources/com/oplus/melody/model/repository/earphone/I.java` |

---

## Answer

**Verdict.** The decompiled HeyMelody 116.9.0 Java + resources are sufficient to reconstruct **the request-side protocol for essentially the entire WinMelody parity surface** (command IDs, payload layouts, feature IDs, capability table, profile-driven gating and mode trees, enum meanings). They also establish **the link framing** (`0xAA` + varint length + control/FSN + 5-byte TLV header, shared by SPP and GATT) and **the real GATT/RFCOMM UUIDs**. They do **not** establish several response-routing details (the big receive dispatcher `HeadsetCoreService.j()` and `NotificationCommandManager.b()` were left as jadx "method dump skipped" stubs), and there is **no HELLO/REGISTER/token authentication step anywhere in the official 116.9.0 OPOv1 code path** — the root `README.md` HELLO/REGISTER flow is not evidenced in the APK.

**Confidence.** High for command IDs, payload schemas, capability/feature tables, profile gating and link framing (multiple consistent primary sources). Medium for response payload layouts (surviving parser classes/data classes, but dispatcher stubs mean exact command-to-parser wiring is inferred). Low/needs capture for a handful of response interpretation rules and for everything device-specific on OnePlus Buds 3 (`063C14`, colour 3): what firmware actually answers, which bytes echo, and real timing.

**Most important actionable findings (details below).** The ported backend has several concrete divergences that are more consequential than missing features:
1. **GATT is modelled wrongly.** `Core/Transport/Windows/WindowsGattTransport.cs` uses TX/RX characteristic UUIDs `0000079B…`/`0000079C…` and a bare 5-byte header (`GattFrameCodec`, no `0xAA`). Official uses write characteristic `0100079A-D102-11E1-9B23-00025B00A5A5`, notify characteristic `0200079A-D102-11E1-9B23-00025B00A5A5`, and the **same `0xAA` OPOv1 link layer as SPP** (`GattDevice`, `DeviceConnectionImpl`, `TLVDataProcessor`, `OPOv1Wrapper`).
2. **SPP RFCOMM service UUID mismatch.** Official `BaseBRDevice` opens RFCOMM with `00001107-D102-11E1-9B23-00025B00A5A5`; Core's `OppoProtocol.OppoSppUuid` (used by `SppTransport` and `WindowsRfcommStreamTransport`/`RfcommServiceFinder`) is `0000079A-D102-…` (that is the GATT service UUID / whitelist `uuid`).
3. **Core's `SppFrameCodec` is a single-frame special case.** It has a 1-byte length (breaks for payload >120 bytes when 2-byte varint is needed), ignores control/FSN bits, and has no multi-frame split/reassembly (`OPOv1Wrapper.e()`), which large responses (multi-connect list, all-EQ list) may require.
4. **Response parsing bugs/risks:** `ParseBattery` fallback and `ParseFeatureStatuses` do not skip/validate the status byte (and Core's fallback does not skip the count byte) vs official `[status][count][pairs…]`; `ParseWearingData` treats the wear byte as an enum while official `StatusInfo` defines a **bitfield** (`inBox`, `inEar`, `coverClosed`, `safeRemind`); `RelatedDeviceInfoPayload` reuses `ElemByte6` (actually the per-entry length byte in the list response) where official uses `RelatedDevice.type`.
5. **Query/command mismatches:** `CmdQueryMultiPriority` (0x0132) is sent empty but official sends payload `[1]` or `[2]`; `SendGameSound` off sends `[type, 1]` where official sends `[gameSoundType, 0]`; Core never sends `0x0109` (ear status), `0x010B` (colour ID), `0x010C {3,1}` (supported ANC bitmap), `0x041F` (set Build.MODEL), or `0x0112`/`0x0132` parameterised forms; `SendGameMode` does not mirror official's split between feature `0x06` (legacy) and `0x28` (game-mode main when game sound exists).
6. **No dual-transport routing.** Official sends a fixed set of commands (`Protocol.f22383b`: 256–260, 267, 262, 269, 3840/3843/3844) and all `0x03xx` upgrade commands over GATT when a GATT link exists, even when SPP is the main channel, and still sends `{1037,1038,1041,1045,1047,289,1029,3840,3841,3842,3844,3845}` over SPP. Core uses one transport per session.

### Feature-by-feature coverage table

Status key: **Proven** = command ID + payload + gating all recovered from sources/resources; **Proven (req)** = request side proven, response routing/layout inferred; **Partial** = command(s) known but one side (mostly parse/response or some enum values) needs capture; **Needs capture** = not decidable from APK alone.

| Feature | HeyMelody evidence in sources/resources | Ported backend support | APK-alone status | Notes |
|---|---|---|---|---|
| Link framing (SPP + GATT) | `OPOv1Wrapper` (`0xAA` SOF, varint len, control/FSN bits; `d()` parse, `e()` splice); `TLVDataProcessor.sendWrapData()` splits + escapes frames; `DeviceConnectionImpl` builds `OPOv1Wrapper` for productType 101 (BR/SPP) and 102 (BLE); `Packet`/`PacketFactory` TLV header (`cmd u16 LE, seq u8, payLen u16 LE`); `GattDevice`/`GattWriteCommand` (write type 2 = no response) | `SppFrameCodec` (single-frame, 1-byte len), `GattFrameCodec` (bare header, no `0xAA`), `SppTransport`/`WindowsRfcommStreamTransport` (UUID 0000079A), `WindowsGattTransport` (UUIDs 0000079B/9C) | **Proven** (framing); **Needs capture** (multi-frame/MTU edge cases on Windows) | Core's GATT and SPP UUIDs/framing do not match official; see §2 |
| Session / auth (HELLO/REGISTER/token) | No HELLO, REGISTER, token or account-bound handshake in `btsdk` protocol code; `register` hits are notification registration (0x0200/0x0201/0x0205) and Android APIs; no 0x0585/1413 constant; native libs are only `libvfxmodelviewer-jni.so`, `libglide-webp.so` | None (connect → direct queries) | **Proven absent in 116.9.0 Java path**; community flow in root `README.md` is **not** from 116.9.0 code | See §2.4; if Nord/Buds 3 firmware requires it, that is a device-firmware finding, not an app-code finding — verify by capture |
| Transaction / ACK model | `PacketFactory.a()` per-address incrementing `seq` (0–255); `Packet.a()` key = `(seq<<16) \| (cmd & 0x7FFF)`; `PacketTimeoutProcessor` matches ACK by key and synthesises failure `{6}` on timeout; `SetCommandManager` builds `SetCommandStateInfo{setStatus=payload[0], rspValue=payload[1], responseCommand}` | `PacketDispatcher` keys pending queues by **cmd only**, fixed SPP seq `0xF0`, GATT seq counter; retries 1×/10 s | **Proven** (matching rule); Core differs | See §3 |
| Capability bitmap + feature probe | Req 0x0100; resp `[status][bitmap…]` ≤66 bits → `Protocol.f22382a` (66 rows); Core table is byte-identical in content; 0x010D batch query `[count][featureIds…]` built from whitelist config in `c.java:3415-3547` | `ParseCapabilityCommands`, `BuildFeatureQuery`, `ParseFeatureStatuses`, `ConnectAsync` probe | **Proven** (table, query builder); **Partial** response parse (status/count bytes) | Core's probe list is a subset of official's feature IDs; `ParseBatchStatus` does not skip status/count |
| Notification capabilities/registration | Req 0x0200; resp 0x8200 `[status][count][eventIds…]`; register single 0x0201 `[event]`; multi 0x0205 `[count][events…]`; resp 0x8205 completes init; then query 0x0109 | `CmdQueryNotifyCapability`, `CmdRegisterNotifySingle`, `CmdRegisterNotify`, desires events {1,2,3,6} | **Proven** (registration); **Partial** (event IDs semantics) | Official event-id meanings hidden in stub `commands/b.java` `b()`; Core's {0x01 battery, 0x02 wear, 0x03 noise, 0x06 multi-connect} are inferred |
| Device identity: PID, colour ID, phone build model, versions, codec | PID 0x0103 resp `[0][pid 3 LE]`; colour 0x010B; set Build.MODEL 0x041F `[len][utf8]`; version 0x0105 (comma triplets `deviceType,versionType,version` → `VersionInfo`); codec type 0x0114 (SPP `[0][codec]` vs GATT `[0][n][{codec,flag}…]`), codec list 0x0123 | PID, version, codec parsed; colour/build model/codec-list constants exist but not sent | **Proven (req)**; resp layouts **Partial** | `ParseCodecType` matches the two layouts; `ParseVersion` expects a length byte at [1]; official `CommandUtil.K` splits by commas — check framing |
| Battery | Query 0x0106 (262); notify event; `CommandUtil.E` → `BatteryInfo{deviceType 1=L? 2=R? 3=case?, byte = level&0x7F \| charging 0x80}`; `BatteryInfo.fixBattery` decimal-radix normalisation from whitelist `batteryRadix` | `CmdBattery`, `ParseBattery` (SPP `00 04 L chg R chg C chg` or generic pairs), `ParseBatteryList` | **Proven (layout)**; Core parse has suspected offset bug | See §5.1 |
| Wear / in-ear status | Query 0x0109 (265); notify; `CommandUtil.F` → `StatusInfo{deviceType, bits: inBox=(b&1)==0, inEar=(b&2)!=0, coverClosed=(b&4)==0, safeRemind=(b&8)!=0}` | Core never sends 0x0109; `ParseWearingData` maps whole byte via 0/1/3/4/5/7 enum | **Proven**; Core interpretation **diverges** | See §5.2 |
| ANC mode tree | Req 0x010C `{1,1}` current, `{3,1}` supported, `{4,1}` intelligent; set 0x0404 with `CurrentNoiseModeInfo.getData()` (`[1,1,bitmap…]` or `[1,2,level]`) or `NoiseReductionInfo` (`[action,type,value LE 1–4]`); profile `noiseReductionMode[{modeType,protocolIndex,childrenMode,decideByEarDevice}]`; `modeType` labels: 1 Off, 2 Transparency, 3 Low, 4 High, 5 Noise-cancellation parent, 6 Voice pass-through, 7 Auto, 8 Moderate, 10 Adaptive | `AncIndexToName` built from profile; `AncPayloadByIndex` = `[1,1,bitmap]`; `PktAncMode`; `ParseAnc`/`ParseNoiseChange` | **Proven** (command, payload, gating); **Partial** response field layout (`0x810C`) | ModeType 6 mis-labelled "Adaptive" in Core; Core's `BuildAncOptions` mostly aligns for `063C14` (see §5.3) |
| Smart / realtime ANC level | `c.java:3594-3600` query 0x010C `{4,1}`; `IntelligentNoiseModeInfo` `[type=1][bitmap]`; `CurrentNoiseModeInfo` `[type][value]`; realtime bitmap decoded to mode index; UI uses `strongNoiseReductionRealTime` profile flag | `PayQueryAncIntelligent {4,1}`; `ParseAnc` branch on `p[start+1]==0x04`; `ParseNoiseBitmap` | **Partial** | Core's branch condition is inferred from payload shape; `strongNoiseReductionRealTime` not implemented |
| Long-press ANC switch list | Query on cmd 0x010C: `{2,1}` switch-mode, `{2,3}` left, `{2,4}` right (per `c.java:3628-3651`; left/right only when `longPressType!=0`); set 0x0404 with `NoiseReductionInfo` (`[0x02, side, mask LE]`; `BtOperate.LongPressNoisePayload`) | `PayQueryLongPressNoiseLeft/Right`, `LongPressNoisePayload`, `ParseAnc` mask reader | **Proven (req)**; resp mask layout inferred | Key remapping depth is ticket 03 |
| Master EQ presets | Set 0x0406 `[protocolIndex]`; query 0x010F `[type]`; profile `equalizerMode/equalizerModeCompat/equalizerModeByVersion` `{modeType,protocolIndex,minFirmVersion,order,tag,summaryId}`; `063C14`: modeType 11→idx 0, 14→idx 2, 12→idx 1 | `SendEq` (0x0406), `CmdQueryEq` (0x010F), `EqPresets`/`EqNames` from profile, `EqModeNames.*.json` | **Proven** (command + mapping); **Partial** display names (official resolves via resources/remote names) | See §5.4 |
| Custom 6-band EQ | 0x0122 `{1,5}` query all; `CommandUtil.C` parse per entry; 0x0418 set with action 1 create / 2 update / 3 delete, `[action][min][max][eqId][nameLen][name][freqCount][{freq u16 LE, gain s8}…]`; profile `customEqualizer`, `customEqFrequency`, `customEqMax`, `customEqUiVersion` | `ParseEqAll`, `EqInfoPayload/EqDetail/EqUpdate/EqDelete`, `SendCustomEq`, `UpdateCustomEq`, `DeleteEq`, pending-delete filter | **Proven** | Core layout matches official byte-for-byte; default 6-band freqs `[62,250,1000,4000,8000,16000]` are Core fallback only if profile lacks `customEqFrequency` (Buds 3 profile has no `customEqFrequency` key → capture the actual band count/freqs) |
| Spatial audio (legacy on/off) | Feature 0x1B via 0x0403 `[0x1B, on]`; `HeadSetSpatialAudioVM` selects index 0→off, 1→on via `z0(addr,27,bool)` | `SendSpatial` feature `FeatureSpatial=0x1B` | **Proven** | Used when `spatialTypes` present and `0x012A` not in capability bitmap (`ResolveSpatialProtocol`) |
| Spatial audio 3-mode | Query 0x012A → `[status][type]`; set 0x0422 `[type]`; `spatialTypes`: 0 Off, 1 Fixed (or "On"), 2 Head tracking (`S8/i.java:565-595`; strings 1846–1848); `HeadSetSpatialAudioVMV2` → `EarphoneRepository.m0` → cmd 1058 | `CmdSpatialAudio 0x0422`, `SpatialOff/Fixed/Track = 0/1/2`, `CmdQueryHeadsetSpatial 0x012A`, `ParseHeadsetSpatialType` | **Proven** | For `063C14`, `spatialTypes:[0,1]` → Off + Fixed only (no head tracking) |
| Game mode | Two paths in official: (a) `setSwitchFeature` 0x0403 feature 6 (`0x06`) "legacy / low-latency" or feature 40 (`0x28`) "game mode main" (when game sound exists) via `EarphoneRepository.A0`/`z0`, UI `gamemode/a.java:143-173,595-623`; (b) 0x0420 `setGameStatus [type, status]` used for game-EQ status (`EarphoneRepository.l0`) | `SendGameMode` (feature `GameModeFeatureId` from probe 0x06/0x28), `CmdSetGameStatus 0x0420` declared unused; `ResolveGameModeProtocol` | **Proven (req)**; game-mode state readback via probe/event | Core's simplified feature pick is close; verify `0x0420` not needed for game EQ |
| Game sound + mutex | Query 0x012B (resp `GameSoundInfo{selectType, supportTypes[]}`); set 0x0423 `[type, enable 1/0]`; profile `gameSoundList[{packageName, packageNameList, type}]`, `gameSoundMutexes`; `GameSoundManager` (W4/c) maps foreground game app → type; `GameSoundMutexHelper` (t7/l) mutex types: 1/3 = EQ, 2 = spatial, 4 = hearing-optimize | `SendGameSound` (0x0423), `ParseGameSound` (0x812B), `GameSoundMutexEq/Spatial` | **Proven**; Core off-payload **diverges** (`[0,1]` vs `[type,0]`) and ignores mutex 4 | See §5.5 |
| Dual device toggle / multi-device list / priority / unpair | Toggle feature 0x11 via 0x0403; list 0x0112 → `CommandUtil.H` (`[count][{mac6 LE, lenByte(3+nameLen), connState, flag, nameLen, name}…]`, flag bits 0 current, 1 main-audio, 2 audio-active, 3–5 deviceType); priority query 0x0132 `[1]`/`[2]`; ops 0x0429: 1 connect, 2 disconnect, 3 unpair → `[op][mac6]`; 4 set priority → `[4][1][mac6]` or `[4][0]` auto; ops 0x0429 used when `multiDevicesConnect`/`multiConnectFunctions` allow (`R8/c` `k.z(...,"unpairDevice")`) | `SendDualDevice` (feature 0x11), `CmdMultiConnectInfo 0x0112`, `ParseMultiConnect`, `CmdOperateHandheld 0x0429`, `SendMultiConnect*`, `CmdQueryMultiPriority 0x0132`, `ParseMultiPriority` | **Proven** (all requests + list layout); **Partial** priority response layout; Core **diverges** (empty 0x0132 payload, `ElemByte6` misuse, no deviceType) | For `063C14`: `multiDevicesConnect:1` → no unpair/manage in official; Core's `IsMultiConnectV2` matches |
| Related device info (dual-connection phone link) | Set 0x0408 `[hostType][hostMac6][count≤6][{type, mac6, state}…]` (`BtOperate.W`) | `CmdSetRelatedDevice 0x0408`, `RelatedDeviceInfoPayload` (but fills `type` from `ElemByte6`) | **Proven (layout)**; Core type byte **diverges** | Needs capture to know real `type` values |
| Find device | Set 0x0400 `[1]` start / `[0]` stop (`BtOperate.R`) | `SendFindDevice` → 0x0400 `[1/0]` | **Proven** | `PlayToneStateMachine` drives start/stop |
| Vocal enhancement | Feature 0x09 via 0x0403 (`c.java:3441-3443`; `function.vocalEnhance`) | `SendVocalEnhance` (0x0403 feature 0x09) | **Proven** | — |
| Hearing enhancement | Feature 0x0B (hearingEnhancement / hearingEnhancementNew); hearing test/scan commands 0x0115/0x0116/0x0118/0x011E/0x011F/0x0121 and 0x040D/0x040E/0x0411/0x0415 | `SendHearingEnhance` (0x0403 feature 0x0B); constants for hearing queries defined but only toggle is wired | **Proven** (toggle); **Partial** (scan/detect flows) | `hearingEnhancement` value on `063C14` = 1 |
| Long power mode | Feature 0x17 via 0x0403 (`c.java:3451-3453`; `function.longPowerMode`) | `SendLongPowerMode` (0x0403 feature 0x17) | **Proven** | — |
| Personalized / adaptive noise | Feature 0x0C via 0x0403; set 0x0412 `[action]`; query 0x011C? (282 = 0x011A result); profile `personalNoise`/`personalNoiseCompat.minFirmVersion` | Feature constants only; no command wiring | **Partial** | Out of current UI parity list |
| Bass engine | Query 0x0124 → `CommandUtil.D` (`[min][max][current]`); set 0x041B `[min][max][current]`; profile `bassEngineSupport` | `SendBassEngine` toggles feature 0x1D; `OnePlusProtocolService.ExecuteBassWaveLevelAsync` sends 0x041B `[0xFB,0x05,level]` (non-official shape) | **Proven** (official layout) | Core's level payload is not the official `setBassEngineValue` layout |
| High-audio codec | Query 0x0123; set 0x041A `[codecType, hiresSwitch, allCapability]`; query 0x0114 current codec; profile `highAudio`/`highToneQuality` | `CmdSetHighAudioCodec 0x041A`, `CmdQueryCodecList 0x0123` constants only; `ParseCodecType` for 0x0114 | **Proven (req)**; resp list parse not present | — |
| Other exposed features | 0x041D/0x0127 screen-off delay; 0x0413 host triangle info (flags byte + fields); 0x041C/0x0125 account key; 0x0414/0x011D free-dialog recovery; 0x0410/0x0119 zen mode; 0x040F camera status; 0x0415/0x011E/0x011F/0x0121 ear scan/tone; 0x0421/0x0126/0x0129 spine; 0x0424 LE-Audio action; 0x0425/0x012E AI summary; 0x0426 AI prompt sound; 0x0427/0x0130 volume value; 0x0428/0x0131 translation app; 0x042D/0x0133 tap level; 0x042E voice multi-conversation; 0x042C start/stop record; 0x042B oneshot; 0x0430 speech-assist dialog; 0x012F batched multi-SPP (`MultiSppCmdHelper`) | Constants declared across `OppoProtocol.cs`; almost none wired in `PodManager` | **Proven** (command/payload for those listed in `BluetoothService`/`BtOperate`); **Partial** (response layouts) | Not on WinMelody parity list today; relevant for future parity and for capability-parity completeness |
| Firmware / upgrade channel | 0x0300–0x0306 requests / 0x8300–0x8306 confirmations in `G5/e` (`UpgradeStateMachine`); 0x0107 upgrade capability, 0x0105 version, 0x0101 MTU; frame size bump to 12 388 when 0x0300 seen and cmd 0x0302 | None (out of scope) | **Proven** (constants); not needed for parity surface | — |

---

## 1. What the APK material is and its limits

**Recovered sources** are jadx output in `D:\WinMelody\sources\` (de-obfuscated package/class names in `com.oplus.melody.btsdk.*`, stable identifiers in data classes; some helper packages are single-letter obfuscated, e.g. `E5`, `N5`, `P5`, `q5`, `u5`, `v5`, `W5`, `O5`). **Resources** (`resources/res`, `resources/AndroidManifest.xml`, `resources/assets`) are decoded from `com.heytap.headset_116.9.0-116009000…apk` (package `com.heytap.headset`, manifest line 1). `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` is about artwork download only, not protocol.

Limits that matter for confidence:
- `HeadsetCoreService.j(String, Packet)` (the receive/ACK dispatcher) and `.l(String, Packet)` (send) are jadx stubs ("Method dump skipped", `HeadsetCoreService.java:1453-1476`). So command→handler wiring and a few response layouts cannot be read directly.
- `NotificationCommandManager.b(...)` (the 0x0204/0x8202 event switch) is also a stub (`commands/b.java:69-80`).
- `SetCommandManager`/`BtOperate` classes are R8-merged; only surviving methods are readable (`o5.C1267a` only has `switchCompactnessDetectionStatus` at line 114; `o5.C1270d` is mostly unrelated UI code).
- `E5.a.f1585e` productType default is `101` (`E5/a.java:29`); `DeviceInteractionImpl.h()` maps productType `101 → O5.b` (BR/SPP device) and `102 → N5.h` (GATT device) (`q5/c.java:310-314`).
- `resources/lib` contains only `libvfxmodelviewer-jni.so` and `libglide-webp.so` (no protocol native library).

The local device profile snapshot `Data/DeviceModels.json` (`versionCode: 16007000`, line 15058; `whiteList` at line 4022, 137 entries) matches HeyMelody's `WhitelistConfigDTO` schema (field names in `WhitelistConfigDTO.java:1026-1086`: `noiseReductionMode`, `equalizerMode`, `gameSoundList`, `gameSoundMutexes`, `multiConnectFunctions`, `spatialTypes`, `customEqualizer`, `customEqMax`, …). It is **not shipped in the APK assets** (no match for `multiDevicesConnect`/`noiseReductionMode` in `resources/assets`), i.e. it is a cached/cloud whitelist snapshot — treat it as device-profile data, not as APK-proven protocol.

---

## 2. Transport and framing

### 2.1 Two links, one link-layer

| Link | Official (116.9.0) | Evidence |
|---|---|---|
| BR/EDR SPP (`productType 101`) | RFCOMM socket via `createRfcommSocketToServiceRecord(UUID)` with **`00001107-D102-11E1-9B23-00025B00A5A5`** (`BaseBRDevice.f4386u`) | `P5/b.java:29`, `P5/a.java:152-185` (`createRfcommSocketToServiceRecord`), `q5/c.java:310-314` |
| BLE GATT (`productType 102`) | `BluetoothGatt` LE transport (`connectGatt(..., 2)`), service UUID from whitelist entry `uuid` (default `0000079A-D102-11E1-9B23-00025B00A5A5`), **write** characteristic `0100079A-D102-11E1-9B23-00025B00A5A5` with write type **2 = WRITE_TYPE_NO_RESPONSE**, **notify** characteristic `0200079A-D102-11E1-9B23-00025B00A5A5` (+ CCCD 0x2902), notification retry ×3; also a second `GattConnection` (`mSubGattConnection`) for a paired companion address | `N5/h.java:46-52, 94-101, 213-232`; `N5/f.java:434, 536, 550-571`; `N5/j.java:24, 39` |
| Common link layer | `OPOv1Wrapper` for **both** product types: `DeviceConnectionImpl.c()` builds `V5.a()` + `U5.a` transceiver for 101 **and** 102; frame size from `DeviceInfo.mtu` (default 512 if unset) | `l5/a.java:123-158` |

The 0x55/"GATT 0x55" framing mentioned in the ticket does **not** exist in either the APK or Core; GATT is not a different magic byte, it is the same `0xAA` link layer.

### 2.2 Link-layer frame (OPOv1Wrapper + TLVDataProcessor)

- **TLV packet built by `PacketFactory.a(str, cmd, payload)`** (`E5/b.java:26-45`): 2-byte LE `cmd`, 1-byte per-address incrementing `seq`/transId (0–255), 2-byte LE payload length, payload. Parsed back by `Packet(byte[])` (`E5/a.java:28-51`).
- **Link frame built in `TLVDataProcessor` (`u5/b.java:163-343`)**, derived from the frame-construction loop:
  `0xAA` (SOF) · varint(payload-chunk length + 2 or 3) (7-bit little-endian, 1–2 bytes; generated at lines 273-293) · control/FSN byte (`b18`: 0 = complete single frame; non-zero = multi-frame, last frame sets bits to 3) · reserved `0x00` · optional 1-byte chunk index when multi-frame · chunk of the TLV packet (≤ `f5448l`/`f5451o` bytes, 660 by default, or `upgradeMTU`, or 12 388 for upgrade cmd 0x0302).
- **Receive parse (`OPOv1Wrapper.d(byte[])`, `v5/a.java:60-90`)**: checks `0xAA`, reads varint length, `control = byte[i9+1] & 3`; `control == 0` → single complete frame, payload = bytes from `i9+3`; `control != 0` → multi-frame, payload from `i9+4`; `control == 3` marks the last frame. Reassembly across MTU packets is `spliceMTUPackage` (`v5/a.java:120-211`).
- **Core comparison:** `Core/Protocol/SppFrameCodec.cs:15-71` emits `AA totalLen(1 byte) 00 00 cmd(2) seq(1) payLen(2) payload` — this is byte-compatible with a **single-frame** official packet only while total length ≤127. For payload >120 bytes the official encoder emits a 2-byte varint (`b20` = 2 when frame >129, lines 227-294), which Core cannot emit or parse. Core has no multi-frame assembly. `Core/Protocol/GattFrameCodec.cs:15-55` emits/expects the bare TLV packet without `0xAA`; official wraps GATT in the same `0xAA` link frames and splits to MTU.
- **Why this matters even on Windows:** `Test`/live telemetry in root logs show SPP transport is the current main path; single-frame small requests happen to work. Any response >120 bytes (multi-connect list with several devices, all-EQ list with long names, ear-scan/hearing data) will be split by the headset or be mis-parsed by `SppFrameCodec` (which also treats the 2nd byte of a 2-byte varint as a `command` low byte).

### 2.3 UUIDs and write type

| Item | Official | Core (current) | Impact |
|---|---|---|---|
| SPP RFCOMM service | `00001107-D102-11E1-9B23-00025B00A5A5` (`BaseBRDevice.f4386u`, `P5/b.java:29`) | `OppoProtocol.OppoSppUuid = 0000079A-D102-11E1-9B23-00025B00A5A5` (`Core/Services/OppoProtocol.cs:13`) used by `SppTransport.cs:148`, `WindowsRfcommStreamTransport.cs:374,408,439` | Windows RFCOMM SDP lookup will not find the service unless the buds also publish 0000079A; Core calls `SppTransport` fallback channels 15/1 (`SppTransport.cs:149-150`) — `[Hypothesis]` this is the accidental working path |
| GATT service | whitelist `uuid` (`063C14`: `0000079A-…`) fallback `0000079A-…` (`N5/h.java:46,94-101`) | same service UUID (`WindowsGattTransport.cs:18`) | OK |
| GATT write characteristic | `0100079A-D102-11E1-9B23-00025B00A5A5` (`N5/h.java:49`) | `0000079B-D102-11E1-9B23-00025B00A5A5` (`WindowsGattTransport.cs:19`) | Wrong — GATT connect will fail with "missing TX/RX characteristics" |
| GATT notify characteristic | `0200079A-D102-11E1-9B23-00025B00A5A5` (`N5/h.java:52`) | `0000079C-D102-11E1-9B23-00025B00A5A5` (`WindowsGattTransport.cs:20`) | Wrong |
| GATT write type | `setWriteType(2)` (`N5/j.java:24`) | `GattWriteOption.WriteWithoutResponse` (`WindowsGattTransport.cs:222`) | Matches |
| Dual-transport routing | Commands in `Protocol.f22383b` {256,257,258,259,260,267,3840,3844,269,3843,262} and all `(cmd & 0x7F00)==0x0300` go over GATT when a GATT link exists (`q5/c.java:124-137`, `q5/C1354a.java:24`); commands in `f22384c` {1038,1037,1041,1045,1047,289,1029,3840..3845} stay on SPP (`q5/C1354a.java:34`) | Single transport chosen by `WindowsConnectionTransport` attempts: RFCOMM → Winsock SPP → GATT (`Core/Transport/TransportFactory.cs:41-50`, `WindowsConnectionTransport.cs:92-96`) | Divergence; matters if we want device-info/feature queries to route like the official app |

### 2.4 Handshake / authentication

Exhaustive searches across `sources/` for `hello`, `Hello`, `register`, `auth`, `token`, `1413`, `0x0585`, `B5 50 A0 69` found **no** OPOv1 HELLO/REGISTER/token step in HeyMelody 116.9.0's Java code; the only "register" hits are Android APIs and the notification registration commands 0x0200/0x0201/0x0205 (`commands/b.java`). What official does after a link connects is a sequence of ordinary queries: `0x0100` capability, `0x0101` MTU, `0x0102`/`0x0103` vendor/PID, `0x010B` colour, `0x0105` version, `0x0107` upgrade capability, `0x010D` feature-switch status, `0x0109` ear status, etc., driven by `HeadsetCoreService` messages (see `HeadsetCoreService.java:499-575` for the init messages `MSG_COMMAND_CAPABILITY_INIT_COMPLETE`, `MSG_RECEIVE_REMOTE_VERSION`, `MSG_RECEIVE_REMOTE_MTU`, `MSG_RECEIVE_COLOR_ID`, `MSG_RECEIVE_FEATURE_SWITCH_STATUS`, `MSG_RECEIVE_REMOTE_PRODUCT_ID`).

Root `README.md:50-64, 117-124, 223` claims a community-discovered `HELLO` (`AA 07 00 00 00 01 23 00 00 12`) + 2 s wait + `REGISTER` with token `B5 50 A0 69` for Nord Buds 3 Pro over BLE, and the repo's first commit message is "Cracking OPOv1". That sequence is **not** present in HeyMelody 116.9.0; `[Hypothesis]` it is either (a) a firmware requirement on some BLE-only buds that HeyMelody itself satisfies indirectly (e.g. via the standard GATT service/notification setup or a different app version) or (b) an artifact/misreading of the Nord script. For OnePlus Buds 3 (`063C14`) over SPP, official 116.9.0 uses none, so WinMelody should not send any unless a capture shows an ACK is required.

---

## 3. Command layer, sequence numbers and ACK model

- **Header** (`E5/a.java:28-51`, `u5/b.java:171-177`): `cmd` u16 LE · `transId/seq` u8 · `payloadLen` u16 LE · payload. Core's `PodFrame`/`BuildPacket` matches this 5-byte header.
- **Request/response pairing**: responses set bit 15 of cmd (`cmd | 0x8000`; `E5/b.java:22-24`), payload byte 0 is status (`j1.J(bArr)` → `CommandUtil.J`, `j1.java:443-449`; 0 = success). Official keys pending requests by `(seq<<16)|(cmd&0x7FFF)` (`E5/a.java:53-55`), i.e. **seq is echoed/matched**, and `Address+seq+cmd` timeouts are synthesised as status `6` (`A5/a.java:45-81`, `E5/b.java:22-24`). `SetCommandManager` publishes `SetCommandStateInfo{setStatus=payload[0], rspValue=payload[1], responseCommand=cmd}` on event `1048576` (`commands/d.java:80-102`); `EarphoneRepository.q1()` waits on a 5 s future keyed by `address_cmd` (`EarphoneRepository` `I.java:2030-2032`, `d1()` line 314).
- **Core:** `PacketDispatcher` keys by cmd only, not seq; `SppFrameCodec` hardcodes seq `0xF0`; GATT increments a counter. Works for strictly serialised traffic but loses official dedup/abort semantics.
- **Notification events**: three cmd values appear: `0x0204` (516, "active report") and `0x8202` (33282) and the register ACKs. `commands/b.java:231-245` shows a helper that turns a `[status, eventCode, data…]` triple into a synthetic ACK for the pending request; event dispatch itself is the stub `b(...)`. Core treats `0x0204` payload as `[subType][body…]` and `0x8202` as `[eventId][subType?…]` (`PodManager.cs:97, 158-160`), which may be off by one for `0x8202`.

---

## 4. Capabilities, feature probe and gating

### 4.1 Capability bitmap (0x0100 → 0x8100)

Request `256` empty; response `[status][bitmap…]`, 66 bits max, each set bit expands to command IDs (`Protocol.f22382a`, `q5/C1354a.java:15`; parser `c.java:89-152`). Core's `CapabilityCommands` (`OppoProtocol.cs:231-241`) is content-identical (66 rows, same command groups) and `ParseCapabilityCommands` mirrors the bit expansion. Good.

### 4.2 Feature IDs and the batch status probe (0x010D → 0x810D)

`PollCommandManager.l()` (`c.java:3415-3547`) builds `[count][featureIds…]` from the whitelist function; response parser `CommandUtil.I(offset)` reads `[count][{featureId,status}…]` (`j1.java:423-441`). Feature IDs used by official code:

| ID (hex) | Meaning in official code | Profile / condition (`c.java`) | Core? |
|---|---|---|---|
| 0x04 | Wear detection | added only if `WhitelistUtils.h(config)` (i.e. `wearDetection` enabled) — note `c.java:3422` puts 4 before parsing the config? Actually `if (J.h(whitelistConfigDTOA)) put(4)` (line 3422-3424) | Core sends (unconditionally if `HasWearDetection`) |
| 0x05 | always first entry (volume/battery-related flag; purpose not labelled in source) | line 3418 | Core sends |
| 0x06 | Game mode (legacy / low-latency) | `function.gameMode` or `gameModeList != null` (line 3468) | Core sends |
| 0x09 | Vocal enhancement | `vocalEnhance` (line 3441) | Core sends |
| 0x0B | Hearing enhancement | `hearingEnhancement` or `hearingEnhancementNew` (line 3425) | Core sends |
| 0x0C | Personal noise | `personalNoise` / `personalNoiseCompat.personalNoise` (line 3428) | Core constant only |
| 0x0D | Click to take photo | `clickTakePic`/`clickTakePicNew` (line 3431) | no |
| 0x0F | Zen mode | `zenMode > 0` (line 3434) | no |
| 0x11 | Multi-device / dual device | `multiDevicesConnect == 1 \|\| == 2` (line 3437) | Core sends |
| 0x13 | Headset sound record | `headSetSoundRecord` (line 3444) | no |
| 0x14 | Voice wake | `voiceWake == 1 \|\| == 3` (line 3460) | no |
| 0x15 | Smart call | `smartCall` (line 3454) | no |
| 0x16 | Device lost remind | `deviceLostRemind` (line 3457) | no |
| 0x17 | Long power mode | `longPowerMode` (line 3451) | Core sends |
| 0x18 | High-tone quality / hi-res | `highToneQuality == 1 \|\| == 2` (line 3447) | no |
| 0x19 | Voice command | `voiceCommand == 1 \|\| == 2` (line 3464) | no |
| 0x1B | Spatial audio (legacy / availability) | `spatialTypes != null` (line 3471) | Core sends if SpatialTypes.Count>0 |
| 0x1C | Control auto volume | `controlAutoVolumeSupport` (line 3477) | no |
| 0x1D | Bass engine | `bassEngineSupport` (line 3474) | Core sends |
| 0x1E | Collect logs | `collectLogs` (line 3480) | no |
| 0x1F | (internal, `C0730c.e()` = OEM/colourOS build check, line 3486) | conditional | no |
| 0x21 | Game EQ packages | `gameEqPkgList` non-empty (line 3483) | no |
| 0x22/0x23/0x24 | Spine health | `spineHealth` (lines 3489-3493) | Core sends only 0x22 for "SpineHealth" toggle |
| 0x27 | Game sound | `gameSoundList` non-empty (line 3494) | Core sends |
| 0x28 | Game mode main | same condition, always queried together with 0x27 (line 3494-3497) | Core sends |
| 0x30 | Adaptive volume | `adaptiveVolume` (line 3498) | no |
| 0x31 | Adaptive ear | `adaptiveEar` (line 3501) | no |
| 0x32 | Speech perception | `speechPerception` (line 3504) | no |
| 0x34 | Meeting assistant | `meetingAssistant` (line 3507) | no |
| 0x35 | Long-press volume | `longPressVolume` (line 3510) | no |
| 0x37 | Swift pair | `swiftPair` (line 3513) | no |
| 0x38 | Hearing optimize | `hearingOptimize` (line 3516) | no |
| 0x39 | Incoming call control | `incomingCallControl` (line 3519) | no |

`WhitelistUtils.e(int value, boolean default)` (`J.java:131-139`) is tri-state: `0` = off, `1` = on, anything else (2/3 = firmware/version-gated) falls back to the default. `J.f()` gates `gameMode` by `gameModeList[{version, gameMode}]` (`J.java:141-153`).

Core's `BuildFeatureQuery` (`OppoProtocol.cs:281-302`) covers only {0x05, 0x11, 0x04, 0x09, 0x0B, 0x17, 0x1D, 0x06, 0x28, 0x1B, 0x27} and always adds 0x06 and 0x28 regardless of profile; it omits the config conditions (`J.h`, version checks) and many IDs. That is fine for the current parity toggles but is narrower than official.

`ParseFeatureStatuses` (`OppoProtocol.cs:304-310`) reads pairs from payload index 0; official `CommandUtil.I()` gets count at index 1 and starts pairs at index 2 after status at index 0 (`j1.java:423-441`). `[Hypothesis]` Core's `ParseBatchStatus` is off by one (it will read `(status=0, count)` as a feature) unless the device's 0x810D response omits status, which would be inconsistent with every other response. The live state readback may therefore be silently wrong even when toggles work; verify against a capture of 0x810D.

### 4.3 Notification capability/registration (0x0200/0x0201/0x0205)

`commands/b.java:48-56` query 0x0200; response 0x8200 parser `[status][count][eventIds…]` (lines 118-139). If cmd 0x0205 (517) is supported in the capability set → send 0x0205 `[count][eventIds…]`; else send 0x0201 `[eventId]` for each (lines 150-179). 0x8205 (33285) completes init; then it queries `getEarBudsStatus` 265 (lines 180-184). Core implements the same two registration forms (`PodManager.cs:318-350`), but the desired event IDs {0x01,0x02,0x03,0x06} (`OppoProtocol.cs:126-131`) are inferred, because event meanings live in the stubs. `[Partial]`

---

## 5. Feature details

### 5.1 Battery

- Query 0x0106 (262), empty (`c.java:3336-3344`). Response via `CommandUtil.E(offset)` (`j1.java:264-281`): `[count][{deviceType, raw}…]` with `raw = level & 0x7F`, charging = `raw & 0x80` (`BatteryInfo.java:106-111`; `LENGTH_REMOTE_BATTERY_LEVEL=2`). Device types: `1` left, `2` right, `3` case (`BtOperate.I()` lines 260: `new BatteryInfo(1,left), (2,right), (3,box)`). Battery level is in a per-model radix (`batteryRadix`) normalised by `BatteryInfo.fixBattery` (`BatteryInfo.java:74-88`) — only if `E.r(deviceContext)` (OEM build) and whitelist has `batteryRadix`; `063C14` has no `batteryRadix` key, so decimal.
- Response payload after stripping status: `[status=0][count][deviceType,raw]×count`.
- **Core:** `ParseBattery` (`PodManager.Parsing.cs:97-119`) first handles a legacy SPP shape `[00][04][L][chg][R][chg][C][chg]` (not evidenced by official classes — `[Hypothesis]` it came from captures of another model/protocol), else loops pairs starting at payload[0]. If the real 0x8106 payload is `[status][count][pairs…]`, the loop reads `(status, count)` as a key and shifts every entry by one byte. `ParseBatteryList` (events, `PodManager.Parsing.cs:245-269`) reads count at `[0]` which matches an event body `[count][pairs…]` if event body excludes status. **Verify with capture** before touching (§9).
- `fixBattery` radix logic is missing in Core (decimal assumptions in `ParseBattery`).

### 5.2 Wear detection / in-ear state

- Query 0x0109 (265) `getEarBudsStatus` (`c.java`? no: `W5/C1512a.java:1048-1055` and `commands/b.java:180-184`). Response `CommandUtil.F` → `[count][{deviceType, bits}…]` (`j1.java:283-302`). `StatusInfo(int, byte[])` (`StatusInfo.java:86-93`) defines:
  - `bit0 == 0` → in box; `bit0 == 1` → not in box
  - `bit1 != 0` → in ear
  - `bit2 == 0` → box cover closed; `bit2 == 1` → open
  - `bit3 != 0` → "need safe remind" (drop detection alert)
- Feature toggle: set 0x0403 feature `0x04` (`wearDetection` in profile; `WhitelistUtils.h`).
- **Core:** never sends 0x0109 (relies on event); `ParseWearingData` (`PodManager.Parsing.cs:359-382`) maps whole byte via `0 Disconnected, 1 Taken off, 3 Wearing, 4 In Case, 5 Taken off, 7 Wearing`. Under official bitfield: byte 3 = not-in-box + in-ear + cover-open (wearing) → matches "Wearing"; byte 4 (0b100) = in-box + cover-open → "In Case"; byte 1 = not-in-box + not-in-ear + cover-open → "Taken off"; byte 0 = in-box + not-in-ear + cover-closed → Core says "Disconnected" whereas official says "in box, cover closed". Byte 5/7 both mean in-ear (Core's 5 → "Taken off" is wrong under bitfield if bit0=1,bit1=0,bit2=1 = 5 → not-in-box, not-in-ear, cover-open → "taken off" actually; byte 7 = 0b111 → in-box? bit0=1 → not in box, bit1=1 in ear, bit2=1 open → "Wearing", matches). So Core's lookup is a lossy partial match; event body layout (whether the first byte is count) needs capture.

### 5.3 ANC mode tree and smart/realtime level

**Queries** (`c.java`):
- `{1,1}` current state (line 3364-3370)
- `{3,1}` supported-modes bitmap (line 63-69 `A()`)
- `{4,1}` intelligent/realtime level (line 3594-3600 `r()`)
- `{2,1}` switch-mode; `{2,3}` left long-press; `{2,4}` right long-press; for `longPressType != 0` it queries `{2,3}` and `{2,4}` (line 3628-3651 `t()`)
- all on cmd 0x010C (268).

**Set** 0x0404 (1028) has two payload builders (`BtOperate.N` line 357-378 and `Y` line 654-675):
- `CurrentNoiseModeInfo.getData()` (`CurrentNoiseModeInfo.java:83-115`):
  - type 1 (mode bitmap) → `[0x01, 0x01, bitmap…]` where bit `i` (LSB-first across bytes) selects **protocolIndex** `i`
  - type 2 (level) → `[0x01, 0x02, level]`
- `NoiseReductionInfo.getData()` (`NoiseReductionInfo.java:27-35, 46-66`): `[action][type][value LE, minimal 1–4 bytes]`; used for long-press switch list (`action` = 0x02, `type` = 3 left / 4 right, `value` = mode bitmask) and likely for "support" bitmaps (`action=1`, `type=1` bitmap? parsed from 0x810C `[action][type][value]`). `NoiseReductionInfoDTO.isNoiseReductionModeInfo()` treats `type ∈ {1,3,4}` as mode info; `isSupportNoiseReductionModeValue(index)` tests `(1<<index) & value` (`NoiseReductionInfoDTO.java:93-111`).
- **Response 0x810C** parse is not exposed (dispatcher stub). Surviving data classes imply a payload shape `[status][type][…]`:
  - `CurrentNoiseModeInfo` (type 1 → bitmap bytes, type 2 → level byte),
  - `IntelligentNoiseModeInfo` (`[type=1][bitmap…]`),
  - and Core's `ParseAnc` assumes a leading byte then `type == 0x04` for realtime (`PodManager.Parsing.cs:130-179`). **Needs capture** to pin the exact 0x810C wire bytes for `{1,1}`, `{3,1}`, `{4,1}`.

**Mode tree semantics** (`NoiseReductionItem.java:210-233, 283-389`; `H8/C1027g.java:17-77`; `H8/C1024d.java:90-162`; strings 1688-1693, 528, 787, 800, 820):

| `modeType` | Official label (strings) | Role |
|---|---|---|
| 1 | Off ("Off") | top-level; may have a single child of modeType 1 (alternate protocolIndex) |
| 2 | Transparency | top-level; may have a single child of modeType 2 |
| 3 | Noise cancellation (weak / "Low") | child of 5 (or top-level) |
| 4 | Max noise cancellation / "High" | child of 5 (or top-level) |
| 5 | "Noise cancellation" | parent whose children are 7/4/8/3 |
| 6 | pass-through with voice ("Voice") | child of 2 |
| 7 | Auto ("Auto", realtime) | child of 5; realtime-level source |
| 8 | "Moderate" | child of 5 |
| 10 | Adaptive ("Adaptive") | top-level variant for other models |

`childrenMode` parent container choice in `C1024d`: only parent `modeType == 2` (if child 6 present) and parent `modeType == 5` get a child-item manager; `decideByEarDevice` gates a mode on the `NoiseReductionInfo` support bitmap (`NoiseReductionItem.java:223-233`). `noiseReductionUIVersion` orders top-level items; `strongNoiseReductionRealTime` toggles realtime emphasis.

**OnePlus Buds 3 (`063C14`) profile** (`Data/DeviceModels.json:11800-11872`, entry lines 11866-11871): `noiseReductionMode` = top `5` (protocolIndex 1; children: 7→7, 4→4, 8→5, 3→6), top `1` (protocolIndex 0; child 1→3), top `2` (protocolIndex 2; child 2→8).

**Core comparison:** `DeviceProfileLoader.ModeKey` (`DeviceProfileLoader.cs:385-397`) maps 1 Off, 2 Transparency, 3 Light, 4 Deep, 5 NC, 6 **Adaptive** (official 6 is voice pass-through), 7 Smart, 8 Medium, 10 Adaptive. `BuildAncOptions` (`DeviceProfileLoader.cs:421-477`) yields for `063C14` options: "NC" parent (children Smart/Deep/Medium/Light) → good; "Off" (idx 0, and idx 3 mapped to Off via the single-child rule) → good; "Transparency" (idx 2, and idx 8) → good. `AncPayloadByIndex(idx)` produces `[1,1,bitmap]` same as official `CurrentNoiseModeInfo.getData()`, so setting index 7 gives `{0x01,0x01,0x80}`, index 4 `{…,0x10}`, index 5 `{…,0x20}`, index 6 `{…,0x40}`, index 0 `{…,0x01}`, index 2 `{…,0x04}`, index 3 `{…,0x08}`, index 8 `{0x01,0x01,0x00,0x01}`. `PktAncMode` legacy payloads match `AncValues` for modes Off/Smart/Light/Medium/Deep/Adaptive/Transparency — note `AncAdaptive` `{0x01,0x01,0x00,0x08}` encodes index 11? (bit 3 of second byte = bit 11) which is not an official index on `063C14`; only used when profile has modeType 10 at index 11.
Core's `AncSmart = {1,1,0x80}` = index 7 = official "Auto" — matches `063C14` index 7. Core does not implement `decideByEarDevice`, `noiseReductionUIVersion` ordering, modeType 6 label, or `{3,1}`/`{2,1}` queries.

### 5.4 Master EQ and custom EQ

- **Master EQ preset:** set 0x0406 with single byte `equalizerModeType` (`BtOperate.Q`, line 477-498: `EqualizerModeInfo.getEqualizerModeType()`, i.e. the **profile `protocolIndex`** of the selected entry, since query response stores `getEqualizerModeType()` back as "current type" — `C0844f.java:70-72`, `z6/d.java:70`). Query 0x010F returns one byte (`EqualizerModeInfo(int i, byte[])` reads `bArr[i]`).
  - Profile for `063C14`: `equalizerMode` rows `{11, idx 0}, {14, idx 2}, {12, idx 1}` → 3 presets at indices 0, 1, 2.
  - Official display names for modeType 11/12/14 are not all in `J7/v.java:71-98` (only modeTypes 1–4 map to local strings: Classic, Bass, Clear Vocals, Clear). ModeTypes ≥10 are resolved via whitelist/remote strings or `summaryId` (`J7/p.java:854-856`). `Data/EqModeNames.en.json` (an OppoPodsManager-derived table) maps 11→"Balanced (Default)", 12→"Deep Sea Bass", 14→"Pure Vocals"; `strings.xml:1275-1289` has `melody_ui_equalizer_balanced` "Balanced (Default)" but not "Deep Sea Bass"/"Pure Vocals" as local literals (they are remote/resource-id names). `[Partial]` for display names, **Proven** for indices and set/query.
- **Custom EQ:**
  - Query all 0x0122: official `PollCommandManager.c()` sends 290 (0x0122) with **empty** payload (`c.java:3327-3334`; `BtOperate.k()` calls it at `W5/C1512a.java:1008-1017`), whereas Core sends `PayQueryEqAll {1,5}` (`OppoProtocol.cs:272`, `PodManager.cs:589`) — a divergence to verify against capture. `[Hypothesis]` `{1,5}` came from an earlier community/OppoPodsManager note rather than from this code path.
  - Response 0x8122 parser `CommandUtil.C(offset, bArr)` (`j1.java:93-249`): `[status][count][entry…]`; entry = `isSelected(1) minValue(1 signed) maxValue(1 signed) eqId(1) nameLen(1) name[nameLen] freqCount(1) freqCount × {freq u16 LE, gain s8}`.
  - Set 0x0418 (`BtOperate.P`, lines 413-475): `[action(1 create/2 update/3 delete)][minValue][maxValue][eqId][nameLen][name][freqCount][{freq u16 LE, gain}…]`; for action 3 the payload is the same header with the existing entry.
  - Supports custom EQ: profile `customEqualizer` (Buds 3 = 1), `equalizer: 4` (preset count), `customEqMax`, `customEqUiVersion`; `customEqFrequency` array optional (not in `063C14` → band frequencies must be read back from 0x8122 response / captured).
  - **Core matches official byte-for-byte** in `ParseEqAll`, `EqInfoPayload/EqDetail/EqUpdate/EqDelete` (`OppoProtocol.cs:457-550`) and `SendCustomEq/Update/Delete/ParseEqAll` (`PodManager.cs:598-648`, `PodManager.Parsing.cs:396-448`). Differences: Core's `SendQueryEqAll` payload `{1,5}` vs official empty; Core parses names as UTF-8 vs `Charset.defaultCharset()` (UTF-8 on Android); Core's pending-delete filtering is an app-side workaround for response ordering.

### 5.5 Spatial audio, game mode, game sound, mutex

- **Legacy spatial (feature 0x1B):** `HeadSetSpatialAudioVM.f()` index 0 → `z0(addr, 27, false)`, index 1 → `z0(addr, 27, true)` (`HeadSetSpatialAudioVM.java:34-63`), i.e. `setSwitchFeature(0x1B, on)`. `z0` → `EarphoneRepository.A0(str, featureId, enable, true)` → intent 1012 → `BtOperate.Z` → 0x0403 `[0x1B, 1/0]` (`I.java:368-380, 2225-2227`; `BluetoothService.java:150-152`; `BtOperate` lines 677-709).
- **3-mode spatial** (`spatialTypes` present AND 0x012A supported): query 0x012A empty → response `[status][type]`; set 0x0422 `[type]`; types 0 Off, 1 Fixed/On, 2 Head tracking (`S8/i.java:565-595`; `HeadSetSpatialAudioVMV2.java:30-47` → `EarphoneRepository.m0` → `q1(str, 1058, …)` at `I.java:1918-1924`; `BtOperate.T` 0x0422 at lines 532-540; `BluetoothService.java:1068-1094`). `063C14` `spatialTypes: [0,1]` → Off/Fixed. Core's `ResolveSpatialProtocol` (0x012A in supported commands → V2 else legacy), `SendSpatial`, `SendSpatialAudio`, `ParseHeadsetSpatialType` match. Core's `ParseHeadsetSpatialType` expects `[0][type]` — consistent with `[status][type]`.
- **Game mode:** UI switch uses `setSwitchFeature` via `EarphoneRepository.z0(str, featureId, enable)`:
  - `gamemode/a.java:595-623` `z()`: `z0(str, 6, enable)` "setGameModeStatus" (legacy / low-latency = feature 0x06)
  - `gamemode/a.java:143-173` `A()`: `z0(str, 40, enable)` "setGameModeMainEnable" (feature 0x28, when game sound exists)
  - `t7/l.java:90-96` turns off feature 40 then feature 6 when exiting/forcing sound off.
  - Separate: `0x0420` `setGameStatus [type, status]` (`BluetoothService.java:1074`→ case 1074 built from `EarphoneRepository.l0()` "setGameEqualizerStatus", `I.java:1896-1902`; intent 1074 in `r.java`), i.e. game-EQ type/status, not the low-latency switch.
  - Game mode returned feature in probe: `{0x06, 0x28}` (not 0x29); Core's `GameModeFeature`/`ResolveGameModeProtocol` approximates this.
- **Game sound:** set 0x0423 `[gameSoundType, enable 1/0]` (`BluetoothService.java:1077` case → `BtOperate.setGameSoundTypeEnable`? built in case 1077 lines 572-583: `new byte[]{(byte) iC15, zB ? 1 : 0}`; line 578 logs type). Query 0x012B returns `GameSoundInfo` (`[status][selectType]…` plus support types; `GameSoundInfo.java` fields `selectType`, `supportTypes`; parser stub). `GameSoundManager` (`W4/c.java:165-193`) observes foreground game package and sends `(type, true/false)` after 500 ms via `W4/b.java:50-75` → `C6.a.c().d(str, type, enable)` → `C6/g.java:56-66` → intent 1077 → cmd 1059. `063C14` `gameSoundList: [{packageName: com.tencent.tmgp.pubgmhd, type: 1}, {type: 0}]` → types {0, 1}; `type 0` is default/off.
  - **Core divergence:** `PodManager.SendGameSound` (`PodManager.cs:552-559`) sends `[type, 1]` when on and `[0, 1]` when off via `FeatureSwitchPayload(type, true)`; official sends `[gameSoundType, 0]` when off and `[gameSoundType, 1]` when on. Also Core's `Caps.GameSoundType` takes only the first non-zero type (1). Fix before field testing.
- **Mutual exclusions:** profile `gameSoundMutexes` (`063C14`: `[1,2,3]`). `GameSoundManager.c()`: mutex value 2 means "spatial/game-sound mutex" (`W4/c.java:204-222`). `GameSoundMutexHelper` (`t7/l.java:110-111` strings): mutex types 1 and 3 = EQ/equalizer, 2 = spatial (OnePlus 3D Audio), 4 = hearing-optimize/adaptive-sound. The app shows a confirm dialog, then disables the conflicting feature by calling its setter (e.g. `setGameModeMainEnable(false)` then `setGameModeStatus(false)`; or turns off spatial/EQ/adaptive). Core: `GameSoundMutexEq` (1/3) and `GameSoundMutexSpatial` (2) on `DeviceCapabilities` (`DeviceCapabilities.cs:106-108`); Core's `GameSoundMutex` semantics match for 1/2/3, mutex 4 unimplemented. Note Core only *lists* the mutex flags; the mutual-exclusion enforcement is UI/app-level (does not exist in `Core/Services/PodManager.cs` besides those properties).

### 5.6 Dual device / multi-device management

- Toggle "dual device simultaneous connection": feature 0x11 via 0x0403 (`c.java:3437-3440`; Core `SendDualDevice`).
- List: query 0x0112 empty (`c.java`? actually `BtOperate.y()` line 1151-1159 sends 274). Response `CommandUtil.H(offset, bArr)` (`j1.java:324-421`):
  `[status][count]{ mac[6, little-endian] · lenByte (3 + nameLen; official reads it as `iH` at offset 6) · connState(1) · flag(1) · nameLen(1) · name[nameLen] }×count`
  with `flag & 1` = isCurrentDevice, `flag & 2` = isMainAudioDevice, `flag & 4` = isAudioActive, bits 3–5 = deviceType (`((flag>>3)&1) | ((flag>>4)&1)<<1 | ((flag>>5)&1)<<2`).
  - Core's `ParseMultiConnect` (`PodManager.Parsing.cs:487-561`) parses the same total entry length and flag bits (0/1/2), but: stores byte 6 as `ElemByte6` (it is the length byte, not metadata), hardcodes `DeviceType=0`; sorts list by current+name (official preserves wire order); doesn't skip zero-MAC entries (official does).
- Priority: query 0x0132 with payload `[1]` or `[2]` (`BluetoothService.java:1087` calls `r11` on `c.getMultiConnectPriorityDevice` with `new byte[]{ zB4 ? 2 : 1 }`; invoked via `MultiDevicesConnectRepository.g(str, bool)` → intent 1087, `multidevicesconnect/a.java:111-118`). Response 0x8132 layout is parsed by repo code we did not read; Core's `ParseMultiPriority` (`PodManager.Parsing.cs:563-618`) handles two guessed shapes (`[00][01/02]…` or `[01/02]…`), `level = 1..2` high priority, `modeByte 0 = auto` else MAC. **[Partial], needs capture.** Core sends empty payload — fix to `[1]`/`[2]` and verify both responses.
- Ops 0x0429 (1065) `operateMultiConnectHandheldDevice` (`BluetoothService.java:1088-1089`, lines 690-755):
  - op 1 (connect) / 2 (disconnect) / 3 (unpair): `[op][mac6]` (7 bytes)
  - op 4 (set priority): `[4][1][mac6]` (8 bytes) when explicit device; `[4][0]` (2 bytes) for automatic/clear (bool `zB5 = param_arg_1`). Core's `OppoProtocol.MultiConnectOpPayload` (`OppoProtocol.MultiDevice.cs:15-38`) and `SendMultiConnectSetPriority`/`SendMultiConnectAutoSwitch` (`PodManager.cs:378-415`) match exactly.
  - Gating: official uses `multiConnectFunctions[{functionType,minFirmVersion}]` (`R8/k.java:230-237`, `R8/c.java:27` `unpairDevice`) and `multiDevicesConnect` (1 = basic, 2 = managed; also `C0823c`?); Core uses `MultiDevicesConnect >= 2 && supportedCommands.Contains(0x0429)` (`DeviceCapabilities.cs:75-79`). For `063C14`: `multiDevicesConnect: 1` → official shows only dual-device toggle, no list/priority/unpair UI; Core's `HasDualDevice=true`, `HasMultiConnectManage=false`, `CanUnpair=false` — consistent.

### 5.7 Related device (dual-connection phone link)

- Set 0x0408 (1032) via `BtOperate.W` (lines 591-642): `[hostType][hostMac6][count(≤6)]` then per related device `[type(1)][mac6][state(1)]` (8 bytes each). Structs `RelatedDeviceInfo`/`RelatedDevice` (`api/data/RelatedDeviceInfo.java`, `RelatedDevice.java`).
- Capability: bit 29 (274/0x0112), bit 47 (0x0408 = 1032) (`q5/C1354a.java:15` rows 29 and 47); `PollCommandManager.D()` posts message 40 = `c(1032)`.
- **Core:** `SendRelatedDevice`/`RelatedDeviceInfoPayload` exists in `OppoProtocol.MultiDevice.cs:43-63` but is not exposed by `IPodManager`/`PodManager`; it fills each entry's `type` from `device.ElemByte6` (the list length byte) — wrong. Official `RelatedDevice.type` source values are not in the surviving code. `[Partial]` — needs capture if this feature is added.

### 5.8 Find device, vocal/hearing, long-power

- **Find device:** set 0x0400 `[1]`/`[0]` (`BtOperate.R` lines 500-514; `BluetoothService.java:147-149` case 1011; `PlayToneStateMachine` `D7/C0411l.java:102,113`). Core matches (`SendFindDevice`, `CmdSetFindMode = 0x0400`).
- **Vocal enhance:** feature `0x09` (`c.java:3441-3443`; set via 0x0403 `[0x09, 1/0]`). Core matches.
- **Hearing enhance:** feature `0x0B`; profile `hearingEnhancement`/`hearingEnhancementNew`. Further hearing flows exist (hearing test/detect/scan/ear restore): `BtOperate.F` (0x040D process detection: payload `[type, ...]`, type 3 → 3-byte, type 4 → `[4, param, int32]`), `BtOperate.M` (0x040E detection data), `BtOperate.O` (0x0411 restore data `[count][items]`), `BtOperate.L` (0x0415 ear scan data), queries 0x0115 (277), 0x0116 (278), 0x0118 (280), 0x011E (286), 0x011F (287), 0x0121 (289). Core only has the toggle + constants.
- **Long power mode:** feature `0x17` (`c.java:3451-3453`). Core matches.
- **Wear detection toggle:** feature `0x04`. Core matches.

### 5.9 Identity, firmware and codec

- PID: query 0x0103 (259), response `[0][pid 3 LE]`; official formats as 6 hex chars uppercase (`j1.U(int)` `j1.java:615-617`). Core `ParseProductId` matches.
- Colour ID: query 0x010B (267) (`c.java:3372-3378`); response parse is in stub; official stores `MSG_RECEIVE_COLOR_ID` (`HeadsetCoreService.java:597-601`). Core has `CmdQueryColorId` constant and `ColorId="3"` default from profile but never queries.
- Phone build model: 0x041F (1055) `[len][Build.MODEL UTF-8]` (`c.java:3289-3309`); Core's `BuildModelPayload` matches but is never sent.
- Vendor ID 0x0102 (258) `[2-byte LE vid]`, PID 0x0103 (259), MTU 0x0101 (257) `[00 02]`=512 (`c.java:3661-3689`); responses: MTU `[0][u16 LE]` (`c.java:154-168`).
- Version/firmware: 0x0105 (261) (empty) → payload `[status][len?][ASCII "deviceType,versionType,version[,deviceType,versionType,version…]"]` (`CommandUtil.K`, `j1.java:457-545`; `VersionInfo.java:102-124`: deviceType 1/2/3 → left/right/case else 255; versionType e.g. 2/3; version string). Core's `ParseVersion` (`OppoProtocol.cs:366-376`) reads UTF-8 from index 2 and only returns a single string (not the triplet list) — likely fragile; needs capture of real 0x8105 bytes.
- Codec: query 0x0114 (276) (`c.java:3346-3353`): `ParseCodecType` handles `[0][codec]` (SPP) and `[0][n][{codec,flag}×n]` (GATT) (`OppoProtocol.cs:378-404`); official `CodecType` event (`HeadsetCoreService.java:992`) and `CodecList` 0x0123 (291) + `setHighAudioCodecType` 0x041A (1050) `[codecType, hiresSwitch, allCapability]` (`BluetoothService.java:339-352`). Core has constants for 0x0123/0x041A, only wires 0x0114.
- Battery/wear/color/version init order is driven by `HeadsetCoreService` messages and `EarphoneRepository` (`B0` `getCodecType`? `I.java:382-390`), not by a fixed script like Core's `ConnectAsync`.

### 5.10 Other exposed features (not on current parity list)

`BluetoothService.java` message table (lines 116-890) and `BtOperate` give the complete request catalogue: battery/ANC/EQ/spatial/game/multi already covered, plus:
- 0x041D (1053) screen-off broadcast delay `[byte]`, query 0x0127 (295) `[byte]`
- 0x0413 (1043) host triangle info (flag bitmask byte + 0 followed by present fields: version, screen-on, occupy-manual, auto-switch-link-opened, music-active; lines 411-460)
- 0x041C (1052) account key: `[1][1][hexLen][key bytes]` set, `[2]` delete; query 0x0125 (293)
- 0x0414 (1044) free-dialog recovery time `[byte]`, query 0x011D (285)
- 0x0410 (1040) zen mode check info, query 0x0119 (281)
- 0x040F (1039) camera status `[byte]`
- 0x0415 (1045) ear scan data; 0x0411 (1041) ear restore data; 0x040D/0x040E hearing detect
- 0x0421 (1057) spine range `[status, step]`; 0x0126 (294) spine history 8 bytes; 0x0129 (297) calibrated state
- 0x0424 (1060) LE-Audio action `[type, value]`
- 0x0425 (1061) AI summary type `[type]`, query 0x012E (302); 0x0426 (1062) AI prompt sound `[value]`
- 0x0427 (1063) volume value `[value]`, query 0x0130 (304); 0x0428 (1064) translation app status `[status, type]`, query 0x0131 (305)
- 0x042D (1069) tap level setting `[level]`, query 0x0133 (307)
- 0x042E (1070) voice multi-conversation status `[value]`
- 0x042C (1068) start/stop recording `[1/0, 0]`
- 0x042B (1067) oneshot operate `[type, value]`
- 0x0430 (1072) speech-assist dialog status `[status]`
- 0x012F (303) multi-SPP batch request: `[count][cmd u16 LE][len u16 LE][sub-payload]…` → response `0x812F` (`D5/a.java:39-146`)
- diagnostic/commands 0x0F00 (3840) debug switch, 0x0F03 (3843) diagnostic command, 0x0F04 (3844) debug feature modules, 0x0F05?; upgrade 0x0300–0x0306 (`G5/e.java:125-165`).

These are **proven request formats** but have no WinMelody UI support and no entries in `IPodManager`.

---

## 6. Where the ported backend diverges or is incomplete

### 6.1 Transport/framing (see §2 for evidence)
1. `WindowsGattTransport.cs:18-20` TX/RX characteristic UUIDs wrong (`0000079B/9C` vs `0100079A/0200079A`).
2. `GattFrameCodec` omits the `0xAA` OPOv1 link wrapper used on GATT too (`DeviceConnectionImpl`, `TLVDataProcessor`).
3. `SppFrameCodec`: 1-byte length only; no 2-byte varint; no control/FSN handling; no multi-frame reassembly/splitting. `MaxFrame=512` guard would reject valid frames >512 from split reads? (only length header is 1 byte so can't exceed 255).
4. RFCOMM service lookup uses `0000079A` (`OppoSppUuid`) not `00001107-D102-11E1-9B23-00025B00A5A5`; `SppTransport` only falls back to raw channel 15/1 (Winsock).
5. Single transport per session; official routes a set of queries over GATT and others over SPP simultaneously.
6. `PacketDispatcher` matches by cmd, ignores seq echo; `SppFrameCodec` fixed seq `0xF0` vs official per-address incrementing seq.

### 6.2 Protocol/parsers
| Area | Core location | Official | Assessment |
|---|---|---|---|
| Battery response | `PodManager.Parsing.cs:97-119` | `[status][count][{type,level\|charge}…]` (`CommandUtil.E`, `BatteryInfo`) | **[Hypothesis] off-by-one**; SPP `00 04 …` branch not evidenced; verify |
| Feature/batch response | `PodManager.Parsing.cs:450-485`, `OppoProtocol.cs:304-310` | `[status][count][{feature,status}…]` (`CommandUtil.I`) | **[Hypothesis] does not skip status/count** |
| ANC response (0x810C) | `PodManager.Parsing.cs:130-179` | data classes exist, dispatcher stubbed | **Unknown**; needs capture |
| Wear status | `PodManager.Parsing.cs:359-382` | bitfield `inBox/inEar/coverClose/safeRemind` (`StatusInfo`) | **Diverges** (enum vs bitfield) |
| Multi-connect list | `PodManager.Parsing.cs:487-561` | `CommandUtil.H` (length byte at offset 6; type bits 3–5; zero-MAC skipped) | Mostly right; misuse of `ElemByte6`; type+branch order differ |
| Multi priority | `PodManager.Parsing.cs:563-618` | query `[1]`/`[2]`, response layout not recovered | **Guess**; needs capture |
| Related-device `type` | `OppoProtocol.MultiDevice.cs:43-63` | `RelatedDevice.type` (unknown values) | `ElemByte6` is a length byte → **wrong** |
| Game sound off | `PodManager.cs:552-559` | `[type, 0]` (`BluetoothService.java:572-583`) | **Wrong** off payload |
| Game mode feature pick | `PodManager.cs:500-508`, `DeviceCapabilities.cs:89-104` | feature 6 vs 40 chosen by `gameSoundList`/`gameModeList` gating + probed 0x06/0x28 | Close; add gating |
| EQ-all query payload | `PodManager.cs:581-590`, `OppoProtocol.cs:272` | 0x0122 **empty** payload (`c.java:3332`) | Verify `{1,5}` vs empty |
| Batch feature probe | `OppoProtocol.cs:281-302` | full list in §4.2 | Subset; always probes 0x27/0x28 even without game sound |
| Version text | `OppoProtocol.cs:366-376` | comma triplets (`CommandUtil.K`, `VersionInfo`) | **Fragile**; needs capture |
| ModeType 6 label | `DeviceProfileLoader.cs:385-397` | Voice pass-through (strings 1690) | Wrong label/payload would be `AncAdaptive` |
| Legacy ANC swap | `OppoProtocol.Anc.cs:29-34` | not evidenced in official code | Legacy heuristic from captures; verify |
| `AncAdaptive` | `OppoProtocol.Anc.cs:12` | modeType 10/adaptive mapping not in Buds 3 profile | only for models with index 11 |
| Custom EQ band freqs | `DeviceCapabilities.cs:125`, `PodManager.cs:592-596` | profile `customEqFrequency` optional; else read 0x8122 | `063C14` has no `customEqFrequency`; hardcoded `[62,250,1000,4000,8000,16000]` is unverified for Buds 3 |
| Missing queries | `PodManager.cs:208-316` | 0x0109 ear status, 0x010B colour, 0x041F build model, 0x0101 MTU, 0x0107 upgrade cap | Add for parity/Buds 3 bring-up |
| `OnePlusProtocolService` legacy path | `Core/Services/OnePlusProtocolService.cs:44-112` | 0x041B payload `[min,max,current]` | `ExecuteBassWaveLevelAsync` sends `[0xFB,0x05,level]` — not official; legacy code path used by `BluetoothProvider` |

### 6.3 What is already solid in Core
- Command constants for most parity features (`OppoProtocol.cs:19-123`), capability table identical to official (`Protocol.f22382a`), capability parse/bitmap logic, 0x0403 feature-switch builder, 0x0404 ANC bitmap payload by index, 0x0406 EQ preset byte, 0x0418 EQ detail CRUD layout, 0x0422 spatial mode payload, 0x0429 multi-connect ops payload, 0x0400 find payload, 0x0408 related-device layout (except `type`), 0x0103 PID parse, 0x0100/0x012A/0x012B/0x0114/0x8106–0x8122 dispatch cases, EQ names/localisation tables in `Data/EqModeNames*.json`, model profile parsing and `063C14` capability extraction (`HasDualDevice`, `HasCustomEq`, `HasGameSound`, `HasBassEngine`, `HasSpatialAudio` vs `HasSpatialSound`, `HasWearDetection`, `HasVocalEnhance`, `HasHearingEnhancement`, `HasLongPowerMode`, `AncOptions`).

---

## 7. OnePlus Buds 3 (`063C14`, colour 3) profile facts

From `Data/DeviceModels.json` entry lines 11800-11872 (id line 11867): `type: "T1"`, `supportSpp: true`, `uuid: "0000079A-D102-11E1-9B23-00025B00A5A5"`, `podsVersion`/`minVersion`/`opsPodsVersion: 14001001`. `function` (verbatim values):
- `noiseReductionMode`: top 5(pidx 1)–children {7→7, 4→4, 8→5, 3→6}; top 1(pidx 0)–child {1→3}; top 2(pidx 2)–child {2→8}
- `equalizer: 4`, `equalizerMode`: 11→0, 14→2, 12→1; `equalizerModeCompat`: 13→3 (minFirmVersion 119, tag 0, order 4); `customEqualizer: 1`
- `multiDevicesConnect: 1`, `autoSwitchLink: 1`, `related: 1`, `wearDetection: 1`, `fitDetection: 1`, `findDevice: 1`, `earScan: 1`
- `spatialTypes: [0, 1]`, `spatialDescriptionType: 4`, `spatialVip: 1`, `highToneQuality: 1`, `dolbyAtmos: 1`, `bassEngineSupport: 1`, `hearingEnhancement: 1`, `gameSoundList: [{packageName: "com.tencent.tmgp.pubgmhd", type: 1}, {type: 0}]`, `gameSoundMutexes: [1,2,3]`
- `batteryInfo: 1`, `clickTakePic: 1`, `diagnostic: 1`, `autoFirmwareUpdate: 1`, `controlAutoVolumeSupport: 1`, `controlGuideSupport: 1`, `cleanGuide: 1`, `fastDiscovery: 1`, `customDress: 1`, `headSetSoundRecord: 0`, `voiceCommand` not present, `vocalEnhance` not present, `longPowerMode` not present, `gameMode`/`gameModeList` not present.

Implications: for Buds 3, official UI exposes dual-device toggle only (no list/unpair), no vocal enhance/long-power/game-mode-low-latency via profile (game sound is the game feature; the 0x06/0x28 feature-probe still includes 0x06 unconditionally only if profile says gameMode — for Buds 3 `gameSoundList` triggers 0x27+0x28, not 0x06). Core's `FunctionGameModeSupported` returns false from profile, but `FromJson` sets `HasGameSound=true`, `GameModeFeatureId=0x28`, `HasGameMode=true` (`DeviceProfileLoader.cs:285-302`) — matches official game-sound main feature, but Core will also try to show a separate "Game mode" toggle. `[Hypothesis]` official Buds 3 folds game mode and game sound under feature 0x28 only.

---

## 8. Recommended replacement order and capture plan

Order is chosen to fix foundation mismatches before behaviour, and each step maps onto existing seams (`IPodTransport`/`IFrameCodec`, `PacketDispatcher`, `OppoProtocol`, `DeviceCapabilities`/`DeviceProfileLoader`, `PodManager`, `IPodManager`, legacy `BluetoothProvider`/`OnePlusProtocolService`):

1. **Link layer module (`Core/Protocol` + transports)** — implement true OPOv1 link framing (`0xAA` + varint + ctrl/FSN + chunk index + reassembly), fix GATT UUIDs (`0100079A`/`0200079A`) and RFCOMM UUID (`00001107-D102-…`), keep write-without-response. Verify against a real SPP capture and, if relevant, a GATT capture on `063C14`.
2. **Session/ACK model (`PacketDispatcher`)** — echo/match seq (if capture confirms echo), per-address tx counter, official status semantics (0 = success, 6 = timeout, `rspValue = payload[1]`), and the official dual-transport routing table (`f22383b`/`f22384c`) if GATT coexistence is needed.
3. **Profile/capability layer (`DeviceProfileLoader`, `DeviceCapabilities`)** — fix modeType 6 label; add tri-state feature gating (`J.e`) and `gameModeList`/`multiConnectFunctions` version gates; add `multiDevicesConnect` vs manage gating; keep capability table (already correct); optionally add `decideByEarDevice`/`noiseReductionUIVersion`/`customEqFrequency` fallback from 0x8122.
4. **Query/response decoders (`OppoProtocol`, `PodManager.Parsing`)** — fix battery/batch status+count handling, wear bitfield, multi-connect list (length byte/type bits/zero-MAC skip), multi-priority query `[1]`/`[2]` and response; capture-verify 0x810C/0x8112/0x8132/0x8122/0x812B/0x8105.
5. **Setters (`OppoProtocol`, `PodManager`)** — fix game-sound off payload `[type,0]`, related-device `type` semantics, EQ-all query payload (empty vs `{1,5}`), game-mode feature gating (0x06 vs 0x28), add missing identity/init queries (0x0109, 0x010B, 0x041F, 0x0101) and add `0x0403` feature list completeness if the UI expands.
6. **Feature modules** — add hearing/ear-scan or multi-device management only where profile supports; retire/ignore the legacy `OnePlusProtocolService` payloads (`0x041B [FB,05,level]`) or align them to `[min,max,current]`.
7. **Parity additions** — screen-off delay, account key, AI summary/translate, tap level, voice multi-conversation, recording, oneshot, host triangle, zen mode, spine, high-audio codec list/set, bass-engine value, adaptive noise, if/when UI parity scope expands.

**Must-capture list on OnePlus Buds 3 (SPP first, GATT second):**
- Full connect/init exchange: order and payloads of 0x0100, 0x0101, 0x0103, 0x010B, 0x0105, 0x0107, 0x010D, 0x0109, 0x0112, 0x0132, 0x0200/0x0205; confirm absence/presence of HELLO/REGISTER.
- Exact 0x8100, 0x8106, 0x810C (answers to `{1,1}`, `{3,1}`, `{4,1}`, `{2,1}`/`{2,3}`/`{2,4}`), 0x810D, 0x810F, 0x8112, 0x8114, 0x8118? 0x011E ear scan if used, 0x011F, 0x0121, 0x8122 (empty vs `{1,5}`), 0x8123, 0x8124, 0x012A, 0x812B, 0x8132 (for `[1]` and `[2]`), 0x0109 responses.
- ACK payloads for 0x0403, 0x0404, 0x0406, 0x0418, 0x0422, 0x0423, 0x0429, 0x0400: confirm `[status, rspValue…]` and whether seq is echoed; confirm whether 0x0404 `[1,1,0x80]` returns bitmap or value.
- Multi-frame traffic: trigger a multi-connect list with ≥2 entries and an EQ-all response with custom names to observe varint/ctrl/FCS/chunk-index and reassembly.
- Event capture: 0x0204 vs 0x8202 payloads for battery, wear, ANC change, game mode; confirm event IDs registered from 0x8200.
- Verify whether Windows RFCOMM can open `00001107-D102-…` directly or only via raw channel; verify GATT service/characteristic discovery with `0100079A`/`0200079A`.

---

## Open questions / evidence still needed

1. **Exact 0x810C / 0x810D / 0x8106 wire bytes** — parsers exist but the dispatcher `HeadsetCoreService.j` was not decompiled; Core's off-by-one suspicions cannot be proven from the APK alone.
2. **0x8105 version payload** — does it start with `[status][len]` or `[status][ascii]`? `CommandUtil.K(offset, …)` offset and the leading length byte are inferred.
3. **0x810F / 0x8114 / 0x812A / 0x812B exact offsets** — Core assumes `[status][value]`; official parsers for these are in stubs.
4. **0x8122 (EQ-all) request payload** — `c.java:3332` sends empty, Core sends `{1,5}`; which does firmware accept/require?
5. **0x0132 multi-connect priority** — meaning of `[1]` vs `[2]`, and full response layout (Core's `ParseMultiPriority` is a guess).
6. **HELLO/REGISTER/token** — absent from 116.9.0 Java; confirm by capture whether `063C14` firmware requires anything before 0x0100 on SPP or GATT.
7. **`CustomEqFrequencies` for `063C14`** — profile lacks `customEqFrequency`; need 0x8122 capture or defaults from the official UI.
8. **Multi-frame behaviour on SPP** — whether the buds send multi-frame responses over RFCOMM for list/EQ payloads and what FSN/control bits they use in practice.
9. **GATT on Windows** — whether `063C14` exposes `0000079A` service over BLE for a non-Android central (bonding requirements, MTU), and whether Windows RFCOMM can open the `00001107` service UUID or only the standard SPP channel.
10. **RelatedDevice.type semantics** for 0x0408 and **deviceType bits** in multi-connect list (bits 3–5) — values are not enumerated in surviving code.
11. **Feature probe event IDs**: which event IDs map to which `0x0204`/`0x8202` payloads (battery=1? wear=2? ANC=3? multi-connect=6?) — hidden in `NotificationCommandManager.b`.
12. **Game-sound/ANC notification semantics**: whether ANC change events carry `CurrentNoiseModeInfo` type 1/2 or `NoiseReductionInfo` type 4; Core's `ParseNoiseChange` treats `kind==4` as realtime and other kinds as mode bitmap.
13. **`OnePlusProtocolService` / `BluetoothProvider` legacy path** — unclear if it is still reachable in UI; its `0x041B` payload is non-official.

---

## Sources

Primary files inspected (all local, read-only; line numbers are 1-based as of this reading):

**Decompiled HeyMelody 116.9.0 Java (`D:\WinMelody\sources\`)**
- `com/oplus/melody/btsdk/protocol/commands/c.java` — `PollCommandManager`: `A()` 63-69; `B()` 71-77; `C()` 79-85; `D()` 89-152; `E()` 154-168; `I()` 3289-3309; `c()` 3327-3334; `d()` 3336-3344; `e()` 3346-3353; `f()` 3355-3362; `g()` 3364-3370; `h()` 3372-3378; `i()` 3380-3395; `j()` 3397-3404; `k()` 3406-3413; `l()` 3415-3547; `p()` 3576-3583; `q()` 3585-3592; `r()` 3594-3600; `s()` 3602-3626; `t()` 3628-3651; `u()`-`z()` 3653-3706.
- `com/oplus/melody/btsdk/protocol/commands/b.java` — `NotificationCommandManager`: `a()` 48-56; `c()` 82-229; `d()` 231-245; stub `b()` 69-80.
- `com/oplus/melody/btsdk/protocol/commands/d.java` — `SetCommandManager.b()` 80-102.
- `com/oplus/melody/btsdk/manager/service/BluetoothService.java` — intent→command switch 85-892 (key cases 1011-1099, lines 147-890).
- `com/oplus/melody/btsdk/multidevice/HeadsetCoreService.java` — packet receive `a()` 165-223; message strings 499-1305; `j()`/`l()` stubs 1453-1476.
- `W5/C1512a.java` — `BtOperate`: `F()` 187-208; `L()` 292-319; `M()` 321-355; `N()` 357-378; `O()` 380-411; `P()` 413-475; `Q()` 477-498; `R()` 500-514; `S()` 516-530; `T()` 532-540; `U()` 542-580; `V()` 582-589; `W()` 591-642; `X()` 644-652; `Y()` 654-675; `Z()` 677-709; `a0()` 721-740; `b0()` 749-768; `o()` 1048-1055; `y()` 1151-1159.
- `u5/b.java` — `TLVDataProcessor`: `sendWrapData` 163-343; `handleFrame` 358-394; `c()` 413-462.
- `u5/a.java` — `MessageTransceiver.a()` 90-113; `b()` 115-129.
- `v5/a.java` — `OPOv1Wrapper`: `d()` 60-90; `e()` 120-211.
- `v5/d.java` — HexUtil byte helpers `h()` 74-83, `f()` 56-63.
- `l5/a.java` — `DeviceConnectionImpl.c()` 123-158.
- `E5/a.java` — `Packet` 11-81; `E5/b.java` — `PacketFactory.a()` 26-45, synthetic response `b()` 22-24.
- `A5/a.java` — `PacketTimeoutProcessor` 45-89; `A5/b.java` — `ProtocolManager.c()` 35-44.
- `N5/h.java` — `GattDevice` UUIDs 46-52, init 80-104, send 212-232.
- `N5/f.java` — `GattConnection` connectGatt transport 434, notify 550-571, retry 531-547.
- `N5/j.java` — `GattWriteCommand` 21-46.
- `P5/b.java` — `BaseBRDevice` RFCOMM UUID 29.
- `P5/a.java` — `BaseBRConnection.b()` RFCOMM connect 152-185.
- `q5/c.java` — `DeviceInteractionImpl` routing 116-154, device factory 310-326.
- `q5/C1354a.java` — `Protocol` capability table 15, GATT/SPP sets 24/34.
- `D5/a.java` — `MultiSppCmdHelper` 39-146.
- `l5/a.java` as above; `O5/b.java` (BRClientDevice) 55-430; `P5/c.java` BluetoothConstant flags.
- `androidx/media3/session/j1.java` — `CommandUtil`: `C()` 93-249, `D()` 251-262, `E()` 264-281, `F()` 283-302, `G()` 304-322, `H()` 324-421, `I()` 423-441, `J()` 443-449, `K()` 457-545, `U()` 615-617.
- `com/oplus/melody/btsdk/api/data/CurrentNoiseModeInfo.java` 31-58, 83-115; `IntelligentNoiseModeInfo.java` 27-49; `NoiseReductionInfo.java` 27-35, 46-66; `EqInfo.java` 74-84; `EqualizerModeInfo.java` 24-26; `BatteryInfo.java` 74-88, 106-111; `StatusInfo.java` 86-93; `FeatureSwitchInfo.java` 25-28; `VersionInfo.java` 40-60, 102-124; `GameSoundInfo.java`; `RelatedDeviceInfo.java`; `RelatedDevice.java`; `MultiConnectInformationElement.java`; `DeviceInfo.java` (fields).
- `com/oplus/melody/common/util/J.java` — `e()` 131-139; `f()` 141-153; `h()` 159-161; `r()` 250-270.
- `com/oplus/melody/model/repository/earphone/I.java` — `A0()` 368-380; `B0()` 393-401; `c0()` etc.; `D0()` 420-428; `G0()` 471-477; `d0()` 1196-1214; `k0()` 1860-1876; `l0()` 1896-1902; `m0()` 1918-1924; `n0()` 1948-1954; `o0()` 1977-1995; `q1()` 2030-2032; `s0()` 2079-2085; `x0()` 2196-2202; `z0()` 2225-2227.
- `com/oplus/melody/model/repository/earphone/NoiseReductionInfoDTO.java` 93-123; `C0844f.java` 34, 72; `C0845g.java` 29-84; `C0853o.java` 61-91; `r.java` (intent suppliers).
- `com/oplus/melody/model/repository/multidevicesconnect/a.java` 92-118; `MultiConnectStateDTO.java` 19-40.
- `com/oplus/melody/model/repository/hearingenhance/*`, `C5/a.java` (hearing packet helper) — not exhaustively read.
- `com/oplus/melody/ui/component/detail/noisereduction/NoiseReductionItem.java` 210-233, 283-389; `H8/C1027g.java` 17-77; `H8/C1024d.java` 90-162; `H8/C1023c.java` 55-63; `H8/C1029i.java` 67-83; `H8/C1031k.java` 46-87; `H8/C1030j.java` 61-66; `com/oplus/melody/mydevices/devicecard/noisereduction/NoiseReductionCommand.java` 41-108.
- `com/oplus/melody/ui/component/detail/gamemode/a.java` 143-173, 595-639; `com/oplus/melody/ui/component/detail/spatialaudio/HeadSetSpatialAudioVM.java` 34-63; `HeadSetSpatialAudioVMV2.java` 30-47; `S8/i.java` 565-595; `SpatialAudioItem.java` (summary strings); `l6/h.java` 55-140; `G9/k.java` 29-56.
- `W4/c.java` 165-222; `W4/b.java` 47-75; `C6/g.java` 40-66; `t7/l.java` 54-125; `J7/v.java` 60-98; `J7/p.java` 854-856; `gamemode` mutex strings (`strings.xml:941-942, 1787-1790`).
- `R8/k.java` 230-237; `R8/c.java` 27; `G5/e.java` 125-165 (upgrade constants).
- `com/heytap/headset/R.java` (string IDs) and `resources/res/values/strings.xml` lines 528, 787, 800, 820, 941-942, 1275-1289, 1688-1693, 1787-1790, 1846-1848.
- `resources/AndroidManifest.xml` line 1 (`package="com.heytap.headset"`); `resources/lib` listing (only `libvfxmodelviewer-jni.so`, `libglide-webp.so`).

**Ported backend / profile data (`D:\WinMelody\`)**
- `Core/Services/OppoProtocol.cs` 13-16, 19-123, 172-188, 190-198, 200-227, 229-270, 272-310, 312-364, 366-455, 457-550.
- `Core/Services/OppoProtocol.Anc.cs` 7-104; `OppoProtocol.Features.cs` 5-42; `OppoProtocol.MultiDevice.cs` 10-76.
- `Core/Services/PodManager.cs` 47-71, 89-186, 208-350, 352-648, 650-731; `PodManager.Parsing.cs` 37-83, 97-119, 130-243, 245-269, 277-382, 384-485, 487-618.
- `Core/Services/IPodManager.cs` 12-57; `Core/Services/OnePlusProtocolService.cs` 44-112; `IOnePlusProtocolService.cs` 6-34.
- `Core/Models/DeviceCapabilities.cs` 21-145; `Core/Models/DeviceProfileLoader.cs` 103-155, 190-338, 340-358, 360-383, 385-477.
- `Core/Protocol/IFrameCodec.cs`, `PodFrame.cs`, `SppFrameCodec.cs` 9-71, `GattFrameCodec.cs` 9-55.
- `Core/Transport/IPodTransport.cs`, `TransportFactory.cs` 17-50, `PacketDispatcher.cs` 12-263, `Windows/WindowsGattTransport.cs` 16-171, 208-249, `Windows/WindowsRfcommStreamTransport.cs` 119-169, 353-456, `Windows/SppTransport.cs` 71-156, `Windows/WindowsConnectionTransport.cs` 56-110.
- `Data/DeviceModels.json` 4022 (`whiteList`), 11800-11872 (OnePlus Buds 3, id `063C14` at 11867), 15058 (`versionCode: 16007000`); `Data/EqModeNames.en.json` 4-46.
- `OppoPodsManager-main/README.md` 31-63 (parity feature list), 75-101 (UI description), 131-149 (FAQ: live sync, game-sound/spatial mutex).
- `README.md` (root) 23-64, 82-111, 117-153, 223 (community OPOv1 notes: HELLO/REGISTER token, `0000079A` service claim, SPP framing).

**Secondary note (not used as protocol evidence):** `heymelody_images/HEYMELODY_WINDOWS_APP_INTEGRATION_GUIDE.md` and `heymelody_images/melody_ui_img_capsule.png/webp` are artwork integration material only.

No external URLs were fetched for this report.
