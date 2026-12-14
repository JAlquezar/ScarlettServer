Scarlett Server Host
Copyright 2026 JAlquezar

Licensed under the Apache License, Version 2.0 (see LICENSE).
All code and UI in Scarlett Server Host are original clean-room implementations.

External relay binary notice:
- menyoo-relay.exe (MIT License, joeplenty/menyoo-dx12) is not bundled inside this
  repository; the host points to the user's installed menyoo-relay.exe binary
  and runs it as an external process.

Clean-room UI design reference:
- 2026-12-11: Studied command-center layout ergonomics (navigation rail with live count
  badges, circular live telemetry gauge, 4 KPI tiles, quick world strip, recent events
  feed, dedicated console filter chips, and pill toggle switches) from WARDOGS
  Host/Backend UI. All WPF XAML, styles, C# telemetry, and HTML5 Web Admin code in
  Scarlett Server Host are 100% original implementations in Scarlett's obsidian +
  Scarlet (#E23B4E) palette.

Clean-room architecture roadmap reference:
- 2026-12-14: Read-only conceptual architecture review of Vonsek/AmericasM (v2.0.1,
  AGPL-3.0-or-later) for planning future server roadmap milestones (encrypted binary UDP
  handshake/AEAD/TOFU, reliable ordered lanes, join-burst pacing, stationary vehicle
  throttling, routing buckets, Anti-Cheat v2 + lag compensation, observer-protected idle
  vehicles, static fxmanifest/server.cfg reader, presets/rules/durable webhooks, and
  Ed25519 signed heartbeats). Zero AGPL source code, wire bytes, structs, assets, or
  binaries are copied; all future ScarlettServer implementations are 100% original
  clean-room Apache-2.0 code.

Clean-room open-standard cryptography & reliable transport (Tanda 25 / v2.0.0):
- 2026-12-14: Implemented clean-room SNET2 binary UDP protocol (`Services/Net/*`) from
  open IETF specifications: RFC 7748 (X25519), RFC 8032 (Ed25519), RFC 8439
  (ChaCha20-Poly1305 AEAD), and RFC 6298 (SRTT/RTO), verified with official RFC test
  vectors and zero external NuGet dependencies.
