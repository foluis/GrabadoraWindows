using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Captura.DotNet;

// One video-only Matroska per active interval. Reuse the selected source on resume
// and copy every video track into the final container without re-encoding.
internal sealed class ScreenVideo : IDisposable
{
    private readonly VideoTarget target;
    private readonly VideoFormat format;
    private readonly string executable;
    private readonly CaptureSourceInfo sourceInfo;
    private readonly string prefix;
    private readonly List<(string Path, TimeSpan Duration)> segments = [];
    private string? videoPath;
    private long startedAt;
    private Process? capture;
    private CaptureJob? job;
    private Task<string>? diagnostics;

    public ScreenVideo(string folder, VideoTarget target, VideoFormat format)
    {
        if (target.Handle == 0 || target.Mode is not (CaptureMode.Area or CaptureMode.Monitor or CaptureMode.Window))
            throw new ArgumentException("Elige una pantalla, una ventana o un área válida.");
        if (target.Left < 0 || target.Top < 0 || target.Right < 0 || target.Bottom < 0)
            throw new ArgumentException("El área debe estar dentro de una pantalla.");

        this.target = target;
        this.format = format;
        executable = FindEncoder();
        sourceInfo = CaptureSourceInfo.Read(target);
        // The concat demuxer's safe mode only accepts relative names without a leading dot.
        prefix = Path.Combine(folder, $"grabadora-{Guid.NewGuid():N}");
    }

    private static string FindEncoder()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");
        if (File.Exists(file))
            return file;

