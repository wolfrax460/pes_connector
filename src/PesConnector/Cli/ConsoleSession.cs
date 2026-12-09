using System.Runtime.InteropServices;
using System.Text;

namespace PesConnector.Cli;

/// <summary>
/// The app is a windowed executable, so it starts with no console of its own.
/// Headless modes attach to the caller's console, or open one when started directly.
/// Redirection is left alone: an inherited file or pipe handle already works.
/// </summary>
internal static class ConsoleSession
{
    private const int StdOutputHandle = -11;
    private const int AttachParentProcess = -1;
    private static readonly IntPtr InvalidHandle = new(-1);
    private static readonly UTF8Encoding Utf8 = new(false);

    public static void Attach()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (HasInheritedOutput()) return;
        if (!AttachConsole(AttachParentProcess) && !AllocConsole()) return;

        Console.SetOut(TextWriter.Synchronized(
            new StreamWriter(Console.OpenStandardOutput(), Utf8) { AutoFlush = true }));
        Console.SetError(TextWriter.Synchronized(
            new StreamWriter(Console.OpenStandardError(), Utf8) { AutoFlush = true }));
    }

    private static bool HasInheritedOutput()
    {
        var handle = GetStdHandle(StdOutputHandle);
        return handle != IntPtr.Zero && handle != InvalidHandle;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int handle);
}
