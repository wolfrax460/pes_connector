using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PesConnector.Platform;

/// <summary>
/// Opt-in local keyboard capture for the guest control map. It reads key names only for bound
/// keys, holds them in memory, and never writes keystrokes, text or logs. It does not swallow
/// keys, so Moonlight keeps working. The hook is removed when the room is left or the app exits.
/// </summary>
internal sealed class GlobalKeyCapture : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private readonly HashSet<string> bound = new(StringComparer.Ordinal);
    private readonly HashSet<string> pressed = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly LowLevelKeyboardProc callback;
    private IntPtr hook;
    private int disposed;

    public event EventHandler? Changed;

    public bool Active => hook != IntPtr.Zero;

    public GlobalKeyCapture()
    {
        callback = OnKey;
        hook = SetWindowsHookEx(WhKeyboardLl, callback, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The keyboard hook could not be installed.");
    }

    public void SetBoundKeys(IEnumerable<string> keys)
    {
        lock (gate)
        {
            bound.Clear();
            foreach (var key in keys) bound.Add(key);
            pressed.Clear();
        }
    }

    public string[] Snapshot()
    {
        lock (gate) return pressed.ToArray();
    }

    public void ReleaseAll()
    {
        lock (gate) pressed.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var message = wParam.ToInt32();
            var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            var name = ((Keys)data.VkCode).ToString();
            var down = message is WmKeyDown or WmSysKeyDown;
            var up = message is WmKeyUp or WmSysKeyUp;
            if ((down || up) && IsBound(name))
            {
                var changed = false;
                lock (gate)
                {
                    changed = down ? pressed.Add(name) : pressed.Remove(name);
                }

                if (changed) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        // Never swallow a key: the guest still needs normal Windows and Moonlight input.
        return CallNextHookEx(hook, code, wParam, lParam);
    }

    private bool IsBound(string name)
    {
        lock (gate) return bound.Contains(name);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        if (hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        lock (gate) pressed.Clear();
    }

    private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
