# Phase 0 — minimal shooting vertical slice

Status as of 2026-12-23: **Windows x64 standalone build PASS (0 errors, 0 warnings) and player runtime smoke PASS (43 checks, Direct3D11)**; representative real asset and VRM validation pending.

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
5. Stop Play mode. Select **Chappy Studio > Build and smoke-test Windows player** to build a fresh Windows 64-bit candidate and automatically launch its runtime smoke test. The build-only menu is **Chappy Studio > Build Windows prototype**. Each attempt creates a distinct `unity/Builds/Windows/<run-id>/Chappy3DStudio.exe`, so a failed build cannot accidentally reuse an older player. A batch alternative for build only is `Unity.exe -batchmode -quit -projectPath <absolute unity folder> -executeMethod ChappyStudio.Editor.StudioBuild.BuildWindows -logFile <log path>`.

## Standalone Windows verification

- The build-and-smoke menu uses Unity BuildPipeline in strict mode, requires Windows build support and checks the expected executable, data directory and UnityPlayer.dll before launching the player.
- Each run records `artifacts/windows-player/<run-id>/build.json`, with a build verdict, errors, warnings, output path and reported size. A successful build is not sufficient to claim runtime success.
- For the build-and-smoke menu, `player.json` records the process result; the game emits `smoke/unity-smoke-report.json` and PNG captures. The run passes only if the process exits 0 and the smoke report says PASS; `Player.log` is separate from the initially empty smoke folder. A timeout fails the check and terminates only the child test player.
- The interactive build and standalone process succeeded on 2026-12-23; see [Windows verification evidence](evidence/phase0-windows-20261223/README.md).
- Keep the entire successful Windows candidate folder together (EXE, UnityPlayer.dll, application data and any other generated dependencies). The player is not a single-file executable.

## Real runtime smoke check

From the repository root, generate the original synthetic fixtures if not already present:

```powershell
blender --background --factory-startup --python-exit-code 7 --python tools/make_blender_fixtures.py -- artifacts/fixtures
```

Open the Unity project and select **Chappy Studio > Run phase 0 smoke checks** (while not in Play mode). This opens the prototype and enters Play mode. Wait for `STUDIO_SMOKE_PASS` or `STUDIO_SMOKE_FAIL` in the Console; the report and captured PNGs are in a new subfolder of `artifacts/unity-smoke/`. Exit Play mode when finished. Do not interact with the controls while the smoke test runs.

For a built Windows player, pass two quoted absolute paths (the output directory must be new or empty):

```powershell
& '.\unity\Builds\Windows\<run-id>\Chappy3DStudio.exe' -studio-smoke '<fixture directory>' '<new output directory>'
```

The player exits with 0 on PASS, 1 on failed checks, or 2 for missing arguments. A real graphics device is required; `-nographics` cannot validate rendered PNGs. Verify both the report and the images. The smoke test does not establish visual material/scale/orientation fidelity or VRM compatibility; those still require representative local assets and inspection.

The prototype uses a simple English IMGUI with Scene, Pose, Camera and Photo tabs. Scene supports file selection (Editor picker or Windows player native dialog), manual paths and named scene restoration; Pose supports searching joint names and saving/reapplying named poses; the preview supports right-drag orbit, middle-drag pan and mouse-wheel zoom. Camera can frame the room or character independently based on visible renderer bounds for the chosen projection and output ratio, and can adjust the X/Y/Z target coordinates. Framing uses the current camera rotation, fits all eight world-bound corners with a margin, and rejects bounds too large for the supported distance range. Runtime behavior is covered by the Windows smoke runner; direct manual interaction with all new controls remains pending. Four additional smoke checks cover landscape room framing, perspective/orthographic portrait character framing and target panning; five more cover pose preset persistence, incompatible-rig rejection and reimport. Eight additional checks cover scene persistence and restoration. The expanded 43-check runner passed in the standalone Windows player. The earlier 26-check Editor PASS remains historical evidence for the previous tested source. Japanese UI, multiple characters, separate editing view, IK, expressions, asset relinking, and custom cameras are later work.

## Named pose presets

In the **Pose** tab, enter a name under **Saved poses**, click **Save current pose**, select a saved entry and click **Apply selected pose**. The current character's rest-relative local rotations are stored as a versioned JSON file under `Application.persistentDataPath/poses/`. Each save creates a fresh file; it does not overwrite the model or an older preset. The exact persistent folder may differ between Editor and player; use the same environment to reopen presets for now.

