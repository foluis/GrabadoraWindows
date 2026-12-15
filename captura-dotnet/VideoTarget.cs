namespace Captura.DotNet;

public enum CaptureMode { Audio, Area, Window, Monitor }
public enum VideoFormat { Mkv, Mp4 }

// Area uses the monitor handle and physical pixels to remove from each edge.
public sealed record VideoTarget(CaptureMode Mode, nint Handle,
    int Left = 0, int Top = 0, int Right = 0, int Bottom = 0);
