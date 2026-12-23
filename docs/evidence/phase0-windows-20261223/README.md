# Phase 0 standalone Windows evidence - 2026-12-23

- Tested source: `f589da1167c897285ccad1a11adcaacee336f66e`.
- Unity 2022.3.22f1, Windows x64 standalone player, Direct3D11, original synthetic Blender fixtures.
- Interactive Editor opened normally, resolved license entitlements, imported changed scripts and built in strict mode. Build PASS, 0 errors, 0 warnings, 72,238,749 bytes reported; completed at 21:00:54 JST.
- The generated EXE (not Editor Play mode) launched with smoke arguments and exited 0, with 43 passing checks and no report error at approximately 21:01 JST.
- [Build record](build.json): original build record with the private absolute executable path replaced by a repository-relative path; executable SHA-256 added.
- [Player result](player.json) and [43-check report](unity-smoke-report.json): unchanged runner reports. The player log is local only, since it contains machine-specific paths.

- [Studio_20261223_120101_a199ecd2.png](Studio_20261223_120101_a199ecd2.png), SHA-256 `d40ac7e17530a861a22976b070bb9723237f617588d29fedec12a766e76af8d8`.
- [Studio_20261223_120101_b2477914.png](Studio_20261223_120101_b2477914.png), SHA-256 `f46b3f612bd43c05cf41e5c6fabb6b389cb2333b1577ce72e6b84005ded36a44`.

Both synthetic PNGs were visually inspected: the 1280 x 720 scene includes the room, robot, materials and shadow; the 1080 x 1080 cutout contains the robot without the room. The runner confirmed mixed transparent/opaque pixels and decoded both PNGs. The tested workflow includes independent assets, skin deformation, preset and scene restoration, failure preservation, framing and PNG capture. It does not verify every manual interaction, real-world assets, VRM import, distribution on another PC, or CI Unity build support. The tested executable folder is local and not committed.
