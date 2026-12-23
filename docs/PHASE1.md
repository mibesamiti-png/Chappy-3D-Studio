# Phase 1: usable Windows controls and direct pose selection

## Delivered in tested Windows candidate

- Resizable Windows player, including maximize/restore; adjustable sidebar width and Hide/Show.
- Bounded text fields and list controls prevent a long model path from expanding the sidebar. The horizontal scrollbar is still visible but no longer obscures the controls in the manual long-path test.
- Exact numeric entry alongside sliders (Enter to apply, Escape to cancel); independent room/character transforms, uniform scale 0.01–100 and position +/-100 m, bounds display in world axes, camera/pose numerical input.
- Reload committed room GLB with the same file path. Room and character remain independent.
- Pose tab X-ray joint markers and click selection, selected marker highlighted; rest-relative local angle controls; existing searchable list, pose presets and scene save/restore retained. Markers are GUI-only and excluded from capture rendering.

## Windows validation (2026-12-23)

Candidate run `20261223_124230_681d9dd2`: strict build PASS (0 errors/warnings); standalone smoke PASS (51/51) with 8 added checks, D3D11, process exit 0. [Evidence](evidence/phase1-windows-20261223/README.md).

Manual checks: maximized at 1920px desktop width, entered scale 0.75 (demo height from 2.185 to 1.639 m), imported a representative updated local room GLB by a long absolute path with both button rows and numeric fields visible, clicked a shoulder joint in preview and entered Z=60 degrees (arm visibly rotated). Private files and screenshots are not published.

Hide/Show enlarged/restored the preview but revealed stale backbuffer pixels in the margins. A subsequent source-only fix explicitly paints the sidebar and letterbox regions outside the camera rectangle each repaint. **This final change has not yet been rebuilt or manually verified.** Do not confuse its status with the tested 51-check candidate. Drag-resizing the divider still needs interactive verification. The user was running a game, so another full Unity build was deferred to avoid resource contention.

## Remaining priorities

1. Rebuild and manually confirm hide/show, drag-resize, aspect changes, window restore and margin clearing. Improve scrollbar/spacing and add Japanese UI.
2. Validate a representative real-world character privately. The source Blend opened read-only and contains an armature, one skinned mesh, and hidden helper meshes. A first GLB export attempt failed due to selection operator context; use a safe direct selection/context workflow and exclude helper meshes. Source asset unchanged. Test deformation, textures/materials, joint naming, scale and pose save/restore. Native VRM remains separate and unverified.
3. Hierarchical/simplified joint categories, rotation gizmos, undo/redo; IK and optional facial/morph controls after actual-model testing. Dense rigs can make X-ray markers overlap; list search is the fallback.
4. Scene/preset UX improvements (renaming, thumbnails, non-destructive recovery) and camera controls/presets. Existing scene JSON stores committed asset path references, not embedded assets; moving/replacing files can affect restoration.

Scope: static-image studio, not animation or a full Blender replacement. Keep the PR in draft pending actual-model verification and the follow-up build. Do not publish private models or their screenshots.