        // Source builds can use an existing installation, without searching the working directory.
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var path = directory.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(path))
                continue;
            file = Path.Combine(path, "ffmpeg.exe");
            if (File.Exists(file))
                return file;
        }
        throw new FileNotFoundException("Falta FFmpeg para grabar video. Reinstala Grabadora Windows o usa solo audio.");
    }

    public Task Completion { get; private set; } = Task.CompletedTask;
    public string? Error { get; private set; }

    private string[] CaptureArguments(long audioStart, string videoPath)
    {
        var lossless = format == VideoFormat.Mkv;
        var fps = lossless ? "15" : "30";
        var source = target.Mode == CaptureMode.Window
            ? $"hwnd={(nuint)target.Handle}:capture_border=1:width={sourceInfo.Width}:height={sourceInfo.Height}:resize_mode=crop"
            : $"hmonitor={(nuint)target.Handle}";
        if (target.Mode == CaptureMode.Area)
            source += $":crop_left={target.Left}:crop_top={target.Top}:crop_right={target.Right}:crop_bottom={target.Bottom}";

        // gfxcapture rebases the compositor's timestamps at its first frame. Account
        // once for encoder startup, then keep the original monotonic deltas even if
        // the Windows clock changes. CFR fills the leading gap with the first frame.
        var origin = DateTimeOffset.UtcNow - Stopwatch.GetElapsedTime(audioStart);
        var epoch = (origin.ToUnixTimeMilliseconds() / 1000m).ToString(CultureInfo.InvariantCulture);
        var graph = $"gfxcapture={source}:max_framerate={fps}:display_border=1:scale_mode=point," +
            $"setpts='PTS+if(eq(N,0),st(0,clip(time(0)-{epoch},0,10)/TB),ld(0))'," +
            "hwdownload,format=bgra," +
            (lossless ? "split=2[preview][rgb];[rgb]format=gbrp[original];[preview]" : "") +
            "pad=ceil(iw/2)*2:ceil(ih/2)*2:0:0,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p[compatible]";

        // Media Foundation uses the first video stream and can render VP9 RGB as
        // solid green. Players honoring the default flag can open the RGB original.
        string[] original = lossless
            ? ["-map", "[original]", "-c:v:1", "libvpx-vp9", "-lossless:v:1", "1",
                "-pix_fmt:v:1", "gbrp", "-colorspace:v:1", "rgb", "-deadline:v:1", "realtime",
                "-cpu-used:v:1", "6", "-row-mt:v:1", "1", "-tile-columns:v:1", "2",
                "-threads:v:1", "6", "-lag-in-frames:v:1", "0", "-g:v:1", "75",
                "-disposition:v:0", "0", "-disposition:v:1", "default"]
            : [];

        return ["-stdin", "-filter_complex", graph, "-an", "-map", "[compatible]", .. original,
            "-r", fps, "-fps_mode", "cfr", "-c:v:0", "libx264", "-preset:v:0", "veryfast", "-crf:v:0", "18",
            "-pix_fmt:v:0", "yuv420p", "-colorspace:v:0", "bt709", "-color_range:v:0", "tv",
            "-g:v:0", lossless ? "75" : "150", "-bf:v:0", "0",
            "-t", DualRecorder.MaximumDuration.TotalSeconds.ToString(CultureInfo.InvariantCulture), videoPath];
    }

    public void Start(long audioStart)
    {
        if (videoPath is not null || Error is not null)
            throw new InvalidOperationException(Error ?? "El video ya está en curso.");

        sourceInfo.Validate(target);
        startedAt = audioStart;
        videoPath = $"{prefix}-{segments.Count + 1}.video.mkv";
        try
        {
            job = new CaptureJob();
            capture = Launch(CaptureArguments(audioStart, videoPath));
            job.Attach(capture);
            diagnostics = ReadErrorsAsync(capture);
            Completion = capture.WaitForExitAsync();
        }
        catch
        {
            ReleaseCapture();
            throw;
        }
    }

    public async Task StopAsync(TimeSpan? duration = null)
    {
        // Start can fail before launching FFmpeg (closed window, disconnected monitor).
        // In that case earlier segments are still valid for a partial recording.
        if (videoPath is null)
        {
            if (segments.Count == 0)
                Error ??= "No se pudo iniciar el video.";
            return;
        }
        var activeTime = duration ?? Stopwatch.GetElapsedTime(startedAt);
        try
        {
            Error = await FinishAsync().ConfigureAwait(false);
            if (Error is null && activeTime > TimeSpan.Zero)
            {
                segments.Add((videoPath, activeTime));
                videoPath = null;
            }
            else
                Error = $"Tramo {segments.Count + 1}. {Error ?? "El video no tiene duración."}";
        }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException)
        {
            Error = $"Falló el cierre del tramo de video {segments.Count + 1}. {error.Message}";
        }
        finally { ReleaseCapture(); }
    }

    private async Task<string?> FinishAsync()
    {
        if (capture is null || diagnostics is null || videoPath is null)
            return "No se pudo iniciar el video.";

        if (!capture.HasExited)
        {
            try
            {
                await capture.StandardInput.WriteLineAsync("q").ConfigureAwait(false);
                await capture.StandardInput.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or InvalidOperationException)
            {
                // The window may already have closed. Check the actual exit status below.
            }
        }
        try
        {
            await Completion.WaitAsync(TimeSpan.FromSeconds(12)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Kill(capture);
            return "La captura de video no respondió al detenerse.";
        }

        var detail = await diagnostics.ConfigureAwait(false);
        return capture.ExitCode == 0 && File.Exists(videoPath) && new FileInfo(videoPath).Length > 0
            ? null
            : $"No se pudo capturar el video. {detail}".TrimEnd();
    }

    public async Task<string> MuxAsync(string audioPath, string outputBase, TimeSpan duration)
    {
        if (segments.Count == 0 || videoPath is not null || Error is not null)
            throw new InvalidOperationException(Error ?? "No hay una grabación de video terminada.");

        var mkv = format == VideoFormat.Mkv;
        var extension = mkv ? ".mkv" : ".mp4";
        var temp = prefix + ".mux" + extension;
        var manifest = prefix + ".ffconcat";
        var audioCodec = mkv ? (Path.GetExtension(audioPath).Equals(".flac", StringComparison.OrdinalIgnoreCase)
            ? "copy" : "flac") : "aac";
        string[] options = mkv
            ? ["-disposition:v:0", "0", "-disposition:v:1", "default",
                "-metadata:s:v:0", "title=Compatible con Media Player",
                "-metadata:s:v:1", "title=Original sin pérdida (RGB)"]
            : ["-b:a", "128k", "-movflags", "+faststart"];
        try
        {
            await File.WriteAllLinesAsync(manifest, ManifestLines()).ConfigureAwait(false);
            // Trim the video to the audio clock. Leave the entire audio stream intact.
            using var mux = Launch(["-nostdin", "-xerror", "-t", duration.TotalSeconds.ToString("F6", CultureInfo.InvariantCulture),
                "-f", "concat", "-safe", "1", "-i", manifest, "-i", audioPath,
                "-map", "0:v", "-map", "1:a:0", "-c:v", "copy", "-c:a", audioCodec, .. options,
                temp]);
            var errors = ReadErrorsAsync(mux);
            try
            {
                await mux.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(15)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                Kill(mux);
                throw new IOException("Se agotó el tiempo al unir el video y el audio.");
            }

            var error = await errors.ConfigureAwait(false);
            if (mux.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                throw new IOException($"No se pudo unir el video y el audio. {error}".TrimEnd());

            return RecordingName.MoveUnique(temp, outputBase + extension);
        }
        finally
        {
            Cleanup(manifest);
            Cleanup(temp);
        }
    }

    private IEnumerable<string> ManifestLines()
    {
        yield return "ffconcat version 1.0";
        foreach (var (path, duration) in segments)
        {
            // Only generated leaf names. Duration places the next segment on the
            // active audio timeline. Outpoint drops frames from FFmpeg shutdown.
            var seconds = duration.TotalSeconds.ToString("F6", CultureInfo.InvariantCulture);
            yield return $"file {Path.GetFileName(path)}";
            yield return $"duration {seconds}";
            yield return $"outpoint {seconds}";
        }
    }

    public string? KeepForRecovery(string outputBase)
    {
        // A failed final segment must not erase earlier successful ones. Renaming
        // them individually also works if the output volume has no space for a mux.
        var saved = new List<string>();
        for (var i = 0; i < segments.Count; i++)
        {
            var path = segments[i].Path;
            if (!File.Exists(path))
                continue;
            var suffix = segments.Count > 1 ? $"_{i + 1:D3}" : "";
            try { saved.Add(RecordingName.MoveUnique(path, $"{outputBase}_video{suffix}.mkv")); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { saved.Add(path); }
        }
        segments.Clear();
        return saved.Count == 0 ? null : string.Join(", ", saved);
    }

    private Process Launch(string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "-hide_banner", "-nostats", "-loglevel", "error", "-n",
                                      "-abort_on", "empty_output_stream" }.Concat(arguments))
            start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new IOException("No se pudo iniciar el codificador.");
    }

    private static async Task<string> ReadErrorsAsync(Process process)
    {
        // Continuously drain stderr but keep the message short for the desktop UI.
        string message = "";
        while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
            if (message.Length == 0 && !string.IsNullOrWhiteSpace(line))
                message = line[..Math.Min(300, line.Length)];
        return message;
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit(2000);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception) { }
    }

    private static void Cleanup(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void ReleaseCapture()
    {
        job?.Dispose();
        job = null;
        if (capture is not null)
        {
            Kill(capture);
            capture.Dispose();
            capture = null;
        }
        diagnostics = null;
        if (videoPath is not null)
        {
            Cleanup(videoPath);
            videoPath = null;
        }
    }

    public void Dispose()
    {
        ReleaseCapture();
        foreach (var (path, _) in segments)
            Cleanup(path);
        segments.Clear();
    }
}
