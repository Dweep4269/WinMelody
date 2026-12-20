# HeyMelody Windows App Integration Guide: Earbud Asset & Device Management

This document serves as the complete technical specification for AI agents and software engineers building a custom Windows application to manage **OPPO & OnePlus Bluetooth Earbuds** (using assets and reverse-engineered protocols from **HeyMelody v116.9.0**).

---

## 1. System Overview

HeyMelody manages device settings, firmware updates, and UI assets dynamically. Rather than embedding static images for every earbud model and color inside the client application, the app uses a **Product ID (PID)** and **Color ID** to query HeyTap/OPPO CDN servers and download high-resolution UI image packages, WebP animations, MP4 pairing videos, and Lottie gesture animations.

---

## 2. Product ID (PID) & Color Identification Specification

### 2.1 24-Bit Model ID Structure
When an earbud connects over **Bluetooth LE (Advertising)** or **Bluetooth SPP / RFCOMM**, the earbud firmware reports a 24-bit (3-byte) Model ID integer.

* **Format**: `[Brand/Generation Prefix (1 byte)][Model Code (1 byte)][Color Variant Code (1 byte)]`
* **Example (OnePlus Buds 3 in Metallic Blue)**:
  * Hexadecimal: `0x063C14`
  * Byte 0 (`0x06`): Brand/Generation prefix (recent 2023-2024 OnePlus/OPPO models).
  * Byte 1 (`0x3C`): Device Model Code (**OnePlus Buds 3**).
  * Byte 2 (`0x14` = 20): Hardware Color Variant Code (maps to catalog Color ID `3` / Metallic Blue).

### 2.2 String Formatting (`toProductId`)
The 24-bit Model ID integer is formatted into a 6-character uppercase hexadecimal string:
```csharp
// C# Equivalent of HeyMelody smali/D1/f.smali -> toProductId(int modelId)
public static string FormatProductId(int modelId) {
    byte b0 = (byte)((modelId >> 16) & 0xFF);
    byte b1 = (byte)((modelId >> 8) & 0xFF);
    byte b2 = (byte)(modelId & 0xFF);
    return $"{b0:X2}{b1:X2}{b2:X2}"; // Yields "063C14"
}
```

### 2.3 Color ID Extraction & Fallback Strategy
1. **Bluetooth SPP Payload**: Upon connection, the earbud returns a `DeviceInfo` status payload containing `mColorId` (`deviceInfo.getColorId()`).
2. **Device Catalog Mapping (`Data/device-catalog.json`)**:
   * WinMelody's normalised catalog (derived from the official `com.oplus.melody` 16.9.0 metadata; see `tools/README.md`) lists 114 models under `models[]` with `productId` (PID), `name` (e.g. `"OnePlus Buds 3"`), `brand` (`"OnePlus"`) and an optional `defaultColor` fallback (present on 9 models; `063C14` has none, so an unknown colour stays `-1` until the earbud reports it).
