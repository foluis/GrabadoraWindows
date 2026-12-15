using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Captura.DotNet;

// If the app crashes, Windows must stop the screen capture as well.
internal sealed class CaptureJob : IDisposable
{
    private readonly SafeFileHandle handle = CreateJobObjectW(0, null);

    public void Attach(Process process)
    {
        const int extendedLimitInformation = 9;
        const uint killOnJobClose = 0x2000;
        var limits = new ExtendedLimits { LimitFlags = killOnJobClose };
        if (handle.IsInvalid ||
            !SetInformationJobObject(handle, extendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimits>()) ||
            !AssignProcessToJobObject(handle, process.SafeHandle))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Dispose() => handle.Dispose();

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, including the basic limits and IO_COUNTERS.
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long ProcessTime, JobTime;
        public uint LimitFlags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint Priority, SchedulingClass;
        public ulong Reads, Writes, Other, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits limits, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
