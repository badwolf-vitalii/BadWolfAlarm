using System;
using System.Runtime.InteropServices;

namespace BadWolfAlarm;

internal sealed class WakeTimer : IDisposable
{
    private readonly IntPtr _handle = CreateWaitableTimer(IntPtr.Zero, false, null);
    private DateTimeOffset? _scheduled;
    private bool _armed;
    public string Status { get; private set; } = "Wake timer not scheduled";

    public void Schedule(DateTimeOffset? due, bool enabled)
    {
        if (!enabled) due = null;
        if (_armed && _scheduled == due) return;
        _scheduled = due;
        _armed = true;
        if (_handle == IntPtr.Zero) { Status = "Wake timer unavailable"; return; }
        CancelWaitableTimer(_handle);
        if (due is null) { Status = enabled ? "No wake timer needed" : "Wake timer disabled"; return; }
        long fileTime = due.Value.UtcDateTime.ToFileTimeUtc();
        // Windows may return success but ERROR_NOT_SUPPORTED when resume is unavailable.
        Marshal.SetLastPInvokeError(0);
        bool ok = SetWaitableTimer(_handle, ref fileTime, 0, IntPtr.Zero, IntPtr.Zero, true);
        int error = Marshal.GetLastPInvokeError();
        Status = !ok || error == 50 ? "Wake not supported or blocked by Windows" :
            "Wake timer armed (subject to Windows power policy)";
    }
    public void Dispose()
    {
        if (_handle != IntPtr.Zero) { CancelWaitableTimer(_handle); CloseHandle(_handle); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimer(IntPtr attributes, bool manualReset, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period,
        IntPtr completion, IntPtr arg, [MarshalAs(UnmanagedType.Bool)] bool resume);
    [DllImport("kernel32.dll")]
    private static extern bool CancelWaitableTimer(IntPtr timer);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
    public static void KeepAwake(bool active) =>
        SetThreadExecutionState(active ? 0x80000003u : 0x80000000u);
}
