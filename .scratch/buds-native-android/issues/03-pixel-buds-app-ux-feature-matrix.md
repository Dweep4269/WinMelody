# 03 — Pixel Buds app UX and feature matrix

Type: research
Status: open

## Question

What does the Pixel Buds app (`com.google.android.apps.buds`) actually do, screen by screen, and which flows should we mirror for the OnePlus Buds 3? Facts-only study (no code copying) producing:

- A feature/screen matrix: ANC carousel, EQ, long-press/touch menus, battery display, find-my-buds, in-ear/conversation detection, multipoint, firmware — mapped to the OPOv1 equivalents we already know (or marked unavailable on `063C14`).
- The settings-subscription / live-sync pattern (every screen follows changes made elsewhere; cf. OpenControl's `SubscribeToSettingsChanges` reconstruction) and how our `0x0200/0x0205` notify registration + `0x0109`/`0x010C` queries can mirror it.
- Which flows depend on Google system integration vs are pure app UI (cross-reference ticket 01's matrix).

Deliverable: a concrete UI target for ticket 04, with per-feature feasibility notes. Proprietary APK material stays local and untracked; the report is sanitised before committing.

## Answer

_(pending)_
