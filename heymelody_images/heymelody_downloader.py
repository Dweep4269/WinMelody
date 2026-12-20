import hmac
import hashlib
import json
import time
import uuid
import sys
import os
import zipfile
import requests

sys.stdout.reconfigure(encoding='utf-8')

class HeyMelodyDownloader:
    """
    HeyMelody Resource API Downloader & Asset Extractor
    Reverse-Engineered for OPPO & OnePlus Earbuds (HeyMelody v116.9.0)
    """

    SECRET_KEY = "&*%earphone-OP9U3544**%$"  # Base64 decoded key from GlobalUrlImpl.kt
    APP_VERSION_CODE = "116009000"
    APP_VERSION_NAME = "116.9.0"

    def __init__(self, region="in"):
        """
        Initialize downloader with target server region.
        Regions: 'in' (India), 'eu' (Europe), 'us' (USA), 'sg' (Singapore/Global)
        """
        self.region = region.lower()
        self.base_url = f"https://iot-earbuds-{self.region}.allawnos.com/"

    def _generate_signed_headers(self, json_body_bytes):
        """
        Generates mandatory HTTP headers with HMAC-SHA1 signature.
        """
        ts = str(int(time.time() * 1000))
        nonce = str(uuid.uuid4())

        headers = {
            "platform": "android",
            "channel": "1",
            "versionCode": self.APP_VERSION_CODE,
            "appid": "earphone",
            "ts": ts,
            "nonce": nonce,
            "sv": "v1",
            "Content-Type": "application/json",
            "User-Agent": "okhttp/4.11.0"
        }

        # HMAC-SHA1 over the raw JSON request body bytes
        mac = hmac.new(self.SECRET_KEY.encode('utf-8'), json_body_bytes, hashlib.sha1)
        headers["sign"] = mac.hexdigest()
        return headers

    def get_resource_metadata(self, product_id, color_id="3", resource_type="control", module_id=None):
        """
        Fetch resource metadata (download URL & SHA256 checksum) from API.
        - resource_type: 'control', 'popup', or 'fetch'
        """
        if resource_type not in ["control", "popup", "fetch"]:
            raise ValueError(f"Invalid resource_type: {resource_type}. Must be 'control', 'popup', or 'fetch'.")

        endpoint = f"v1/earphone/resource/{resource_type}"
        url = self.base_url + endpoint

        body = {
            "platform": "android",
            "channel": "1",
            "versionCode": self.APP_VERSION_CODE,
            "productId": product_id,
            "language": "en",
            "color": str(color_id)
        }
        if resource_type == "fetch" and module_id:
            body["moduleId"] = str(module_id)

        json_body_str = json.dumps(body, separators=(',', ':'))
        json_body_bytes = json_body_str.encode('utf-8')
        headers = self._generate_signed_headers(json_body_bytes)

        resp = requests.post(url, data=json_body_bytes, headers=headers, timeout=15)
        resp.raise_for_status()
        res_data = resp.json()

        if res_data.get("code") != 0 or "data" not in res_data:
            msg = res_data.get("msg", "Unknown error")
            raise RuntimeError(f"API Error ({res_data.get('code')}): {msg}")

        data = res_data["data"]
        download_url = data.get("cartoonUrl") or data.get("url") or data.get("resourceUrl")
        sha256 = data.get("sha256")
        return {
            "product_id": product_id,
            "color_id": str(color_id),
            "resource_type": resource_type,
            "download_url": download_url,
            "sha256": sha256
        }

    def download_and_extract(self, product_id, color_id="3", resource_type="control", module_id=None, output_dir="earbud_assets"):
        """
        Downloads the resource zip package, verifies SHA-256, and extracts all images/videos.
        """
        meta = self.get_resource_metadata(product_id, color_id, resource_type, module_id)
        download_url = meta["download_url"]
        expected_sha256 = meta["sha256"]

        folder_name = f"{resource_type}_{product_id}_{color_id}"
        if module_id:
            folder_name = f"fetch{module_id}_{product_id}_{color_id}"

        target_dir = os.path.join(output_dir, folder_name)
        zip_path = os.path.join(output_dir, f"{folder_name}.zip")

        os.makedirs(output_dir, exist_ok=True)

        print(f"[+] Downloading {folder_name} from {download_url}...")
        r = requests.get(download_url, stream=True)
        r.raise_for_status()
        with open(zip_path, "wb") as f:
            for chunk in r.iter_content(chunk_size=8192):
                f.write(chunk)

        # Verify SHA-256
        hasher = hashlib.sha256()
        with open(zip_path, "rb") as f:
            while chunk := f.read(8192):
                hasher.update(chunk)
        actual_sha256 = hasher.hexdigest()

        if actual_sha256.lower() != expected_sha256.lower():
            os.remove(zip_path)
            raise ValueError(f"SHA-256 Checksum failed! Expected: {expected_sha256}, Got: {actual_sha256}")

        print(f"[+] SHA-256 Verified! Extracting assets to '{target_dir}'...")
        os.makedirs(target_dir, exist_ok=True)
        with zipfile.ZipFile(zip_path, 'r') as zip_ref:
            zip_ref.extractall(target_dir)

        os.remove(zip_path)
        print(f"[SUCCESS] Assets extracted successfully to '{target_dir}'")
        return target_dir

    def download_full_earbud_package(self, product_id, color_id="3", output_dir="earbud_assets"):
        """
        Downloads BOTH 'control' (UI images/spinning webp) and 'popup' (connection popup PNGs & boot.mp4 video).
        """
        print(f"\n==================================================")
        print(f"Downloading Full Asset Package for PID {product_id} (Color {color_id})")
        print(f"==================================================")

        control_dir = self.download_and_extract(product_id, color_id, "control", output_dir=output_dir)
        popup_dir = self.download_and_extract(product_id, color_id, "popup", output_dir=output_dir)

        print(f"\n[SUMMARY OF EXTRACTED ASSETS FOR WINDOWS APP]:")
        print(f"  [Control Package]: {control_dir}")
        print(f"    - img_box.png       : Case open with earbuds inside")
        print(f"    - img_capsule.png   : Both earbuds transparent PNG")
        print(f"    - img_detail.png    : High quality open case + earbuds (Recommended for detail view)")
        print(f"    - img_left.png      : Left earbud transparent PNG")
        print(f"    - img_right.png     : Right earbud transparent PNG")
        print(f"    - res/video/capsule.webp : Spinning earbuds animation video/webp")

        print(f"  [Popup Package]: {popup_dir}")
        print(f"    - connected_box.png : Closed charging case image")
        print(f"    - connected_buds.png: Both earbuds image")
        print(f"    - disconnected.png  : Open case image")
        print(f"    - res/video/boot.mp4: Earbud introduction/pairing video")


if __name__ == "__main__":
    downloader = HeyMelodyDownloader(region="in")
    downloader.download_full_earbud_package(product_id="063C14", color_id="3", output_dir="heymelody_assets")
