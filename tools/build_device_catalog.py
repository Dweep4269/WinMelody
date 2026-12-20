#!/usr/bin/env python3
"""Build WinMelody's normalised device catalog from local primary-source files.

Inputs (kept locally, never committed):
  --whitelist PATH     Decrypted com.oplus.melody 16.9.0 whitelist JSON
                       (the GZIP-inflated payload of res/raw/melody_app_whitelist.json).
  --apktool-dir PATH   apktool-decoded com.oplus.melody 16.9.0 base.apk directory
                       containing res/values/public.xml, res/values/strings.xml and
                       the DisplayContentUtils smali (EQ label table + overrides).

Output:
  Data/device-catalog.json (or --out PATH) — WinMelody's own normalised schema:
  schema/provenance/summary/eqLabels/models. The source whitelist is transformed
  (fields renamed and grouped, EQ labels resolved, brands canonicalised); it is not
  copied verbatim. Only this normalised output is committed.

Usage (from the repository root, with local primary-source files under %TEMP%):
  python tools/build_device_catalog.py \
      --whitelist %TEMP%/melody-16.9.0-whitelist.json \
      --apktool-dir %TEMP%/melody-16.9.0-apktool \
      --generated-on 2026-12-20

  python tools/build_device_catalog.py ... --check   # verify committed file matches

Python 3.9+ standard library only.
"""
from __future__ import annotations

import argparse
import datetime as _dt
import hashlib
import html
import json
import re
import sys
from pathlib import Path

SCHEMA_NAME = "winmelody.device-catalog"
SCHEMA_VERSION = 1

EXPECTED_TOTAL = 114
EXPECTED_BRANDS = {"OPPO": 57, "OnePlus": 31, "realme": 26}
EXPECTED_EQ_LABELS = 41
SOURCE_VERSION_CODE = 16009000

BRAND_MAP = {"oppo": "OPPO", "OnePlus": "OnePlus", "realme": "realme"}

STRUCTURED_FUNCTION_KEYS = {
    "control",
    "callControl",
    "musicControl",
    "controlList",
    "noiseReductionMode",
    "equalizerMode",
    "equalizerModeCompat",
    "equalizerModeByVersion",
    "equalizerModeByColor",
    "gameSoundList",
    "gameSoundMutexes",
    "multiConnectFunctions",
}

OPTIONAL_EQ_METADATA = (
    "minFirmVersion",
    "minAppVersion",
    "tag",
    "order",
    "summaryId",
    "colorId",
)

PROVENANCE_NOTE = (
    "WinMelody normalised device catalog derived from the official com.oplus.melody 16.9.0 "
    "embedded whitelist and DisplayContentUtils EQ label resources. Not a verbatim upstream "
    "file: fields are renamed and grouped, brands canonicalised and EQ labels resolved into "
    "each preset. EQ labels are the 16.9.0 default English strings; no translated label "
    "tables are bundled."
)


def _find_display_content_utils(apktool_dir: Path) -> Path:
    hits = []
    for smali_dir in sorted(apktool_dir.glob("smali*")):
        if not smali_dir.is_dir():
            continue
        for path in smali_dir.rglob("*.smali"):
            try:
                text = path.read_text(encoding="utf-8", errors="replace")
            except OSError:
                continue
            if '.source "DisplayContentUtils.java"' in text:
                hits.append(path)
    if len(hits) != 1:
        raise SystemExit(
            f"expected exactly one DisplayContentUtils smali in {apktool_dir}, found {len(hits)}"
        )
    return hits[0]


def _parse_string_resources(apktool_dir: Path) -> tuple[dict[int, str], dict[str, str]]:
    public = apktool_dir / "res" / "values" / "public.xml"
    strings = apktool_dir / "res" / "values" / "strings.xml"
    for p in (public, strings):
        if not p.is_file():
            raise SystemExit(f"missing resource file: {p}")
    id_to_name: dict[int, str] = {}
    for m in re.finditer(
        r'<public type="string" name="([^"]+)" id="(0x[0-9a-fA-F]+)"',
        public.read_text(encoding="utf-8"),
    ):
        id_to_name[int(m.group(2), 16)] = m.group(1)
    name_to_value: dict[str, str] = {}
    for m in re.finditer(
        r'<string name="([^"]+)"[^>]*>(.*?)</string>',
        strings.read_text(encoding="utf-8"),
        re.S,
    ):
        name_to_value.setdefault(m.group(1), html.unescape(m.group(2)))
    return id_to_name, name_to_value


