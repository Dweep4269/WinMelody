# WinMelody catalog tools

`Data/device-catalog.json` is WinMelody's own normalised device catalog: **114 models**
(57 OPPO, 31 OnePlus, 26 realme), **41 EQ mode labels** (modeType 1–41 plus overrides),
and provenance metadata. It was derived from the official `com.oplus.melody` 16.9.0
embedded whitelist and EQ label resources; it is not a verbatim copy of any upstream file.

## Files

| Path | Purpose |
| --- | --- |
| `tools/build_device_catalog.py` | Reproducible generator: local decrypted whitelist + local apktool decode → normalised `Data/device-catalog.json`. Python 3.9+ standard library only. |
| `tools/catalog-check/` | Offline .NET check harness (no test packages): validates the committed catalog, its loading through `DeviceProfileLoader` for all 114 models, and synthetic loader semantic vectors. |
| `Data/device-catalog.json` | Committed normalised catalog, embedded as `BudsTrayApp.Data.device-catalog.json`. |

## Regenerating the catalog (local primary sources only)

The generator needs two local inputs that are **never committed** (keep them under
`%TEMP%` or another local folder; APK/APKM files and decoded trees are ignored by git):

1. `melody-16.9.0-whitelist.json` — the decrypted whitelist payload from
   `com.oplus.melody` 16.9.0 (`versionCode 16009000`). It lives in the base APK as
   `res/raw/melody_app_whitelist.json` (resource id `0x7f100004`): 12-byte IV prefix,
   AES-256-GCM with key = SHA-256 of the APK signing certificate DER
   (`b0a9bbfc05ee…`), then GZIP inflate. The raw blob and the decrypted JSON stay local.
2. `melody-16.9.0-apktool/` — an `apktool d` decode of that same `base.apk`. The generator
   reads `res/values/public.xml`, `res/values/strings.xml` and the
   `DisplayContentUtils.java` smali file (`d(Context, int, String)`) to extract the
   16.9.0 EQ label table and its model/equalizer overrides.

```powershell
# from the repository root; replace the two paths with your local files
python tools\build_device_catalog.py `
  --whitelist "$env:TEMP\melody-16.9.0-whitelist.json" `
  --apktool-dir "$env:TEMP\melody-16.9.0-apktool" `
  --generated-on 2026-12-20

# verify the committed Data/device-catalog.json matches the generator output
python tools\build_device_catalog.py `
  --whitelist "$env:TEMP\melody-16.9.0-whitelist.json" `
  --apktool-dir "$env:TEMP\melody-16.9.0-apktool" `
  --generated-on 2026-12-20 --check
```

Defaults for the verified 16.9.0 build live in the script (`--source-version-name 16.9.0`,
`--source-version-code 16009000`, `--source-build-commit 55ee1af`, `--source-build-date 260723`,
`--cert-sha256-prefix b0a9bbfc05ee`, `--generated-on` defaults to today). The generator
refuses inputs whose `//from` marker is not `melody_app_export`, whose shape is not
114 models with brand counts 57/31/26, or whose EQ table does not cover modeTypes 1–41.

## Schema (`Data/device-catalog.json`)

- `schema`: `winmelody.device-catalog`; `schemaVersion`: `1`.
- `provenance`: source app/version/versionCode/build commit/date, whitelist format,
  signing-cert SHA-256 prefix, source whitelist SHA-256, generated date, generator path, note.
- `summary`: total models, brand counts, EQ label count.
- `eqLabels`: `default` (`Default`), `modeTypeCount` (41), `byModeType` (1–41 → English label),
  `overrides` (`oppoEncoR` modes 1–4, `oppoEncoAir2` modes 1–3, `equalizerVersion2` modes 1–3).
- `models[]`: `productId`, `name`, `brand` (`OPPO`/`OnePlus`/`realme`), `deviceType`,
  `supportSpp`, `sppServiceUuid`, `rssi` (`first`/`second`/`leftOffset`/`rightOffset`/`flattenOffset`),
  `versions` (`minApp`, optional `pods`/`opsPods`/`heyMelody`), optional `defaultColor`,
  `protocolType`, `supportRlmDeviceFunction`, `bleDelayReport`, `aliases`;
  `capabilities` (scalar feature flags and small lists/dicts, stable vocabulary);
  `touchControls` (`media`/`call`/`music`/`lists`); `noiseControlModes` (with `subModes`);
  `equalizerPresets` (source order: `standard`, `compat`, `byColor`, `byVersion`, each with
  `protocolIndex`, `modeType`, resolved `label`, `kind` and optional firm/app version metadata);
  `gameSound` (`types` + `mutexes`); `multiConnect.functions` (`type` + version metadata).

`DeviceProfileLoader` reads this file from the embedded resource
`BudsTrayApp.Data.device-catalog.json` and fills the same `DeviceCapabilities` fields as
before; it also exposes `Brand` and `SppServiceUuid`.

## EQ label localisation

The catalog carries the 16.9.0 **default English** labels only. Per-model overrides from
`DisplayContentUtils.d` are resolved into each model's `equalizerPresets` at generation
time. No Chinese/German/Russian label tables are bundled; `DeviceProfileLoader.LocalizedEqName`
returns the English label as the fallback. A future localisation can be added as a separate
WinMelody-authored translation layer without reintroducing the retired GPL-derived files.

## Checks

```powershell
dotnet build
dotnet run --project tools\catalog-check\CatalogCheck.csproj
```

The check harness validates provenance/schema, counts (114 models; 57 OPPO / 31 OnePlus /
26 realme; 41 EQ labels), the 25 dropped Data-only IDs, `defaultColor` IDs, all 114 models
loading through `DeviceProfileLoader` with capability parity (including touch controls,
key-function gating, game-sound mutex flags and EQ fallback), the full OnePlus Buds 3
(`063C14`) ANC/EQ/spatial/touch profile, EQ override models (`063010`, `063410`, `06F010`,
`06E010`), added models (`067852`, `06F450`), and the absence of legacy `Data/*.json`
references and embedded resources.

`tools/catalog-check/SemanticVectors.cs` adds synthetic catalog inputs (no proprietary data
or captures) parsed through the internal `DeviceCatalog` seam for ANC index mapping, EQ
preset mapping, app-version/colour merge filtering and order, game sound/mutual-exclusion
flags, touch/key definitions, default-colour fallback, and lookup/fallback behaviour.

`tools/catalog-check/ProtocolVectors.cs` and `ScriptedPodTransport.cs` add offline ticket 07
stage 2 vectors for the shared OPOv1 0xAA link codec (varint lengths, control/FSN multi-frame
split/reassembly, MTU fragments, coalesced/byte-fragmented streams, malformed/oversized
resynchronisation, TLV endianness and response bit) and the transaction dispatcher (FIFO
serialization, sequence matching, retries, timeout status `0x06`, stale responses, disconnect
and reconnect cleanup, handler exception isolation) using a WinMelody-authored in-memory fake
`IPodTransport`. All frames are synthetic and constructed from the documented layouts; no
captures, decompiled bytes, logs, sockets or Bluetooth APIs are used.
