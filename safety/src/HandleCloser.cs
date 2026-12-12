using System.Runtime.InteropServices;
using System.Text;

namespace D2RLoader.App.Native;

/// <summary>
/// Closes the "DiabloII Check For Other Instances" event handle inside a running
/// D2R.exe. This is exactly what Shupershuff's loader does with handle64.exe, and
/// exactly what a user could do by hand in Process Explorer. No code is injected,
/// no memory is written, the executable is untouched.
/// </summary>
internal static class HandleCloser
{
    public const string InstanceEventName = "DiabloII Check For Other Instances";

    /// <summary>
    /// What the last sweep actually did. Logged by the launcher so a silent
    /// failure ("closed 0 handles") is visible instead of looking like a hang.
    /// </summary>
    public sealed record SweepReport(
        int Processes,
        int Candidates,
        int Closed,
        int OpenFailures,
        int NameFailures,
        int DuplicateFailures)
    {
        public static readonly SweepReport Empty = new(0, 0, 0, 0, 0, 0);

        public override string ToString() =>
            $"{Closed} closed, {Candidates} candidate(s) across {Processes} D2R process(es)" +
            (OpenFailures > 0 ? $", {OpenFailures} could not be opened" : "") +
            (NameFailures > 0 ? $", {NameFailures} unnamed" : "") +
            (DuplicateFailures > 0 ? $", {DuplicateFailures} refused" : "");
    }

    /// <summary>Result of the most recent <see cref="CloseInstanceCheckHandlesFor"/> call.</summary>
    public static SweepReport LastSweep { get; private set; } = SweepReport.Empty;

    /// <summary>Close every instance-check event owned by <paramref name="pid"/>.
    /// Returns the number of handles closed.</summary>
    public static int CloseInstanceCheckHandles(int pid) =>
        CloseInstanceCheckHandlesFor(new[] { pid });

    /// <summary>
    /// Close the instance-check event in EVERY running D2R process, exactly the
    /// way Shupershuff's loader runs <c>handle64 -a -p D2R.exe</c>. Closing only
    /// the new process's handle is not enough: the already-running client still
    /// owns the event, so the next client cannot create its own copy and refuses
    /// to start. That is why "the second game only starts after the first closes".
    /// Returns the number of handles closed across all processes.
    /// </summary>
    public static int CloseInstanceCheckHandlesEverywhere()
    {
        var pids = new List<int>();
        foreach (var proc in System.Diagnostics.Process.GetProcessesByName("D2R"))
        {
            try { pids.Add(proc.Id); } catch { /* process vanished */ }
            finally { proc.Dispose(); }
        }
        return CloseInstanceCheckHandlesFor(pids);
    }

    /// <summary>
    /// Close the instance-check event in the given set of processes. Handles are
    /// enumerated once and each process is opened once, so this is cheap even
    /// with a dozen clients running.
    /// </summary>
    public static int CloseInstanceCheckHandlesFor(IEnumerable<int> pids)
    {
        ushort eventTypeIndex = ProbeEventTypeIndex();
        if (eventTypeIndex == 0)
        {
            LastSweep = SweepReport.Empty;
            return 0;
        }

        var targets = new HashSet<int>(pids);
        if (targets.Count == 0)
        {
            LastSweep = SweepReport.Empty;
            return 0;
        }

        // Snapshot only the candidate handles up front; the table can be large.
        var candidates = new List<NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX>();
        foreach (var entry in EnumerateHandles())
        {
            if (entry.ObjectTypeIndex != eventTypeIndex) continue;
            if (!targets.Contains((int)entry.UniqueProcessId)) continue;
            candidates.Add(entry);
        }

        var opened = new Dictionary<int, IntPtr>();
        int closed = 0, openFailures = 0, nameFailures = 0, duplicateFailures = 0;
        try
        {
            foreach (var entry in candidates)
            {
                int pid = (int)entry.UniqueProcessId;
                if (!opened.TryGetValue(pid, out IntPtr proc))
                {
                    proc = NativeMethods.OpenProcess(
                        NativeMethods.PROCESS_DUP_HANDLE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
                        false, (uint)pid);
                    opened[pid] = proc;
                    if (proc == IntPtr.Zero) openFailures++;
                }
                if (proc == IntPtr.Zero) continue;

                string? name = QueryObjectName(proc, entry.HandleValue);
                if (name is null) { nameFailures++; continue; }
                if (!name.Contains("Check For Other Instances", StringComparison.OrdinalIgnoreCase))
                    continue;

                // DUPLICATE_CLOSE_SOURCE closes the handle in the source process,
                // but it ALSO creates a copy in ours. That copy has to be closed
                // or this process keeps the named event object alive forever, and
                // every later D2R sees "another instance is running" and exits on
                // startup. That leak is why only the first game would ever load.
                int st = NativeMethods.NtDuplicateObject(proc, entry.HandleValue,
                    NativeMethods.GetCurrentProcess(), out IntPtr copy,
                    0, 0, NativeMethods.DUPLICATE_CLOSE_SOURCE);
                if (copy != IntPtr.Zero) NativeMethods.CloseHandle(copy);
                if (st >= 0) closed++;
                else duplicateFailures++;
            }
        }
        finally
        {
            foreach (var h in opened.Values)
                if (h != IntPtr.Zero) NativeMethods.CloseHandle(h);
        }

        LastSweep = new SweepReport(targets.Count, candidates.Count, closed,
            openFailures, nameFailures, duplicateFailures);
        return closed;
    }

