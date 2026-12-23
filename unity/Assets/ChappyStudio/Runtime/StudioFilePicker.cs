using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ChappyStudio
{
    internal static class StudioFilePicker
    {
        public static string ChooseModel(bool character)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanelWithFilters(character ? "Choose character" : "Choose room", "",
                character ? new[] { "Character model", "vrm,glb" } : new[] { "Room model", "glb" });
#else
            if (Application.platform != RuntimePlatform.WindowsPlayer)
                throw new PlatformNotSupportedException("Use the model path field on this platform.");
            return ChooseWindows(character);
#endif
        }

        // Standard Windows OPENFILENAMEW dialog; no external package or shell process.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public uint size;
            public IntPtr owner, instance, filter, customFilter;
            public uint maxCustomFilter, filterIndex;
            public IntPtr file;
            public uint maxFile;
            public IntPtr fileTitle;
            public uint maxFileTitle;
            public IntPtr initialDirectory, title;
            public uint flags;
            public ushort fileOffset, extensionOffset;
            public IntPtr defaultExtension, customData, hook, templateName, reserved;
            public uint reservedInt, flagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetOpenFileNameW(ref OpenFileName details);

        [DllImport("comdlg32.dll", ExactSpelling = true)]
        private static extern uint CommDlgExtendedError();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetActiveWindow();

        private static string ChooseWindows(bool character)
        {
            const int maxChars = 32768;
            IntPtr file = IntPtr.Zero, filter = IntPtr.Zero, title = IntPtr.Zero;
            try
            {
                file = Marshal.AllocHGlobal(maxChars * sizeof(char));
                Marshal.WriteInt16(file, 0);
                filter = Marshal.StringToHGlobalUni(character ? "Character model (*.vrm;*.glb)\0*.vrm;*.glb\0\0" : "Room model (*.glb)\0*.glb\0\0");
                title = Marshal.StringToHGlobalUni(character ? "Choose character" : "Choose room");
                var details = new OpenFileName
                {
                    size = (uint)Marshal.SizeOf(typeof(OpenFileName)), owner = GetActiveWindow(), filter = filter,
                    file = file, maxFile = maxChars, title = title, filterIndex = 1,
                    // EXPLORER | FILEMUSTEXIST | PATHMUSTEXIST | NOCHANGEDIR | HIDEREADONLY
                    flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 | 0x00000004
                };
                if (GetOpenFileNameW(ref details)) return Marshal.PtrToStringUni(file);
                uint error = CommDlgExtendedError();
                if (error != 0) throw new InvalidOperationException("Windows file dialog error 0x" + error.ToString("X"));
                return null; // User canceled; preserve the current scene and path.
            }
            finally
            {
                if (file != IntPtr.Zero) Marshal.FreeHGlobal(file);
                if (filter != IntPtr.Zero) Marshal.FreeHGlobal(filter);
                if (title != IntPtr.Zero) Marshal.FreeHGlobal(title);
            }
        }
    }
}