def _parse_eq_label_table(smali_path: Path, id_to_name: dict[int, str], name_to_value: dict[str, str]):
    """Parse DisplayContentUtils.d(Context, int, String) -> default labels and alternates.

    Returns {mode_type: [label, alternate?, ...]} in the order the string resources are
    loaded by each packed-switch case.
    """
    text = smali_path.read_text(encoding="utf-8")
    method_start = text.index(
        ".method public static d(Landroid/content/Context;ILjava/lang/String;)Ljava/lang/String;"
    )
    method_end = text.index(".end method", method_start)
    lines = text[method_start:method_end].splitlines()

    switch_idx = None
    base = None
    for i, line in enumerate(lines):
        m = re.match(r"\s*\.packed-switch (0x[0-9a-fA-F]+)", line)
        if m:
            switch_idx = i
            base = int(m.group(1), 16)
    if switch_idx is None or base is None:
        raise SystemExit(f"no packed-switch found in DisplayContentUtils.d ({smali_path})")

    labels: list[str] = []
    for line in lines[switch_idx + 1 :]:
        s = line.strip()
        if s.startswith(".end packed-switch"):
            break
        if s.startswith(":pswitch_"):
            labels.append(s[1:])
    if not labels:
        raise SystemExit("DisplayContentUtils.d switch has no cases")

    label_pos: dict[str, int] = {}
    pre_consts: dict[str, int] = {}
    for i, line in enumerate(lines[:switch_idx]):
        s = line.strip()
        if s.startswith(":pswitch_") and s[1:] not in label_pos:
            label_pos[s[1:]] = i
        m = re.match(r"const(?:/4)?\s+(v\d+),\s*(0x7f[0-9a-fA-F]+)", s)
        if m:
            pre_consts[m.group(1)] = int(m.group(2), 16)

    case_labels: dict[int, list[str]] = {}
    for offset, label in enumerate(labels):
        mode_type = base + offset
        start = label_pos[label]
        end = switch_idx
        for j in range(start + 1, switch_idx):
            if lines[j].strip().startswith(":pswitch_"):
                end = j
                break
        block = lines[start:end]
        ids: list[int] = []
        for line in block:
            s = line.strip()
            m = re.match(r"const(?:/4)?\s+(?:p\d+|v\d+),\s*(0x7f[0-9a-fA-F]+)", s)
            if m:
                ids.append(int(m.group(1), 16))
            m = re.match(r"invoke-virtual \{p0, (v\d+)\}, Landroid/content/Context;->getString\(I\)", s)
            if m and m.group(1) in pre_consts:
                ids.append(pre_consts[m.group(1)])
        unique_ids: list[int] = []
        for rid in ids:
            if rid not in unique_ids:
                unique_ids.append(rid)
        values: list[str] = []
        for rid in unique_ids:
            name = id_to_name.get(rid)
            value = name_to_value.get(name) if name else None
            if not value:
                raise SystemExit(
                    f"unknown or empty string resource {hex(rid)} for modeType {mode_type}"
                )
            values.append(value)
        case_labels[mode_type] = values
    return case_labels


def _build_eq_labels(case_labels: dict[int, list[str]]) -> dict:
    by_mode = {str(mt): vals[0] for mt, vals in sorted(case_labels.items())}
    if sorted(int(k) for k in by_mode) != list(range(1, EXPECTED_EQ_LABELS + 1)):
        raise SystemExit(
            f"expected modeTypes 1..{EXPECTED_EQ_LABELS}, got {sorted(int(k) for k in by_mode)}"
        )

    # 16.9.0 DisplayContentUtils.d control flow (verified from the 16.9.0 smali):
    #   modeTypes 1-3: "OPPO Enco R", "OPPO Enco Air2", or function.equalizer == 2
    #                  select the second string resource;
    #   modeType 4:    "OPPO Enco R" selects the second string resource.
    alternates = {mt: vals[1] for mt, vals in case_labels.items() if len(vals) > 1}
    for mt in (1, 2, 3, 4):
        if mt not in alternates:
            raise SystemExit(f"expected an alternate EQ label for modeType {mt}")
    overrides = {
        "oppoEncoR": {str(mt): alternates[mt] for mt in (1, 2, 3, 4)},
        "oppoEncoAir2": {str(mt): alternates[mt] for mt in (1, 2, 3)},
        "equalizerVersion2": {str(mt): alternates[mt] for mt in (1, 2, 3)},
    }
    return {
        "default": "Default",
        "modeTypeCount": EXPECTED_EQ_LABELS,
        "byModeType": by_mode,
        "overrides": overrides,
    }


