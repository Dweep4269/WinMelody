# 06 — Vector module: native-card battery prototype

Type: prototype
Status: open
Blocked by: 02, 05

## Question

Can a minimal Vector (Xposed) module feed the OnePlus Buds 3's L/R/case battery (OPOv1 `0x0106` via the ticket 02 client) into the native SystemUI device card, using ticket 05's hook points — and degrade gracefully when the module is disabled or a hook misses?

Setup note: confirm the Pixel's root manager first (Magisk built-in Zygisk vs NeoZygisk/ReZygisk/Zygisk Next on KernelSU/APatch). Target the modern `libxposed` API (101/102), not the legacy Xposed API. Hooks stay in-memory/systemless.

Deliverable: working prototype showing case battery in the native card + the degradation behaviour verified (module off → app-only experience intact). Settings-entry and companion-redirect hooks follow as later tickets once this pattern is proven.

## Answer

_(pending)_
