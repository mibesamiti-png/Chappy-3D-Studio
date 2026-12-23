# Chappy 3D Studio

Blenderで制作した3D素材を配置・ポージング・撮影する専用スタジオ。

**Status:** Phase 1 UI/pose candidate Windows x64 standalone build PASS and player smoke PASS (51 checks); final viewport-background fix awaits rebuild; representative rigged character and VRM validation pending (2026-12-23)

部屋・キャラクター・小物・ポーズ・カメラ・照明を個別に管理し、専門的な3DCG操作を必要とせず静止画を制作する。モデリングや動画編集は初期開発の対象外。

## 開発資料

- [基本仕様書 v0.1](docs/SPECIFICATION.md)
- [Phase 0 実装・起動手順・検証記録](docs/PHASE0.md)

この開発候補ではUnity / C#、GLBおよびVRMの読み込み、簡易ポーズ・カメラ・静止画撮影を試作する。Blender検証用データは独自の合成素材から生成する。

Windows standalone player smoke passed all 43 checks, including GLB imports, skin deformation, pose and scene persistence, PNG rendering and rejection preserving the live scene. See the Phase 0 record for evidence and remaining real-asset/VRM checks.

## Phase 1

See [Phase 1 usability and pose editing](docs/PHASE1.md) for scope, manual testing, build evidence and the remaining issues.
