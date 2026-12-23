# Phase 0 Editor runtime evidence — 2026-12-23

- Tested source: `fa5bfbcabc06b01d15cb97e3769da2522ecce803` (local updated project, subsequently compiled by the Editor).
- Environment: Unity 2022.3.22f1, Direct3D11, interactive Editor on Windows.
- Result: `STUDIO_SMOKE_PASS`, 26 checks, no report error. Run completed at 17:23 JST.
- Input: the repository's original Blender-generated synthetic room and skinned robot GLB fixtures, no private models.
- [Machine-readable report](unity-smoke-report.json) (unaltered output).
- [Scene PNG, 1280 × 720](Studio_20261223_082328_e327882b.png), SHA-256 `d40ac7e17530a861a22976b070bb9723237f617588d29fedec12a766e76af8d8`.
- [Character cutout PNG, 1080 × 1080](Studio_20261223_082329_576cd0e2.png), SHA-256 `f46b3f612bd43c05cf41e5c6fabb6b389cb2333b1577ce72e6b84005ded36a44`.

Both images were visually inspected. The full scene shows the room, colored materials, robot and shadows; the cutout contains the robot without the room. Alpha validity is verified by the smoke runner (transparent and opaque pixels). The smoke report verifies actual GLB imports, skin deformation and pose reset, independent slot placement/visibility, preservation of scene on rejected import, projection and PNG output. It does not validate a standalone player, VRM files, precise visual equivalence with Blender, or every manual UI interaction.
