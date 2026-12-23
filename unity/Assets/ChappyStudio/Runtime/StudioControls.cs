using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ChappyStudio
{
    public sealed partial class StudioRuntime
    {
        // One width calculation shared by the preview camera and IMGUI sidebar.
        private const float SidebarDivider = 7f;
        private const float MinSlotScale = 0.01f, MaxSlotScale = 100f, SlotTranslationLimit = 100f;
        private float preferredSidebarWidth = 400f;
        private bool sidebarCollapsed, sidebarResizing;
        private float CurrentSidebarWidth => ResolveSidebarWidth(Screen.width, preferredSidebarWidth, sidebarCollapsed);
        // Reserve box padding and an always-visible vertical scroll bar, so a long
        // text field cannot establish the minimum width for the entire scroll view.
        private float ContentWidth => Mathf.Max(1f, CurrentSidebarWidth - 30f);
        private float HalfContentWidth => Mathf.Max(1f, (ContentWidth - 8f) * 0.5f);

        private static float ResolveSidebarWidth(float screenWidth, float preferred, bool collapsed)
        {
            float screen = Mathf.Max(1f, screenWidth);
            if (collapsed) return Mathf.Min(64f, screen * 0.5f);
            float maximum = screen * 0.65f;
            float minimum = Mathf.Min(280f, maximum);
            return Mathf.Clamp(preferred, minimum, maximum);
        }

        private void HandleSidebarResize()
        {
            var e = Event.current;
            if (sidebarCollapsed || smokeRunning || importing)
            { sidebarResizing = false; return; }
            float width = CurrentSidebarWidth;
            if (e.type == EventType.MouseDown && e.button == 0 &&
                new Rect(width - SidebarDivider, 0, SidebarDivider, Screen.height).Contains(e.mousePosition))
            { sidebarResizing = true; e.Use(); }
            else if (e.type == EventType.MouseDrag && sidebarResizing)
            {
                preferredSidebarWidth = ResolveSidebarWidth(Screen.width, e.mousePosition.x, false);
                UpdateCamera();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && sidebarResizing)
            { sidebarResizing = false; e.Use(); }
            else if (e.type == EventType.Ignore || e.type == EventType.MouseLeaveWindow)
                sidebarResizing = false;
        }

        private string BoundedField(string value, int maxLength = 32768)
        {
            return GUILayout.TextField(value ?? "", maxLength, GUILayout.Width(ContentWidth));
        }

        private void BoundedLabel(string value)
        {
            GUILayout.Label(value ?? "", new GUIStyle(GUI.skin.label)
                { wordWrap = true, clipping = TextClipping.Clip }, GUILayout.Width(ContentWidth));
        }

        // The inner list reserves its own scrollbar. Tooltip preserves the full label
        // while the visible row clips instead of expanding the parent layout.
        private bool BoundedListToggle(bool selected, string label)
        {
            var style = new GUIStyle(GUI.skin.button) { wordWrap = false, clipping = TextClipping.Clip };
            return GUILayout.Toggle(selected, new GUIContent(label ?? "", label ?? ""), style,
                GUILayout.Width(Mathf.Max(1f, ContentWidth - 22f)));
        }

        private sealed class NumericDraft
        {
            public string text = "";
            public float baseline;
            public bool editing, dirty;
        }

        private readonly Dictionary<string, NumericDraft> numericDrafts = new Dictionary<string, NumericDraft>();
        private void ClearNumericEdits() => numericDrafts.Clear();

        private static string FormatNumber(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);

        private static bool TryParseNumber(string text, float min, float max, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(text)) return false;
            // A decimal comma is accepted without interpreting grouping separators.
            string normalized = text.Trim().Replace(',', '.');
            if (!float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !Finite(value))
                return false;
            value = Mathf.Clamp(value, min, max);
            return true;
        }

        private float CommitNumber(NumericDraft draft, float value, float min, float max)
        {
            if (draft.dirty)
            {
                if (TryParseNumber(draft.text, min, max, out float parsed)) value = parsed;
                else status = "Invalid number. Previous value retained.";
            }
            draft.text = FormatNumber(value);
            draft.baseline = value;
            draft.editing = draft.dirty = false;
            return value;
        }

        private float NumberField(string key, float value, float min, float max)
        {
            string control = "studio.numeric." + key;
            if (!numericDrafts.TryGetValue(key, out NumericDraft draft))
                numericDrafts[key] = draft = new NumericDraft();
            bool focused = GUI.GetNameOfFocusedControl() == control;
            // An external change (slider, reset, restoration) beats an old draft.
            if (draft.editing && !Mathf.Approximately(value, draft.baseline))
            {
                draft.editing = draft.dirty = false;
                draft.text = FormatNumber(value);
            }
            if (draft.editing && !focused)
                value = CommitNumber(draft, value, min, max);
            if (!draft.editing)
            {
                draft.text = FormatNumber(value);
                draft.baseline = value;
                draft.editing = focused;
            }

            Event e = Event.current;
            bool enter = focused && e.type == EventType.KeyDown &&
                (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            bool escape = focused && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape;
            // Consume commit/cancel before TextField can interpret these as text input.
            if (enter || escape) e.Use();
            GUI.SetNextControlName(control);
            string edited = GUILayout.TextField(draft.text, 24, GUILayout.Width(72));
            bool focusedAfter = GUI.GetNameOfFocusedControl() == control;
            if (focusedAfter && !draft.editing) { draft.editing = true; draft.baseline = value; }
            if ((draft.editing || focusedAfter) && edited != draft.text)
            { draft.text = edited; draft.dirty = true; }
            if (enter || escape)
            {
                if (escape) draft.dirty = false;
                value = CommitNumber(draft, value, min, max);
                GUI.FocusControl(null);
            }
            return value;
        }

        private float Slider(string label, string key, float value, float min, float max,
            float? sliderMin = null, float? sliderMax = null, bool logarithmic = false)
        {
            GUILayout.BeginHorizontal(GUILayout.Width(ContentWidth));
            float labelWidth = Mathf.Min(108f, ContentWidth * 0.34f);
            float sliderWidth = Mathf.Max(1f, ContentWidth - labelWidth - 72f - 15f);
            GUILayout.Label(label, GUILayout.Width(labelWidth));
            // Keep coarse slider ranges useful even when direct numeric input supports
            // much larger ranges. Log scale gives fine control across model sizes.
            float lo = Mathf.Min(sliderMin ?? min, value), hi = Mathf.Max(sliderMax ?? max, value);
            float shown = logarithmic ? Mathf.Log10(Mathf.Clamp(value, min, max)) : value;
            float changed = GUILayout.HorizontalSlider(shown,
                logarithmic ? Mathf.Log10(lo) : lo, logarithmic ? Mathf.Log10(hi) : hi,
                GUILayout.Width(sliderWidth));
            if (!Mathf.Approximately(shown, changed))
            {
                value = Mathf.Clamp(logarithmic ? Mathf.Pow(10f, changed) : changed, min, max);
                numericDrafts.Remove(key);
                GUI.FocusControl(null);
            }
            value = NumberField(key, value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }

        private Vector3 VectorSliders(string label, string key, Vector3 value, float min, float max,
            float? sliderMin = null, float? sliderMax = null)
        {
            BoundedLabel(label);
            value.x = Slider("X", key + ".x", value.x, min, max, sliderMin, sliderMax);
            value.y = Slider("Y", key + ".y", value.y, min, max, sliderMin, sliderMax);
            value.z = Slider("Z", key + ".z", value.z, min, max, sliderMin, sliderMax);
            return value;
        }
    }
}
