using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace BadWolfAlarm;

/// <summary>Best-effort dismissal without changing Windows security or power policy.</summary>
internal static class ScreenSaver
{
    private const uint SpiGetScreenSaverRunning = 0x0072;
    private const uint SpiGetScreenSaverSecure = 0x0076;
    private const uint SpiGetBlockSendInputResets = 0x1026;
    private const uint DesktopReadObjects = 0x0001;
    private const int UoiName = 2;
    private const uint WmClose = 0x0010;

    internal static bool CanRequestDismissal(bool enabled, bool running, bool? blocked, string? desktop) =>
        enabled && running && blocked == false &&
        (string.Equals(desktop, "Default", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(desktop, "Screen-saver", StringComparison.OrdinalIgnoreCase));

    internal static bool CanCloseWindow(bool? secure, bool sameSession, string? imagePath) =>
        secure == false && sameSession &&
        string.Equals(Path.GetExtension(imagePath), ".scr", StringComparison.OrdinalIgnoreCase);

    public static void TryDismiss(bool enabled)
    {
        if (!enabled) return;
        try
        {
            if (ReadFlag(SpiGetScreenSaverRunning) != true) return;
            var blocked = ReadFlag(SpiGetBlockSendInputResets);
            if (blocked != false) return;
            IntPtr desktop = OpenInputDesktop(0, false, DesktopReadObjects);
            if (desktop == IntPtr.Zero) return;
            try
            {
                var name = new StringBuilder(256);
                if (!GetUserObjectInformation(desktop, UoiName, name, (uint)(name.Capacity * sizeof(char)), out _))
                    return;
                if (!CanRequestDismissal(enabled, ReadFlag(SpiGetScreenSaverRunning) == true, blocked, name.ToString()))
                    return;

                // Only an explicitly non-password-protected saver can receive a close
                // request, and only its visible .scr windows in our Windows session.
                // Secure savers get at most ordinary mouse movement, if Windows permits it.
                var secure = ReadFlag(SpiGetScreenSaverSecure);
                if (secure == false && TryCloseSaverWindows(desktop)) return;
                if (ReadFlag(SpiGetScreenSaverRunning) != true) return;
                if (ReadFlag(SpiGetBlockSendInputResets) != false) return;

                var inputs = new[] { Movement(16), Movement(-16) };
                SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
            }
            finally { CloseDesktop(desktop); }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Screen saver dismissal unavailable: " + ex.GetType().Name);
        }
    }

    private static bool TryCloseSaverWindows(IntPtr desktop)
    {
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        bool posted = false;
        EnumDesktopWindows(desktop, (window, _) =>
        {
            try
            {
                if (!IsWindowVisible(window)) return true;
                GetWindowThreadProcessId(window, out uint pid);
                if (pid == 0 || pid == current.Id) return true;
                using var owner = Process.GetProcessById((int)pid);
                if (!CanCloseWindow(ReadFlag(SpiGetScreenSaverSecure), owner.SessionId == session,
                    owner.MainModule?.FileName)) return true;
                if (ReadFlag(SpiGetScreenSaverRunning) != true || ReadFlag(SpiGetBlockSendInputResets) != false)
                    return false;
                GetWindowThreadProcessId(window, out uint currentPid);
                if (currentPid == pid && PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero))
                    posted = true;
            }
            catch { /* An inaccessible or exited window is not a valid target. */ }
            return true;
        }, IntPtr.Zero);
        return posted;
    }

    private static bool? ReadFlag(uint action) =>
        SystemParametersInfo(action, 0, out bool value, 0) ? value : null;

    private static Input Movement(int dx) => new()
    {
        Type = 0, // INPUT_MOUSE
        Mouse = new MouseInput { Dx = dx, Flags = 0x0001 | 0x2000 }
    };

    // MOUSEINPUT is the largest member of the native INPUT union on both x86 and x64.
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool EnumWindowProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint desiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, uint length, out uint required);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDesktopWindows(IntPtr desktop, EnumWindowProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int inputSize);
}
