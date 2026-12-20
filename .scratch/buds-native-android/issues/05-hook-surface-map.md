# 05 — Hook-surface map (SystemUI / Settings / Nearby)

Type: research
Status: open

## Question

What are the exact classes/methods in SystemUI, Settings and GMS Nearby that (a) render the earbuds device-card battery (including case for Pixel Buds), (b) build the Settings device-detail companion row, and (c) resolve the post-pairing companion app — and how stable are they across monthly updates?

Method: AOSP sources where public; Frida probes on the rooted Pixel for Pixel-specific/obfuscated parts; record build fingerprints and obfuscated-name mappings per version. Assess version-stability and design the gating/fallback policy (module disabled or hook misses → app-only experience, per the map's architecture rule).

Deliverable: a hook-point map with evidence and stability ratings, feeding ticket 06's module design. Cross-reference ticket 01's inventory so app-side and hook-side surfaces are not duplicated.

## Answer

_(pending)_