Compatibility is intentionally conservative: bone IDs use root-relative hierarchy paths including sibling indices (not merely bone name or list order), and rest rotations are compared. Every saved bone must match a live bone; invalid or incompatible files are rejected before any live pose is changed. This is same-skeleton pose reuse, not retargeting, IK, expressions, or complete scene persistence. The expanded runtime smoke runner saves a synthetic pose, resets/restores it, rejects a deliberately incompatible preset without changing the current pose, then reimports the same GLB and reapplies the preset. These checks passed in the standalone Windows player.

## Named scene files

In **Scene**, scroll to **Saved scenes**, enter a name and click **Save current scene**. Select a saved entry and click **Restore selected scene**. The versioned `chappy.scene.v1` JSON metadata is stored in `Application.persistentDataPath/scenes/`, with a fresh filename per save. It contains both independent slot placements (position, Y rotation, uniform scale, visibility), committed local model references or built-in-demo markers, an embedded same-rig pose, camera orbit/target/projection/FOV, light settings, output resolution preset, and transparency. It does not copy models or include source textures or captured images. Editor/player persistence paths may differ. Files are private to the local environment, not GitHub.

Restoration preflights both paths and numeric settings, creates inactive candidates for both assets, validates the full embedded pose against the staged character, and prepares new slots before replacing the live ones. Missing or malformed references and incompatible rigs are rejected before the live slots change. The source model files are not rewritten. Absolute file references are intentional for this local prototype; if assets move, the restore fails without changing the existing scene, and automatic relinking/portable bundles are not implemented. A room file changed in place may look different; the room content is not snapshotted or hash-pinned.

The new smoke checks verify committed-vs-edited references, both actual model reimports, independent slot state, pose, camera/light/photo state, missing model rejection, staged incompatible-rig rejection, and built-in demo restore. All eight scene persistence checks passed in the standalone Windows player. Local asset metadata validation passed (10 assets); the initial bundled Roslyn compile attempt hit an out-of-memory failure, followed by successful runtime and Editor source compile probes with Unity-generated references and analyzers disabled for reduced memory. Those were source compile checks only. A subsequent interactive Editor reimport and Windows player build/run passed.

## Private room validation in the Editor

After stopping Play mode, select **Chappy Studio > Run local room smoke check...**, choose a local room `.glb` and let the program enter Play mode. The runner checks room import without replacing the demo character, visible nonempty geometry, framing both room and character, and renders two PNGs. Report and images go to a fresh, gitignored `private-assets/room-smoke/<run-id>/` directory. Inspect both PNGs visually; framing bounds does not ensure that walls or furniture never obscure a character. The smoke menu is compile-verified; no private room Unity runtime report has been produced yet.

## Acceptance checklist (Unity)
The 2026-12-23 Windows standalone run passed [43 automated checks](evidence/phase0-windows-20261223/unity-smoke-report.json), following the earlier [26-check Editor run](evidence/phase0-editor-20261223/unity-smoke-report.json). Partial checks remain open when only a subset of the requirement is exercised. See [Windows evidence and scope](evidence/phase0-windows-20261223/README.md).

- [x] Start demo and see original room and mannequin (interactive Editor screenshot on 2026-12-23).
- [ ] Independently move, rotate, scale and hide room vs character (movement and visibility passed; rotation/scale UI not yet tested).
- [x] Load synthetic fixture room GLB; room and its materials are visible with plausible dimensions/orientation in the captured image (not material or scale fidelity measurement).
- [x] Load fixture rigged character GLB, select a real joint, edit and reset its local pose; actual skin deformation verified programmatically.
- [ ] Import an authorized local VRM 1.0; verify skin, pose, textures and colors. A VRM 0.x migration is a candidate, not yet verified.
- [x] Invalid path or unskinned character produces an error and preserves the previous scene content.
- [ ] Change framing, light and projection; capture PNG at selected resolution (framing, projection and two output sizes passed; interactive light edits pending).
- [x] Hide the room and verify transparency in PNG.
- [x] Build Windows player and repeat the load/pose/capture workflow outside the Unity Editor (43 checks PASS).
- [ ] Establish Unity CI build feasibility with appropriate license authorization (not configured).

