using UnityEngine;

namespace ChappyStudio
{
    public sealed partial class StudioRuntime
    {
        private bool showBoneOverlay = true;
        private const float BonePickRadius = 12f;

        private Rect PreviewGuiRect()
        {
            Rect p = photoCamera.pixelRect;
            return new Rect(p.x, Screen.height - p.yMax, p.width, p.height);
        }

        private bool TryProjectBone(Transform bone, Rect preview, out Vector2 gui, out float depth)
        {
            gui = default;
            depth = 0;
            if (bone == null || !bone.gameObject.activeInHierarchy) return false;
            Vector3 screen = photoCamera.WorldToScreenPoint(bone.position);
            depth = screen.z;
            gui = new Vector2(screen.x, Screen.height - screen.y);
            return depth >= photoCamera.nearClipPlane && depth <= photoCamera.farClipPlane && preview.Contains(gui);
        }

        // Select the nearest screen-space joint; overlapping joints prefer the nearer
        // camera-space depth. This is an intentional X-ray picker, not a mesh raycast.
        private int PickBoneAt(Vector2 gui, Rect preview)
        {
            int closest = -1;
            float bestSquared = BonePickRadius * BonePickRadius;
            float bestDepth = float.PositiveInfinity;
            for (int i = 0; i < bones.Count; i++)
            {
                if (!TryProjectBone(bones[i], preview, out Vector2 point, out float depth)) continue;
                float sq = (point - gui).sqrMagnitude;
                if (sq > BonePickRadius * BonePickRadius) continue;
                if (closest < 0 || sq < bestSquared - 0.001f ||
                    (Mathf.Abs(sq - bestSquared) <= 0.001f && depth < bestDepth))
                { closest = i; bestSquared = sq; bestDepth = depth; }
            }
            return closest;
        }

        private void HandleBoneOverlay()
        {
            if (workflowTab != 1 || !showBoneOverlay || smokeRunning || importing ||
                characterSlot == null || !characterSlot.activeInHierarchy || bones.Count == 0)
                return;
            Event e = Event.current;
            Rect preview = PreviewGuiRect();
            if (e.type == EventType.MouseDown && e.button == 0 && preview.Contains(e.mousePosition))
            {
                int picked = PickBoneAt(e.mousePosition, preview);
                if (picked >= 0)
                {
                    boneIndex = picked;
                    boneFilter = "";
                    ClearNumericEdits();
                    GUI.FocusControl(null);
                    status = "Selected joint: " + bones[picked].name;
                    e.Use();
                }
            }
            if (e.type != EventType.Repaint) return;

            Color saved = GUI.color;
            // Draw the active joint last, above the other X-ray markers.
            for (int i = 0; i < bones.Count; i++)
            {
                if (i == boneIndex || !TryProjectBone(bones[i], preview, out Vector2 p, out _)) continue;
                DrawJointMarker(p, false);
            }
            if (boneIndex >= 0 && boneIndex < bones.Count &&
                TryProjectBone(bones[boneIndex], preview, out Vector2 selected, out _))
                DrawJointMarker(selected, true);
            GUI.color = saved;
        }

        private static void DrawJointMarker(Vector2 p, bool selected)
        {
            float size = selected ? 12f : 7f;
            GUI.color = new Color(0.04f, 0.11f, 0.15f, 0.95f);
            GUI.DrawTexture(new Rect(p.x - size * 0.5f - 1, p.y - size * 0.5f - 1, size + 2, size + 2), Texture2D.whiteTexture);
            GUI.color = selected ? new Color(1f, 0.66f, 0.18f, 1f) : new Color(0.32f, 0.83f, 0.95f, 0.90f);
            GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), Texture2D.whiteTexture);
        }
    }
}
