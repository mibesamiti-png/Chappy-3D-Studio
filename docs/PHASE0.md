# Phase 0 — minimal shooting vertical slice

Status as of 2026-12-23: **Unity Editor opened, initial demo scene visibly running; full runtime smoke pending**, not a verified player release.

## Implementation

- A Unity project targeting the existing Editor 2022.3.22f1.
- Independent room and character slots, an original built-in geometric demonstration, GLB room loading, VRM or rigged GLB character loading (UniVRM v0.131.4 runtime API), local joint rotation, scene placement, photo camera controls, lighting, PNG capture and output size selection.
- Candidate source includes a Unity Editor menu for creating the demonstration scene and a Windows standalone build command.
- A Blender script produces a synthetic room GLB and skinned robot GLB, then re-imports both and checks geometry/material/skin structure. No user models are included.
- A GitHub Actions workflow follows the official Blender 4.4.3 download/checksum pattern used in the CBDK Blender runtime smoke tests. It verifies Blender fixtures, **not** Unity or VRM rendering.
- The runtime has its own assembly definition with explicit UniGLTF, UniGLTF.Utils and VRM10 references. UniGLTF.Utils is not auto-referenced.
- An opt-in runtime smoke runner exercises the actual imports, skin deformation, independent slots, rejected imports, photo rendering and PNG decoding. It runs in Editor Play mode or in the Windows player, with a machine-readable report.

## Open in Unity

1. Activate a valid Unity Editor license in Unity Hub (no account credentials or license files belong in GitHub).
2. Add the repository's `unity/` directory as an existing Unity project; open with Unity 2022.3.22f1, with Windows Standalone Build Support.
3. Allow Unity Package Manager to resolve the pinned UniVRM packages. This requires network access initially. Built players should read local model assets.
4. Select **Chappy Studio > Create phase 0 demo scene** and press Play.
5. Select **Chappy Studio > Build Windows prototype** to produce `unity/Builds/Windows/Chappy3DStudio.exe`. A batch alternative is `Unity.exe -batchmode -quit -projectPath <absolute unity folder> -executeMethod ChappyStudio.Editor.StudioBuild.BuildWindows -logFile <log path>`.

## Real runtime smoke check

From the repository root, generate the original synthetic fixtures if not already present:

```powershell
blender --background --factory-startup --python-exit-code 7 --python tools/make_blender_fixtures.py -- artifacts/fixtures
```

Open the Unity project and select **Chappy Studio > Run phase 0 smoke checks** (while not in Play mode). This opens the prototype and enters Play mode. Wait for `STUDIO_SMOKE_PASS` or `STUDIO_SMOKE_FAIL` in the Console; the report and captured PNGs are in a new subfolder of `artifacts/unity-smoke/`. Exit Play mode when finished. Do not interact with the controls while the smoke test runs.

For a built Windows player, pass two quoted absolute paths (the output directory must be new or empty):

```powershell
& '.\unity\Builds\Windows\Chappy3DStudio.exe' -studio-smoke '<fixture directory>' '<new output directory>'
```

The player exits with 0 on PASS, 1 on failed checks, or 2 for missing arguments. A real graphics device is required; `-nographics` cannot validate rendered PNGs. Verify both the report and the images. The smoke test does not establish visual material/scale/orientation fidelity or VRM compatibility; those still require representative local assets and inspection.

The prototype uses a simple English IMGUI with Scene, Pose, Camera and Photo tabs. Scene supports file selection (Editor picker or Windows player native dialog) and manual paths; Pose supports searching joint names; the preview supports right-drag orbit and mouse-wheel zoom. These new controls are compile-verified but still need direct interaction in Unity. Japanese UI, multiple characters, separate editing view, IK, expressions, save/reopen, and custom cameras are later work.

## Manual acceptance checklist (Unity)
All entries are pending until actual Unity runtime evidence is obtained.

- [x] Start demo and see original room and mannequin (interactive Editor screenshot on 2026-12-23).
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
- Initial batch project creation exited 1 because no active license was available. The user then activated Unity Personal and opened the project in the interactive Editor; package restoration succeeded.
- Initial Editor compilation failed with two CS0012 diagnostics (`IAwaitCaller` belongs to `UniGLTF.Utils`). The explicit runtime assembly references fixed it; the user reported reopening successfully, and Unity produced `Library/ScriptAssemblies/ChappyStudio.Runtime.dll`.
- The initial room/mannequin rendered in interactive Editor Play mode. The first attempted smoke run did **not** execute: Editor.log explicitly reported an invalid 33-character GUID in `StudioSmoke.cs.meta`, so Unity ignored that source despite an earlier direct compiler probe.
- Corrected the metadata to 32 hexadecimal characters with a MonoImporter section; added an Editor preflight that refuses to enter Play mode if the smoke method is absent from the compiled runtime assembly, and a CI metadata validator. Direct probes of the updated runtime and Editor menu with Unity 2022.3.22f1's bundled Roslyn and Unity-generated Bee references both exited 0. Metadata check passes locally. This doesn't establish that the refreshed Editor ingested the corrected script yet.
- A fresh unattended Windows build attempt still exited 199 after a 60-second IPC timeout communicating with the licensing client. This is distinct from the working interactive Editor license. The Windows player build is not verified.
- Full Editor Play-mode smoke execution, PNG rendering, player build/run and VRM import are pending. No passing smoke report has been produced yet.
- No private asset or authentication token is committed. CI Unity licensing should be authorized separately; do not store credentials in files.

## References
- [UniVRM release v0.131.4](https://github.com/vrm-c/UniVRM/releases/tag/v0.131.4)
- [UniGLTF runtime importer](https://vrm.dev/en/api/runtime-import/UniGLTF_GltfUtility/)
- [VRM runtime importer](https://vrm.dev/api/runtime-import/UniVRM10_Vrm10/)
- [CBDK Blender smoke workflow](https://github.com/mibesamiti-png/Chappy-Blender-DevKit/blob/main/.github/workflows/blender-smoke.yml)
- [GameCI Unity builder requirements](https://game.ci/docs/github/builder/)

The immediate next step is an interactive Editor smoke run, followed by the standalone build and player smoke run. Keep the PR in draft until actual runtime evidence is available.