3. **Color Mapping Matrix for OnePlus Buds 3 (`063C14`)**:
   * `color: "3"` $\rightarrow$ **Metallic Blue** (User's model)
   * `color: "2"` $\rightarrow$ **Splendid Silver**
   * `color: "4"` $\rightarrow$ **Space Gray / Black**

---

## 3. Asset Package & File Catalog Specification

When requested via the API, HeyMelody returns two primary `.zip` asset packages per earbud model/color:

### 3.1 Control Package (`control_<pid>_<color>`)
Extracted location: `heymelody_assets/control_063C14_3/`

| File Path | Description | Recommended Usage in Windows App |
| :--- | :--- | :--- |
| `res/image/img_detail.png` | Open charging case + earbuds (High Res) | **Hero Asset** for main dashboard view |
| `res/image/img_capsule.png` | Both earbuds (No case, transparent PNG) | Header / Compact bar view |
| `res/image/img_box.png` | Open case with earbuds inside | Secondary overview image |
| `res/image/img_left.png` | Left earbud transparent PNG | Left earbud battery/status widget |
| `res/image/img_right.png` | Right earbud transparent PNG | Right earbud battery/status widget |
| `res/video/capsule.webp` | 360° spinning earbuds animation (WebP) | Interactive preview / hover animation |
| `res/raw/*.json` | Lottie gesture JSON animations | Interactive touch control settings (Double tap, slide up, long press) |

### 3.2 Connection Popup Package (`popup_<pid>_<color>`)
Extracted location: `heymelody_assets/popup_063C14_3/`

| File Path | Description | Recommended Usage in Windows App |
| :--- | :--- | :--- |
| `res/image/connected_box.png` | Closed charging case transparent PNG | Case battery status widget |
| `res/image/connected_buds.png` | Both earbuds out of case PNG | Active playback widget |
| `res/image/disconnected.png` | Disconnected state / open case | Disconnected status UI banner |
| `res/video/boot.mp4` | Pairing & hardware intro MP4 video | "How to Pair" onboarding modal |

---

## 4. Server API Specification & HMAC Authentication

### 4.1 Request Details
* **Base Domain**: `https://iot-earbuds-in.allawnos.com/` (Regions: `in`, `eu`, `us`, `sg`)
* **Control Endpoint**: `POST /v1/earphone/resource/control`
* **Popup Endpoint**: `POST /v1/earphone/resource/popup`

### 4.2 Mandatory HTTP Headers
```http
platform: android
channel: 1
versionCode: 116009000
appid: earphone
ts: <13_DIGIT_EPOCH_TIMESTAMP_MS>
nonce: <UUID_V4_STRING>
sv: v1
Content-Type: application/json
sign: <40_CHAR_LOWERCASE_HEX_HMAC>
User-Agent: okhttp/4.11.0
```

### 4.3 Request Payload (JSON)
```json
{
  "platform": "android",
  "channel": "1",
  "versionCode": "116009000",
  "productId": "063C14",
  "language": "en",
  "color": "3"
}
```
*Note: `versionCode` MUST be sent as integer string `"116009000"`, NOT dot version `"116.9.0"`.*

### 4.4 HMAC-SHA1 Signature Computation Algorithm
Secret Key (Base64 decoded from `JiolZWFycGhvbmUtT1A5VTM1NDQqKiUk`): **`&*%earphone-OP9U3544**%$`**

1. Format compact JSON payload with zero extra spaces: `{"platform":"android","channel":"1","versionCode":"116009000","productId":"063C14","language":"en","color":"3"}`.
2. Compute `HMAC-SHA1(SecretKey, CompactJSONBytes)`.
3. Hex-encode output bytes to lowercase hex string.

### 4.5 API Response Schema (HTTP 200)
```json
{
  "code": 0,
  "data": {
    "cartoonUrl": "https://iot-earbuds-in.heytapimg.com/earbuds-in/test-report-20241120112434379-063C14-3-control.zip",
    "productId": "063C14",
    "sha256": "38c557ac9cea8338856a50fca8d9851832281b68479b45f832c7bdea6e5f11af"
  },
  "msg": "成功"
}
```

---

## 5. Ready-to-Use Python Utility (`heymelody_downloader.py`)

A production-grade Python asset manager script is provided in the root workspace directory at `heymelody_downloader.py`. 

### 5.1 Python Script Usage
```python
from heymelody_downloader import HeyMelodyDownloader

# Initialize API downloader for India/Global region
downloader = HeyMelodyDownloader(region="in")

# Download BOTH control (images, webp, lottie) and popup (popup images, boot.mp4) packages
downloader.download_full_earbud_package(
    product_id="063C14", # OnePlus Buds 3
    color_id="3",        # Metallic Blue
    output_dir="heymelody_assets"
)
```

---

## 6. Implementation Strategy for Windows Application Agent

1. **Device Connection & Detection**:
   * Read Bluetooth LE Advertisements or SPP Manufacturer Data to get 24-bit Model ID integer.
   * Convert to Product ID hex string (e.g. `063C14`) and Color ID byte.
2. **Metadata Lookup**:
   * Parse local `Data/device-catalog.json` to get earbud name (`"OnePlus Buds 3"`), brand (`"OnePlus"`) and supported features/capabilities (`capabilities`, `noiseControlModes`, `equalizerPresets`, `touchControls`, `gameSound`, `multiConnect`).
3. **Asset Resolution Pipeline**:
   * Check local cache directory (`%APPDATA%/YourAppName/assets/<productId>_<color>/`).
   * If assets are missing, invoke `heymelody_downloader.py` or native C# API client to download and extract the ZIP assets.
4. **UI Rendering**:
   * Display `img_detail.png` for main earbud overview page.
   * Display `img_left.png` and `img_right.png` in battery widgets.
   * Render Lottie animations for touch control configuration.
   * Display `res/video/capsule.webp` as an interactive 360° product spinner.