def _resolve_eq_label(model_name: str, eq_version, mode_type: int, eq_labels: dict) -> str:
    overrides = eq_labels["overrides"]
    if model_name == "OPPO Enco R":
        table = overrides["oppoEncoR"]
    elif model_name == "OPPO Enco Air2":
        table = overrides["oppoEncoAir2"]
    elif eq_version == 2:
        table = overrides["equalizerVersion2"]
    else:
        table = None
    if table and str(mode_type) in table:
        return table[str(mode_type)]
    return eq_labels["byModeType"].get(str(mode_type), f"Preset {mode_type}")


def _normalise_rssi(rssi: dict) -> dict:
    return {
        "first": rssi.get("firstRssi", 0),
        "second": rssi.get("secondRssi", 0),
        "leftOffset": rssi.get("leftOffset", 0),
        "rightOffset": rssi.get("rightOffset", 0),
        "flattenOffset": rssi.get("flattenOffset", 0),
    }


def _normalise_aliases(children: list) -> list:
    aliases = []
    for child in children:
        if not isinstance(child, dict):
            continue
        alias = {}
        if child.get("id"):
            alias["productId"] = child["id"]
        if child.get("name"):
            alias["name"] = child["name"]
        if alias:
            aliases.append(alias)
    return aliases


def _normalise_noise_modes(modes: list) -> list:
    normalised = []
    for mode in modes:
        if not isinstance(mode, dict):
            continue
        item = {
            "modeType": mode.get("modeType"),
            "protocolIndex": mode.get("protocolIndex"),
        }
        children = mode.get("childrenMode")
        if children:
            item["subModes"] = _normalise_noise_modes(children)
        normalised.append(item)
    return normalised


def _normalise_eq_presets(function: dict, model_name: str, eq_version, eq_labels: dict) -> list:
    presets = []
    for source_key, kind in (
        ("equalizerMode", "standard"),
        ("equalizerModeCompat", "compat"),
        ("equalizerModeByColor", "byColor"),
        ("equalizerModeByVersion", "byVersion"),
    ):
        modes = function.get(source_key)
        if not isinstance(modes, list):
            continue
        for mode in modes:
            if not isinstance(mode, dict):
                continue
            if "protocolIndex" not in mode or "modeType" not in mode:
                continue
            mode_type = int(mode["modeType"])
            preset = {
                "protocolIndex": int(mode["protocolIndex"]),
                "modeType": mode_type,
                "label": _resolve_eq_label(model_name, eq_version, mode_type, eq_labels),
                "kind": kind,
            }
            for meta in OPTIONAL_EQ_METADATA:
                if meta in mode and mode[meta] is not None:
                    preset[meta] = mode[meta]
            presets.append(preset)
    return presets


def _normalise_game_sound(function: dict) -> dict | None:
    block: dict = {}
    entries = function.get("gameSoundList")
    if isinstance(entries, list):
        types = []
        for entry in entries:
            if not isinstance(entry, dict) or "type" not in entry:
                continue
            item = {"type": int(entry["type"])}
            packages = entry.get("packageNameList")
            if packages:
                item["packages"] = list(packages)
            types.append(item)
        if types:
            block["types"] = types
    mutexes = function.get("gameSoundMutexes")
    if isinstance(mutexes, list) and mutexes:
        block["mutexes"] = [int(x) for x in mutexes]
    return block or None


