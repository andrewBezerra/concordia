using System.Runtime.InteropServices;

namespace Concordia.Hook.Infra;

/// <summary>
/// Which process serves a worktree's <c>git fsmonitor--daemon</c>. The daemon names neither its worktree in its
/// command line nor in its working directory (it moves to the home folder), but on Windows it listens on a named
/// pipe built from the worktree's git directory, and the pipe tells its server's process id.
/// </summary>
internal static partial class FsmonitorPipe
{
    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private static readonly nint InvalidHandle = -1;

    /// <summary>Git's pipe name: <c>\\.\pipe\</c>, then the git directory with the drive colon as <c>_</c> and backslashes.</summary>
    public static string PipeName(string absoluteGitDir)
    {
        var path = absoluteGitDir.Trim().Replace('/', '\\');
        if (path.Length >= 2 && path[1] == ':') path = $"{path[0]}_{path[2..]}";
        return $@"\\.\pipe\{path.TrimEnd('\\')}\fsmonitor--daemon.ipc";
    }

    /// <summary>The daemon's process id, or null when none listens (or not on Windows).</summary>
    public static int? ServerPid(string absoluteGitDir)
    {
        if (!OperatingSystem.IsWindows()) return null;

        var handle = CreateFileW(PipeName(absoluteGitDir), GenericRead, 0, 0, OpenExisting, 0, 0);
        if (handle == InvalidHandle) return null;
        try
        {
            return GetNamedPipeServerProcessId(handle, out var pid) ? (int)pid : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(nint pipe, out uint pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
