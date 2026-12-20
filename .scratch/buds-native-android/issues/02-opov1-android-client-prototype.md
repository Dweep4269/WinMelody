# 02 — OPOv1 Android client prototype

Type: prototype
Status: open

## Question

Can a minimal Kotlin client on the Pixel connect to the OnePlus Buds 3 (`063C14`) and complete the official connect sequence — capability `0x0100` → MTU `0x0101` → PID `0x0103` → colour `0x010B` → version `0x0105` → feature probe `0x010D` → notify registration `0x0200/0x0205`?

Deliverables:

- Working skeleton over RFCOMM (`createRfcommSocketToServiceRecord`, service `00001107-D102-11E1-9B23-00025B00A5A5`) and/or GATT (service `0000079A-…`, write `0100…` no-response, notify `0200…`), with the `0xAA` varint + TLV link layer per WinMelody research 02 §2.
- HCI snoop captures (developer options on the Pixel) of the session, closing the response-layout and event-dispatch gaps listed in WinMelody research 02 (`0x8100`-family layouts, `0x0204`/`0x8202` event semantics, battery/wear parse offsets).
- Findings written back to WinMelody ticket 09 / research 02 (sanitised; raw captures stay untracked).

Knowledge source: `.scratch/winmelody/research/02-protocol-reconstruction-coverage-from-heymelody.md` — request side proven; no HELLO/REGISTER auth exists in the official path. Do not send any handshake unless a capture shows an ACK is required.

This is the foundation ticket: 04 and 06 build on it.

## Answer

_(pending)_