## Environment evidence
- Unity executable version identified: 2022.3.22f1, Windows standalone build support installed.
- Initial batch project creation exited 1 because no active license was available. The user then activated Unity Personal and opened the project in the interactive Editor; package restoration succeeded.
- Initial Editor compilation failed with two CS0012 diagnostics (`IAwaitCaller` belongs to `UniGLTF.Utils`). The explicit runtime assembly references fixed it; the user reported reopening successfully, and Unity produced `Library/ScriptAssemblies/ChappyStudio.Runtime.dll`.
- The initial room/mannequin rendered in interactive Editor Play mode. The first attempted smoke run did **not** execute: Editor.log explicitly reported an invalid 33-character GUID in `StudioSmoke.cs.meta`, so Unity ignored that source despite an earlier direct compiler probe.
- Corrected the metadata to 32 hexadecimal characters with a MonoImporter section; added an Editor preflight that refuses to enter Play mode if the smoke method is absent from the compiled runtime assembly, and a CI metadata validator. Direct probes of the updated runtime and Editor menu with Unity 2022.3.22f1's bundled Roslyn and Unity-generated Bee references both exited 0. Metadata check passes locally. The refreshed interactive Editor built the updated runtime assembly and successfully executed the full smoke runner.
- A fresh unattended Windows build attempt still exited 199 after a 60-second IPC timeout communicating with the licensing client. This is distinct from the working interactive Editor license. This attempt did not verify the Windows player build.
- A later unattended retry with the Editor closed again exited 199 for the same licensing IPC timeout. The latest preceding interactive Editor session had compiled the camera-framing runtime and Editor menu, but no newer smoke report or Windows player build was found. Do not repeat license activation; use the interactive Editor's build-and-smoke menu when available.
- The interactive Editor smoke run at 17:23 JST passed 26 checks, rendered and decoded 1280x720 scene and 1080x1080 transparent-character PNGs, and reported `STUDIO_SMOKE_PASS`. Both captures were inspected; original synthetic geometry, room, robot, lighting and visible shadows appear. VRM import and direct manual interaction with all new controls remain pending.
- 21:00 JST: launched Unity through its interactive project picker, resolved existing license entitlements, recompiled latest source, and built a fresh Windows x64 EXE. Strict build PASS with 0 errors and warnings; standalone player exited 0 and passed 43 checks with two decoded PNGs. See [public synthetic evidence](evidence/phase0-windows-20261223/README.md). No license reactivation was needed.
- No private asset or authentication token is committed. CI Unity licensing should be authorized separately; do not store credentials in files.

## References
- [UniVRM release v0.131.4](https://github.com/vrm-c/UniVRM/releases/tag/v0.131.4)
- [UniGLTF runtime importer](https://vrm.dev/en/api/runtime-import/UniGLTF_GltfUtility/)
- [VRM runtime importer](https://vrm.dev/api/runtime-import/UniVRM10_Vrm10/)
- [CBDK Blender smoke workflow](https://github.com/mibesamiti-png/Chappy-Blender-DevKit/blob/main/.github/workflows/blender-smoke.yml)
- [GameCI Unity builder requirements](https://game.ci/docs/github/builder/)

## Standalone manual interaction follow-up

After closing the Editor, the same Windows EXE opened normally and rendered the built-in demo. The native Windows **Choose GLB...** file picker imported a representative local room GLB without replacing the demo character; **Camera > Frame room** visibly framed the complete room. Private models and screenshots are not committed. Material/scale fidelity against the Blender source and rigged real-world character import remain unverified.

**Usability issue:** a long absolute model path in the Scene text field can expand the IMGUI scroll content beyond its fixed-width sidebar, clipping the second button and slider values. Clearing the editable path after successful import restored the layout without unloading the committed room, but this is only a workaround. Constrain the layout for path fields and other long variable labels; verify long-path import, both load buttons and sidebar controls in the next player build.

The immediate next step is to fix the sidebar clipping, then test representative rigged characters and VRM plus manual usability. Windows player build/run is verified; keep the PR in draft pending representative asset and usage validation.

For user-owned room scenes and MMD characters, see [private Blender asset workflow](PRIVATE_ASSET_WORKFLOW.md). These real-world assets complement the public synthetic fixture test; using a converted MMD GLB does not verify native VRM loading.

Update: Phase 1 addresses the long-path sidebar layout and introduces resizable controls and viewport joint selection. See [Phase 1](PHASE1.md) for the newer verified candidate and outstanding work.