    /// <summary>Read the name of the instance-check event without closing it.
    /// Used to tell "already multiplexed" from "still locked".</summary>
    public static bool HasInstanceCheckHandle(int pid)
    {
        ushort eventTypeIndex = ProbeEventTypeIndex();
        if (eventTypeIndex == 0) return false;

        IntPtr proc = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_DUP_HANDLE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
            false, (uint)pid);
        if (proc == IntPtr.Zero) return false;

        try
        {
            foreach (var entry in EnumerateHandles())
            {
                if ((int)entry.UniqueProcessId != pid) continue;
                if (entry.ObjectTypeIndex != eventTypeIndex) continue;
                string? name = QueryObjectName(proc, entry.HandleValue);
                if (name is not null &&
                    name.Contains("Check For Other Instances", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        finally
        {
            NativeMethods.CloseHandle(proc);
        }
        return false;
    }

    // ------------------------------------------------------------------ internals

    private static ushort _cachedEventTypeIndex;

    /// <summary>
    /// Learn the kernel's type index for "Event" once, by creating a private event
    /// and looking up its own handle. Avoids querying the type of thousands of
    /// foreign handles (some of which block indefinitely).
    /// </summary>
    private static ushort ProbeEventTypeIndex()
    {
        if (_cachedEventTypeIndex != 0) return _cachedEventTypeIndex;

        string probeName = "D2RLoader_TypeProbe_" + Guid.NewGuid().ToString("N");
        IntPtr evt = NativeMethods.CreateEvent(IntPtr.Zero, false, false, probeName);
        if (evt == IntPtr.Zero) return 0;

        try
        {
            int myPid = Environment.ProcessId;
            foreach (var entry in EnumerateHandles())
            {
                if ((int)entry.UniqueProcessId != myPid) continue;
                if (entry.HandleValue != evt) continue;
                _cachedEventTypeIndex = entry.ObjectTypeIndex;
                break;
            }
        }
        finally
        {
            NativeMethods.CloseHandle(evt);
        }
        return _cachedEventTypeIndex;
    }

    private static System.Collections.Generic.List<NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX>
        EnumerateHandles()
    {
        var result = new System.Collections.Generic.List<NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX>(4096);
        int size = 1024 * 1024;
        IntPtr buffer = IntPtr.Zero;

        try
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                buffer = Marshal.AllocHGlobal(size);
                int status = NativeMethods.NtQuerySystemInformation(
                    NativeMethods.SystemExtendedHandleInformation, buffer, size, out int needed);

                if (status == unchecked((int)0xC0000004)) // STATUS_INFO_LENGTH_MISMATCH
                {
                    Marshal.FreeHGlobal(buffer);
                    buffer = IntPtr.Zero;
                    size = Math.Max(size * 2, needed + 65536);
                    continue;
                }
                if (status < 0) return result;

                long count = Marshal.ReadIntPtr(buffer).ToInt64();
                int entrySize = Marshal.SizeOf<NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX>();
                IntPtr cursor = IntPtr.Add(buffer, IntPtr.Size * 2);

                for (long i = 0; i < count; i++)
                {
                    var entry = Marshal.PtrToStructure<NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX>(cursor);
                    result.Add(entry);
                    cursor = IntPtr.Add(cursor, entrySize);
                }
                return result;
            }
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    private static string? QueryObjectName(IntPtr sourceProcess, IntPtr handleValue)
    {
        // Duplicate into our process with query rights, then ask ntdll for the name.
        if (!NativeMethods.DuplicateHandle(sourceProcess, handleValue,
                NativeMethods.GetCurrentProcess(), out IntPtr local,
                0, false, NativeMethods.DUPLICATE_SAME_ACCESS))
            return null;

        IntPtr buf = IntPtr.Zero;
        try
        {
            int size = 2048;
            buf = Marshal.AllocHGlobal(size);
            int st = NativeMethods.NtQueryObject(local, NativeMethods.ObjectNameInformation,
                buf, size, out int needed);
            if (st < 0) return null;

            var us = Marshal.PtrToStructure<NativeMethods.UNICODE_STRING>(buf);
            if (us.Buffer == IntPtr.Zero || us.Length == 0) return null;
            return Marshal.PtrToStringUni(us.Buffer, us.Length / 2);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            NativeMethods.CloseHandle(local);
        }
    }
}