def _normalise_multi_connect(function: dict) -> dict | None:
    functions = function.get("multiConnectFunctions")
    if not isinstance(functions, list) or not functions:
        return None
    out = []
    for entry in functions:
        if not isinstance(entry, dict) or "functionType" not in entry:
            continue
        item = {"type": entry["functionType"]}
        for key in ("minFirmVersion", "minAppVersion"):
            if key in entry and entry[key] is not None:
                item[key] = entry[key]
        out.append(item)
    return {"functions": out} if out else None


def _normalise_touch(function: dict) -> dict | None:
    touch: dict = {}
    for source_key, target_key in (
        ("control", "media"),
        ("callControl", "call"),
        ("musicControl", "music"),
        ("controlList", "lists"),
    ):
        value = function.get(source_key)
        if isinstance(value, list) and value:
            touch[target_key] = value
    return touch or None


def _normalise_model(src: dict, eq_labels: dict) -> dict:
    product_id = src["id"]
    if not re.fullmatch(r"[0-9A-F]{6}", product_id):
        raise SystemExit(f"unexpected product id format: {product_id!r}")
    brand_src = src.get("brand")
    if brand_src not in BRAND_MAP:
        raise SystemExit(f"unknown brand {brand_src!r} for {product_id}")
    function = src.get("function") or {}
    if not isinstance(function, dict):
        raise SystemExit(f"function block missing for {product_id}")
    eq_version = function.get("equalizer")
    model: dict = {
        "productId": product_id,
        "name": src["name"],
        "brand": BRAND_MAP[brand_src],
        "deviceType": src.get("type", ""),
        "supportSpp": bool(src.get("supportSpp", False)),
    }
    if src.get("uuid"):
        model["sppServiceUuid"] = src["uuid"]
    if isinstance(src.get("rssi"), dict):
        model["rssi"] = _normalise_rssi(src["rssi"])

    versions: dict = {"minApp": src.get("minVersion", 0)}
    if "podsVersion" in src:
        versions["pods"] = src["podsVersion"]
    if "opsPodsVersion" in src:
        versions["opsPods"] = src["opsPodsVersion"]
    if "heyMelodyVersion" in src:
        versions["heyMelody"] = src["heyMelodyVersion"]
    model["versions"] = versions

    for key in ("defaultColor", "protocolType", "supportRlmDeviceFunction"):
        if key in src and src[key] is not None:
            model[key] = src[key]
    if isinstance(src.get("btDelayReport"), dict) and src["btDelayReport"]:
        model["bleDelayReport"] = src["btDelayReport"]
    if isinstance(src.get("children"), list) and src["children"]:
        aliases = _normalise_aliases(src["children"])
        if aliases:
            model["aliases"] = aliases

    capabilities = {
        key: function[key]
        for key in sorted(function)
        if key not in STRUCTURED_FUNCTION_KEYS
    }
    if capabilities:
        model["capabilities"] = capabilities

    touch = _normalise_touch(function)
    if touch:
        model["touchControls"] = touch
    if isinstance(function.get("noiseReductionMode"), list) and function["noiseReductionMode"]:
        model["noiseControlModes"] = _normalise_noise_modes(function["noiseReductionMode"])
    presets = _normalise_eq_presets(function, src["name"], eq_version, eq_labels)
    if presets:
        model["equalizerPresets"] = presets
    game_sound = _normalise_game_sound(function)
    if game_sound:
        model["gameSound"] = game_sound
    multi_connect = _normalise_multi_connect(function)
    if multi_connect:
        model["multiConnect"] = multi_connect
    return model


