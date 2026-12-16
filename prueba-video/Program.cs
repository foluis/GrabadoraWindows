using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Captura.DotNet;
using NAudio.Wave;

namespace Prueba.Video;

// A borderless test pattern. Never enumerate windows or open real audio devices.
internal sealed class TestWindow : Form
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(3);
    private int position;
    private bool running = true;

    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        using var window = new TestWindow();
        Application.Run(window);
        return Environment.ExitCode;
    }

    private TestWindow()
    {
        Text = "Prueba de Grabadora Windows";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(641, 361);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(25, 72, 128);
        DoubleBuffered = true;
        Paint += (_, e) =>
        {
            e.Graphics.DrawString("Grabadora Windows · Prueba de video", Font, Brushes.White, 30, 130);
            e.Graphics.FillRectangle(Brushes.Gold, position, 190, 50, 16);
        };
        FormClosing += (_, e) => e.Cancel = running;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        using var timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += (_, _) => { position = (position + 6) % 590; Invalidate(); };
        timer.Start();
        try
        {
            var folder = Directory.CreateTempSubdirectory("Grabadora-Prueba-");
            try
            {
                CheckAudioClock(folder.FullName);
                await AudioPauseChecks.RunAsync(folder.FullName);
                await CheckAsync(folder.FullName, VideoFormat.Mkv);
                await CheckAsync(folder.FullName, VideoFormat.Mp4);
            }
            finally
            {
                foreach (var file in folder.GetFiles())
                    file.Delete();
                folder.Delete();
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            Environment.ExitCode = 1;
        }
        finally
        {
            running = false;
            Close();
        }
    }

    private static void CheckAudioClock(string folder)
    {
        // Simulate an endpoint running ahead of the shared clock with 10 ms packets.
        var origin = Stopwatch.GetTimestamp();
        var qpc = (long)((double)origin * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
        using var track = new WaveTrack(Path.Combine(folder, "reloj.wav"), new WaveFormat(48000, 16, 1),
            origin, syncToVideo: true);
        var packet = new byte[480 * 2];
        track.Write(packet, 0, 0, qpc);
        track.Write(packet, 0, 480, qpc + 100_000);
        track.Write(packet, 0, 960, qpc + 200_000);
        track.Write(packet, 0, 1440, qpc + 210_000);
        track.Write(packet, 0, 1920, qpc + 220_000);
        track.Write(packet, 0, 2400, qpc + 230_000);
        if (track.TotalFrames != 2879)
            throw new InvalidDataException("Falló la corrección del reloj de audio.");
    }

    private async Task CheckAsync(string folder, VideoFormat format)
    {
        var mkv = format == VideoFormat.Mkv;
        var fps = mkv ? 15 : 30;
        var output = Path.Combine(folder, "Prueba de video");
        using var video = new ScreenVideo(folder, new VideoTarget(CaptureMode.Window, Handle), format);
        var first = Color.FromArgb(25, 72, 128);
        var second = Color.FromArgb(165, 93, 35);
        var micPath = Path.Combine(folder, format + "-microfono.wav");
        var outputPath = Path.Combine(folder, format + "-salida.wav");
        var control = new RecordingControl();
        var previousSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        RecordingResult recording;
        var active = new Stopwatch();
        using (var mic = new WaveTrack(micPath, new WaveFormat(48000, 16, 1), 0, true))
        using (var speakers = new WaveTrack(outputPath, new WaveFormat(48000, 16, 2), 0, true))
        {
            BackColor = first;
            Refresh();
            // Count the actual active intervals, including encoder startup on a cold launch.
            active.Start();
            var capture = DualRecorder.CaptureSegmentsAsync(micPath, mic, outputPath, speakers, control,
                stop.Token, video, true, () => new AudioPauseChecks.TestSource(mic, 1),
                () => new AudioPauseChecks.TestSource(speakers, 2), previousSave.Task);
            try
            {
                await Task.Delay(Duration / 2);
                active.Stop();
                await control.TogglePauseAsync().WaitAsync(stop.Token);
                if (!control.IsPaused || !video.Completion.IsCompleted)
                    throw new IOException(video.Error ?? "No se detuvo el video al pausar.");
                BackColor = Color.Red;
                Refresh();
                var pausedAt = control.Elapsed;
                await Task.Delay(700);
                if (control.Elapsed != pausedAt)
                    throw new InvalidDataException("El contador avanzó durante la pausa de video.");
                BackColor = second;
                Refresh();
                active.Start();
                await control.TogglePauseAsync().WaitAsync(stop.Token);
                await Task.Delay(Duration / 2);
            }
            finally
            {
                active.Stop();
                stop.Cancel();
                try
                {
                    await control.CaptureEnded.WaitAsync(TimeSpan.FromSeconds(15));
                    if (!video.Completion.IsCompleted || capture.IsCompleted)
                        throw new InvalidDataException("El video debe detenerse antes de esperar el guardado anterior.");
                }
                finally
                {
                    previousSave.SetResult();
                    recording = await capture;
                }
            }
        }

        if ((video.Error ?? recording.CaptureError) is { } error)
            throw new IOException(error);
        if ((recording.Duration - active.Elapsed).Duration() > TimeSpan.FromMilliseconds(100))
            throw new InvalidDataException($"Duración de {format} {recording.Duration}, tiempo activo {active.Elapsed}.");
        var audio = MeetingMix.Write(micPath, outputPath, Path.Combine(folder, format + "-tono.flac"), false);
        var mix = Path.Combine(folder, "mezcla.flac");
        File.Copy(audio, mix);
        recording = recording with { MixPath = mix };
        var saved = await DualRecorder.AddVideoAsync(recording, video, output);
        var path = saved.MixPath;
        if (saved.CaptureError is not null || File.Exists(mix))
            throw new InvalidDataException(saved.CaptureError ?? "No se limpió la mezcla temporal.");
        if (path != output + (mkv ? ".mkv" : ".mp4"))
            throw new InvalidDataException($"Ruta inesperada para {format}.");

        using var probe = JsonDocument.Parse(await RunAsync("ffprobe", "-show_streams", "-count_frames",
            "-show_entries", "stream:frame=stream_index,best_effort_timestamp_time", "-of", "json", path));
        var streams = probe.RootElement.GetProperty("streams");
        var v = streams[mkv ? 1 : 0];
        var a = streams[mkv ? 2 : 1];
        var frames = int.Parse(v.GetProperty("nb_read_frames").GetString()!);
        if (streams.GetArrayLength() != (mkv ? 3 : 2) ||
            streams[0].GetProperty("codec_name").GetString() != "h264" ||
            streams[0].GetProperty("pix_fmt").GetString() != "yuv420p" ||
            (mkv && v.GetProperty("disposition").GetProperty("default").GetInt32() != 1) ||
            v.GetProperty("codec_name").GetString() != (mkv ? "vp9" : "h264") ||
            a.GetProperty("codec_name").GetString() != (mkv ? "flac" : "aac") ||
            a.GetProperty("sample_rate").GetString() != "48000" || a.GetProperty("channels").GetInt32() != 2 ||
            v.GetProperty("width").GetInt32() != (mkv ? 641 : 642) || v.GetProperty("height").GetInt32() != (mkv ? 361 : 362) ||
            v.GetProperty("pix_fmt").GetString() != (mkv ? "gbrp" : "yuv420p") ||
            Math.Abs(frames - fps * recording.Duration.TotalSeconds) > 4)
            throw new InvalidDataException($"Pistas inesperadas para {format} ({recording.Duration}, {frames} cuadros). {streams}");

        // Check the pixels in both segments of every stream. The red pause must be absent.
        for (var index = 0; index < (mkv ? 2 : 1); index++)
        {
            // A partial frame at the splice can make ffprobe infer a multiple of the real
            // cadence for r_frame_rate. Check presentation times in both segments instead.
            var times = probe.RootElement.GetProperty("frames").EnumerateArray()
                .Where(frame => frame.GetProperty("stream_index").GetInt32() == index)
                .Select(frame => double.Parse(frame.GetProperty("best_effort_timestamp_time").GetString()!,
                    System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
            var period = 1.0 / fps;
            var intervals = times.Zip(times.Skip(1), (previous, next) => next - previous).ToArray();
            if (times.Length != frames || Math.Abs(times[0]) > period ||
                Math.Abs(times[^1] + period - recording.Duration.TotalSeconds) > 2 * period ||
                intervals.Any(delta => delta <= 0 || delta > 2 * period) ||
                intervals.Count(delta => Math.Abs(delta - period) > 0.0011) > 1)
                throw new InvalidDataException($"{format}, pista {index}. Cadencia inesperada a {fps} FPS: {string.Join(", ", times)}.");

            var pixels = await RunAsync("ffmpeg", "-nostdin", "-i", path, "-map", $"0:v:{index}",
                "-vf", "format=rgb24,crop=1:1:32:32", "-fps_mode", "passthrough", "-f", "rawvideo", "-");
            int countFirst = 0, countSecond = 0;
            for (var i = 0; i < pixels.Length; i += 3)
            {
                var tolerance = index == 1 ? 0 : 6;
                bool Match(Color color) => Math.Abs(color.R - pixels[i]) <= tolerance &&
                    Math.Abs(color.G - pixels[i + 1]) <= tolerance && Math.Abs(color.B - pixels[i + 2]) <= tolerance;
                if (Match(first) && countSecond == 0) countFirst++;
                else if (Match(second)) countSecond++;
                else throw new InvalidDataException($"{format}, pista {index}, cuadro {i / 3}: color inesperado {pixels[i]},{pixels[i + 1]},{pixels[i + 2]}.");
            }
            if (countFirst < fps || countSecond < fps)
                throw new InvalidDataException($"{format}, pista {index}. No se conservaron los dos tramos.");
        }

        if (mkv && !Enumerable.SequenceEqual(await AudioHashAsync(path), await AudioHashAsync(audio)))
            throw new InvalidDataException("El audio FLAC cambió durante el guardado.");
        // Reuse this synthetic video to exercise a failed final move. Both tracks must survive.
        File.Copy(audio, mix);
        var before = Directory.EnumerateFiles(folder, "*.video.mkv").ToArray();
        var recovery = await DualRecorder.AddVideoAsync(recording, video, Path.Combine(folder, "inexistente", "fallo"));
        if (recovery.CaptureError is null || recovery.MixPath != mix || !File.Exists(mix) ||
            before.Length < 2 || !before.All(File.Exists))
            throw new InvalidDataException("Falló la recuperación ante un error de guardado.");
        File.Delete(mix);
        Console.WriteLine($"{Path.GetFileName(path)} · {v.GetProperty("codec_name")} + {a.GetProperty("codec_name")} · " +
            $"{v.GetProperty("width")} × {v.GetProperty("height")} · {fps} FPS · {frames} cuadros · 2 tramos sin pausa intermedia" +
            (mkv ? " · SHA-256 PCM idéntico" : ""));
    }

    private static async Task<byte[]> AudioHashAsync(string path) =>
        SHA256.HashData(await RunAsync("ffmpeg", "-nostdin", "-i", path, "-map", "0:a", "-f", "s16le", "-"));

    private static async Task<byte[]> RunAsync(string tool, params string[] args)
    {
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in new[] { "-v", "error" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException($"No se pudo iniciar {tool}.");
        using var output = new MemoryStream();
        var errors = process.StandardError.ReadToEndAsync();
        var bytes = process.StandardOutput.BaseStream.CopyToAsync(output);
        try
        {
            await Task.WhenAll(bytes, errors, process.WaitForExitAsync()).WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            if (!process.HasExited)
                process.Kill();
            throw new IOException($"{tool} no respondió a tiempo.");
        }
        if (process.ExitCode != 0)
            throw new IOException($"{tool} falló. {await errors}");
        return output.ToArray();
    }
}
