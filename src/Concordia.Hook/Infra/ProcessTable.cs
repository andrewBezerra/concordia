using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Concordia.Hook.Infra;

/// <summary>
/// One process as the cleanup sees it. <see cref="StartToken"/> is an opaque, per-OS start time: it tells a
/// parent from a later process that reused its id, and a process from the one that replaced it before a kill.
/// </summary>
internal sealed record ProcessSnapshot(
    int Pid,
    int ParentPid,
    long StartToken,
    string Name,
    string CommandLine,
    IReadOnlyList<string> Environment,
    string? Cwd = null);

/// <summary>
/// Reads every process of the current user that the OS lets it read: parent, start time, command line and
/// environment. Windows reads the process environment block, Linux <c>/proc</c>, macOS <c>KERN_PROCARGS2</c>.
/// A process it cannot read is left out, so it can never be killed.
/// </summary>
internal static partial class ProcessTable
{
    private const int MaxEnvironmentBytes = 1 << 20;

    public static List<ProcessSnapshot> Capture()
    {
        var result = new List<ProcessSnapshot>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (Read(process.Id, process.ProcessName) is { } snapshot) result.Add(snapshot);
                }
                catch (Exception ex) when (IsUnreadable(ex))
                {
                    // Gone, or not ours to read.
                }
            }
        }

        return result;
    }

    /// <summary>The same process, read again: null when it exited or its id now belongs to another one.</summary>
    public static ProcessSnapshot? Reread(ProcessSnapshot snapshot)
    {
        try
        {
            var again = Read(snapshot.Pid, snapshot.Name);
            return again is not null && again.StartToken == snapshot.StartToken ? again : null;
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    private static ProcessSnapshot? Read(int pid, string name)
    {
        if (OperatingSystem.IsWindows()) return Windows.Read(pid, name);
        if (OperatingSystem.IsLinux()) return Linux.Read(pid, name);
        if (OperatingSystem.IsMacOS()) return MacOs.Read(pid, name);
        return null;
    }

    /// <summary>The process exited, belongs to someone else, or reported something this reader does not parse.</summary>
    private static bool IsUnreadable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception
            or FormatException or ArgumentException or IndexOutOfRangeException or OverflowException;

    private static List<string> SplitNul(ReadOnlySpan<char> text)
    {
        var parts = new List<string>();
        foreach (var range in text.Split('\0'))
        {
            var part = text[range];
            if (part.Length > 0) parts.Add(part.ToString());
        }

        return parts;
    }

    private static partial class Windows
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint ProcessVmRead = 0x0010;

        // x64 and arm64 layouts (the hook only ships 64-bit binaries).
        private const int PebProcessParameters = 0x20;
        private const int ParamsCurrentDirectory = 0x38;
        private const int ParamsCommandLine = 0x70;
        private const int ParamsEnvironment = 0x80;
        private const int ParamsEnvironmentSize = 0x3F0;
        private const int ParamsBytes = 0x400;

        public static ProcessSnapshot? Read(int pid, string name)
        {
            if (!System.Environment.Is64BitProcess || pid <= 4) return null;

            var handle = OpenProcess(ProcessQueryLimitedInformation | ProcessVmRead, false, (uint)pid);
            if (handle == 0) return null;
            try
            {
                if (NtQueryInformationProcess(handle, 0, out var basic, Marshal.SizeOf<ProcessBasicInformation>(), out _) != 0) return null;
                if (!GetProcessTimes(handle, out var created, out _, out _, out _)) return null;

                var parameters = ReadPointer(handle, basic.PebBaseAddress + PebProcessParameters);
                if (parameters == 0) return null;

                var block = ReadBytes(handle, parameters, ParamsBytes);
                if (block is null) return null;

                var commandLength = BitConverter.ToUInt16(block, ParamsCommandLine);
                var commandBuffer = (nint)BitConverter.ToInt64(block, ParamsCommandLine + 8);
                var environment = (nint)BitConverter.ToInt64(block, ParamsEnvironment);
                var environmentSize = BitConverter.ToInt64(block, ParamsEnvironmentSize);

                var commandLine = commandLength > 0 && ReadBytes(handle, commandBuffer, commandLength) is { } command
                    ? Encoding.Unicode.GetString(command)
                    : string.Empty;

                var cwdLength = BitConverter.ToUInt16(block, ParamsCurrentDirectory);
                var cwdBuffer = (nint)BitConverter.ToInt64(block, ParamsCurrentDirectory + 8);
                var cwd = cwdLength > 0 && ReadBytes(handle, cwdBuffer, cwdLength) is { } cwdBytes
                    ? Encoding.Unicode.GetString(cwdBytes)
                    : null;

                List<string> variables = [];
                if (environment != 0 && environmentSize is > 0 and <= MaxEnvironmentBytes &&
                    ReadBytes(handle, environment, (int)environmentSize) is { } env)
                {
                    variables = SplitNul(Encoding.Unicode.GetString(env));
                }

                return new ProcessSnapshot(pid, (int)basic.InheritedFromUniqueProcessId, created, name, commandLine, variables, cwd);
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        private static nint ReadPointer(nint handle, nint address) =>
            ReadBytes(handle, address, 8) is { } bytes ? (nint)BitConverter.ToInt64(bytes) : 0;

        private static unsafe byte[]? ReadBytes(nint handle, nint address, int count)
        {
            if (address == 0 || count <= 0) return null;
            var buffer = new byte[count];
            fixed (byte* pointer = buffer)
            {
                return ReadProcessMemory(handle, address, pointer, (nuint)count, out var read) && read == (nuint)count ? buffer : null;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessBasicInformation
        {
            public nint ExitStatus;
            public nint PebBaseAddress;
            public nint AffinityMask;
            public nint BasePriority;
            public nint UniqueProcessId;
            public nint InheritedFromUniqueProcessId;
        }

        [LibraryImport("kernel32.dll")]
        private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseHandle(nint handle);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetProcessTimes(nint handle, out long creation, out long exit, out long kernel, out long user);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static unsafe partial bool ReadProcessMemory(nint handle, nint address, byte* buffer, nuint size, out nuint read);

        [LibraryImport("ntdll.dll")]
        private static partial int NtQueryInformationProcess(nint handle, int infoClass, out ProcessBasicInformation info, int length, out int returned);
    }

    private static class Linux
    {
        public static ProcessSnapshot? Read(int pid, string name)
        {
            var dir = $"/proc/{pid}";
            var stat = File.ReadAllText($"{dir}/stat");

            // The name in parentheses may hold spaces and parentheses: fields restart after the last ')'.
            var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            var parent = int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture);
            var start = long.Parse(fields[19], System.Globalization.CultureInfo.InvariantCulture);

            var commandLine = string.Join(' ', SplitNul(Encoding.UTF8.GetString(File.ReadAllBytes($"{dir}/cmdline"))));
            var environment = SplitNul(Encoding.UTF8.GetString(File.ReadAllBytes($"{dir}/environ")));
            string? cwd = null;
            try
            {
                cwd = File.ResolveLinkTarget($"{dir}/cwd", returnFinalTarget: false)?.FullName;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not readable: the worktree rules then fall back to the command line.
            }

            return new ProcessSnapshot(pid, parent, start, name, commandLine, environment, cwd);
        }
    }

    private static partial class MacOs
    {
        private const int CtlKern = 1;
        private const int KernArgMax = 8;
        private const int KernProcArgs2 = 49;
        private const int ProcPidTbsdInfo = 3;
        private const int BsdInfoSize = 136;

        public static unsafe ProcessSnapshot? Read(int pid, string name)
        {
            var info = new byte[BsdInfoSize];
            fixed (byte* pointer = info)
            {
                if (proc_pidinfo(pid, ProcPidTbsdInfo, 0, pointer, BsdInfoSize) != BsdInfoSize) return null;
            }

            var parent = BitConverter.ToInt32(info, 16);
            var start = BitConverter.ToInt64(info, 120) * 1_000_000 + BitConverter.ToInt64(info, 128);

            int argMax;
            nuint size = sizeof(int);
            int* argMaxName = stackalloc int[] { CtlKern, KernArgMax };
            if (sysctl(argMaxName, 2, &argMax, &size, null, 0) != 0 || argMax <= 0) return null;

            var buffer = new byte[Math.Min(argMax, MaxEnvironmentBytes)];
            size = (nuint)buffer.Length;
            int* argsName = stackalloc int[] { CtlKern, KernProcArgs2, pid };
            fixed (byte* pointer = buffer)
            {
                if (sysctl(argsName, 3, pointer, &size, null, 0) != 0) return null;
            }

            // argc, the executable path, padding, argv[argc], then the environment.
            var argc = BitConverter.ToInt32(buffer, 0);
            var strings = SplitNul(Encoding.UTF8.GetString(buffer, sizeof(int), (int)size - sizeof(int)));
            if (strings.Count == 0) return null;
            var arguments = strings.Skip(1).Take(argc).ToList();
            var environment = strings.Skip(1 + argc).ToList();
            return new ProcessSnapshot(pid, parent, start, name, string.Join(' ', arguments), environment);
        }

        [LibraryImport("libc")]
        private static unsafe partial int proc_pidinfo(int pid, int flavor, ulong arg, byte* buffer, int size);

        [LibraryImport("libc")]
        private static unsafe partial int sysctl(int* name, uint length, void* oldValue, nuint* oldLength, void* newValue, nuint newLength);
    }
}