def build_catalog(whitelist_path: Path, apktool_dir: Path, *, generated_on: str,
                  source_version_name: str, source_version_code: int,
                  source_build_commit: str, source_build_date: str,
                  cert_sha256_prefix: str) -> dict:
    raw_bytes = whitelist_path.read_bytes()
    whitelist = json.loads(raw_bytes.decode("utf-8"))
    marker = whitelist.get("//from")
    if marker != "melody_app_export":
        raise SystemExit(f"unexpected whitelist marker: {marker!r}")
    entries = whitelist.get("whiteList")
    if not isinstance(entries, list):
        raise SystemExit("whitelist has no whiteList array")

    smali = _find_display_content_utils(apktool_dir)
    id_to_name, name_to_value = _parse_string_resources(apktool_dir)
    case_labels = _parse_eq_label_table(smali, id_to_name, name_to_value)
    eq_labels = _build_eq_labels(case_labels)
    if source_version_code != SOURCE_VERSION_CODE:
        raise SystemExit(
            f"this generator is calibrated for versionCode {SOURCE_VERSION_CODE}, "
            f"got {source_version_code}"
        )

    models = [_normalise_model(entry, eq_labels) for entry in entries]
    ids = [m["productId"] for m in models]
    if len(ids) != len(set(ids)):
        raise SystemExit("duplicate productId in whitelist")
    brand_counts = {b: sum(1 for m in models if m["brand"] == b) for b in EXPECTED_BRANDS}
    if len(models) != EXPECTED_TOTAL or brand_counts != EXPECTED_BRANDS:
        raise SystemExit(
            f"unexpected catalog shape: {len(models)} models, brands {brand_counts}; "
            f"expected {EXPECTED_TOTAL} models, brands {EXPECTED_BRANDS}"
        )
    if "063C14" not in ids:
        raise SystemExit("reference model 063C14 missing from source whitelist")

    return {
        "schema": SCHEMA_NAME,
        "schemaVersion": SCHEMA_VERSION,
        "provenance": {
            "sourceApplication": "com.oplus.melody",
            "sourceVersionName": source_version_name,
            "sourceVersionCode": source_version_code,
            "sourceBuildCommit": source_build_commit,
            "sourceBuildDate": source_build_date,
            "sourceWhitelistFormat": marker,
            "sourceSigningCertSha256Prefix": cert_sha256_prefix,
            "sourceWhitelistSha256": hashlib.sha256(raw_bytes).hexdigest(),
            "generatedOn": generated_on,
            "generator": "tools/build_device_catalog.py",
            "note": PROVENANCE_NOTE,
        },
        "summary": {
            "totalModels": len(models),
            "brands": brand_counts,
            "eqLabelCount": EXPECTED_EQ_LABELS,
        },
        "eqLabels": eq_labels,
        "models": models,
    }


def main(argv: list[str] | None = None) -> int:
    repo_root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--whitelist", required=True, type=Path,
                        help="local decrypted com.oplus.melody 16.9.0 whitelist JSON (never committed)")
    parser.add_argument("--apktool-dir", required=True, type=Path,
                        help="local apktool decode of com.oplus.melody 16.9.0 base.apk (never committed)")
    parser.add_argument("--out", type=Path, default=repo_root / "Data" / "device-catalog.json",
                        help="output path (default: Data/device-catalog.json)")
    parser.add_argument("--generated-on", default=_dt.date.today().isoformat(),
                        help="provenance generatedOn date (YYYY-MM-DD; default: today)")
    parser.add_argument("--source-version-name", default="16.9.0")
    parser.add_argument("--source-version-code", type=int, default=SOURCE_VERSION_CODE)
    parser.add_argument("--source-build-commit", default="55ee1af")
    parser.add_argument("--source-build-date", default="260723")
    parser.add_argument("--cert-sha256-prefix", default="b0a9bbfc05ee")
    parser.add_argument("--check", action="store_true",
                        help="fail unless --out already equals the generated catalog")
    args = parser.parse_args(argv)

    catalog = build_catalog(
        args.whitelist,
        args.apktool_dir,
        generated_on=args.generated_on,
        source_version_name=args.source_version_name,
        source_version_code=args.source_version_code,
        source_build_commit=args.source_build_commit,
        source_build_date=args.source_build_date,
        cert_sha256_prefix=args.cert_sha256_prefix,
    )
    text = json.dumps(catalog, ensure_ascii=False, indent=2) + "\n"
    out: Path = args.out
    if args.check:
        if not out.is_file():
            print(f"FAIL: {out} does not exist", file=sys.stderr)
            return 1
        if out.read_text(encoding="utf-8") != text:
            print(f"FAIL: {out} is out of date; rerun the generator", file=sys.stderr)
            return 1
        print(f"OK: {out} matches the generated catalog")
        return 0
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(text, encoding="utf-8", newline="\n")
    summary = catalog["summary"]
    print(
        f"wrote {out}: {summary['totalModels']} models "
        f"({', '.join(f'{k} {v}' for k, v in summary['brands'].items())}), "
        f"{summary['eqLabelCount']} EQ labels"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
