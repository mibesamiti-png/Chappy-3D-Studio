# Phase 0 — minimal shooting vertical slice

Status as of 2026-12-23: **implementation candidate / Unity runtime blocked**, not a verified player release.

## Implementation

- A Unity project targeting the existing Editor 2022.3.22f1.
- Independent room and character slots, an original built-in geometric demonstration, GLB room loading, VRM or rigged GLB character loading (UniVRM v0.131.4 runtime API), local joint rotation, scene placement, photo camera controls, lighting, PNG capture and output size selection.
- Candidate source includes a Unity Editor menu for creating the demonstration scene and a Windows standalone build command.
- A Blender script produces a synthetic room GLB and skinned robot GLB, then re-imports both and checks geometry/material/skin structure. No user models are included.
- A GitHub Actions workflow follows the official Blender 4.4.3 download/checksum pattern used in the CBDK Blender runtime smoke tests. It verifies Blender fixtures, **not** Unity or VRM rendering.

## Open in Unity

1. Activate a valid Unity Editor license in Unity Hub (no account credentials or license files belong in GitHub).
2. Add the repository's `unity/` directory as an existing Unity project; open with Unity 2022.3.22f1, with Windows Standalone Build Support.
3. Allow Unity Package Manager to resolve the pinned UniVRM packages. This requires network access initially. Built players should read local model assets.
4. Select **Chappy Studio > Create phase 0 demo scene** and press Play.
5. Select **Chappy Studio > Build Windows prototype** to produce `unity/Builds/Windows/Chappy3DStudio.exe`. A batch alternative is `Unity.exe -batchmode -quit -projectPath <absolute unity folder> -executeMethod ChappyStudio.Editor.StudioBuild.BuildWindows -logFile <log path>`.

The prototype uses a simple English IMGUI for the first runtime test; Japanese UI, native file picker, multiple characters, separate editing view, IK, expressions, save/reopen, and custom cameras are later work.

## Manual acceptance checklist (Unity)
All entries are pending until actual Unity runtime evidence is obtained.

- [ ] Start demo and see original room and mannequin.
- [ ] Independently move, rotate, scale and hide room vs character.
- [ ] Load fixture room GLB; room materials, scale and orientation appear correct.
- [ ] Load fixture rigged character GLB, select a real joint, edit and reset its local pose.
- [ ] Import an authorized local VRM 1.0; verify skin, pose, textures and colors. A VRM 0.x migration is a candidate, not yet verified.
- [ ] Invalid path or unskinned character produces an error and preserves the previous scene content.
- [ ] Change framing, light and projection; capture PNG at selected resolution.
- [ ] Hide the room and verify transparency in PNG.
- [ ] Build Windows player and repeat the load/pose/capture workflow outside the Unity Editor.
- [ ] Establish Unity CI build feasibility with appropriate license authorization (not configured).

## Environment evidence
- Unity executable version identified: 2022.3.22f1, Windows standalone build support installed.
- A batch project creation was attempted and exited 1: no valid active Unity Editor license.
- Direct git HTTPS from the local sandbox failed to connect; GitHub connector works. Local execution environment subsequently became unavailable.
- No Unity package restore, compilation, editor Play session, player build, actual PNG capture, or VRM import was completed.
- No private asset or authentication token is committed. CI Unity licensing should be authorized separately; do not store credentials in files.

## References
- [UniVRM release v0.131.4](https://github.com/vrm-c/UniVRM/releases/tag/v0.131.4)
- [UniGLTF runtime importer](https://vrm.dev/en/api/runtime-import/UniGLTF_GltfUtility/)
- [VRM runtime importer](https://vrm.dev/api/runtime-import/UniVRM10_Vrm10/)
- [CBDK Blender smoke workflow](https://github.com/mibesamiti-png/Chappy-Blender-DevKit/blob/main/.github/workflows/blender-smoke.yml)
- [GameCI Unity builder requirements](https://game.ci/docs/github/builder/)

The branch is a candidate, not a promise of successful Unity compilation. The immediate blocker is valid Unity license activation, followed by package resolution and real runtime verification.
