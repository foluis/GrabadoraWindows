using System.Runtime.InteropServices;
using System.Text;

namespace Captura.DotNet;

// Do not look up a replacement by title or by monitor index after a pause.
internal sealed record CaptureSourceInfo(string Name, int Width, int Height, uint ProcessId = 0, uint ThreadId = 0)
{
    public static CaptureSourceInfo Read(VideoTarget target)
    {
        if (target.Mode == CaptureMode.Window)
        {
            const int ExtendedFrameBounds = 9;
            var window = target.Handle;
            var thread = GetWindowThreadProcessId(window, out var process);
            var name = new StringBuilder(256);
            if (thread == 0 || process == 0 || !IsWindowVisible(window) || IsIconic(window) ||
                GetClassNameW(window, name, name.Capacity) == 0 ||
                (DwmGetWindowAttribute(window, ExtendedFrameBounds, out var bounds, Marshal.SizeOf<Rect>()) != 0 &&
                 !GetWindowRect(window, out bounds)) ||
                bounds.Width <= 0 || bounds.Height <= 0)
                throw new IOException("La ventana seleccionada ya no está disponible o está minimizada.");

            return new CaptureSourceInfo(name.ToString(), bounds.Width, bounds.Height, process, thread);
        }

        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(target.Handle, ref monitor) ||
            monitor.Bounds.Width - target.Left <= target.Right || monitor.Bounds.Height - target.Top <= target.Bottom)
            throw new IOException("La pantalla o el área seleccionada ya no está disponible.");

        return new CaptureSourceInfo(monitor.Device, monitor.Bounds.Width, monitor.Bounds.Height);
    }

    public void Validate(VideoTarget target)
    {
        var current = Read(target);
        if (target.Mode == CaptureMode.Window)
        {
            // gfxcapture keeps the original canvas if the same window was resized.
            if (ProcessId != current.ProcessId || ThreadId != current.ThreadId || Name != current.Name)
                throw new IOException("La ventana seleccionada cambió durante la pausa.");
        }
        else if (current != this)
            throw new IOException("La pantalla seleccionada o su resolución cambió durante la pausa.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint handle, StringBuilder name, int size);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint handle);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint handle, out Rect bounds);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint handle, int attribute, out Rect value, int size);
}
