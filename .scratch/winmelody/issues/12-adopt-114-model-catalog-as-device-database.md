# Adopt 114-Model Catalog as Device Database

Type: task
Status: open

## Task

Generate WinMelody's own normalised device catalog from the verified com.oplus.melody 16.9.0 whitelist (114 models: OPPO 57, OnePlus 31, realme 26) and the 16.9.0 EQ label mapping, replace the GPL-port byte-identical Data/DeviceModels.json and Data/EqModeNames*.json files behind the existing DeviceProfileLoader/profile seams, keep the app building and the user's OnePlus Buds 3 (063C14) profile/capabilities working, document provenance in NOTICE/ADR if needed, and ensure no raw decrypted whitelist/APK material is committed. Verify with dotnet build and focused parity checks against existing profile expectations.

## Answer
