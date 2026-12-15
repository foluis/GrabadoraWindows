using System.Diagnostics;
using Captura.DotNet;
using NAudio.Wave;

namespace Prueba.Video;

internal static class AudioPauseChecks
{
    public static async Task RunAsync(string folder)
    {
        var micPath = Path.Combine(folder, "pausa-mic.wav");
        var outputPath = Path.Combine(folder, "pausa-salida.wav");
        var control = new RecordingControl();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var timeout = TimeSpan.FromSeconds(4);
        var wall = Stopwatch.StartNew();
        var pausedTime = TimeSpan.Zero;
        var sources = new List<TestSource>();
        TestSource Open(WaveTrack track, int channels)
        {
            var source = new TestSource(track, channels);
            sources.Add(source);
            return source;
        }

        using (var mic = new WaveTrack(micPath, new WaveFormat(48000, 16, 1), 0))
        using (var output = new WaveTrack(outputPath, new WaveFormat(48000, 16, 2), 0))
        {
            var capture = DualRecorder.CaptureSegmentsAsync(micPath, mic, outputPath, output, control,
                stop.Token, null, true, () => Open(mic, 1), () => Open(output, 2));
            try
            {
                for (var segment = 1; segment <= 3; segment++)
                {
                    if (segment > 1)
                        await control.TogglePauseAsync().WaitAsync(timeout);
                    var before = control.Elapsed;
                    await Task.Delay(150);
                    if (control.IsPaused || control.Elapsed <= before || sources.Count != 2 * segment)
                        throw new InvalidDataException($"No se inició el tramo de audio {segment}.");

                    await control.TogglePauseAsync().WaitAsync(timeout);
                    var active = control.Elapsed;
                    var pauseStart = wall.Elapsed;
                    // Simulate callbacks arriving after the devices have stopped.
                    sources[^2].SendPacket();
                    sources[^1].SendPacket();
                    await Task.Delay(120);
                    pausedTime += wall.Elapsed - pauseStart;
                    var frames = WaveTrack.Frames(active);
                    if (!control.IsPaused || control.IsChangingPause || control.Elapsed != active ||
                        sources.Any(source => !source.Disposed || !source.Stopped.IsCompleted) ||
                        mic.SignalPackets != segment || output.SignalPackets != segment ||
                        mic.TotalFrames != frames || output.TotalFrames != frames)
                        throw new InvalidDataException($"Se registró tiempo o audio en la pausa {segment}.");
                }
            }
            finally
            {
                stop.Cancel();
                await capture.WaitAsync(timeout);
            }

            var result = await capture;
            if (result.CaptureError is not null || result.Duration != control.Elapsed ||
                result.Duration > wall.Elapsed - pausedTime + TimeSpan.FromMilliseconds(2) || sources.Count != 6)
                throw new InvalidDataException(result.CaptureError ?? "No se pudo detener desde la pausa.");
        }

        var wav = MeetingMix.Write(micPath, outputPath, Path.Combine(folder, "pausa.wav"), false);
        var flac = MeetingMix.Write(micPath, outputPath, Path.Combine(folder, "pausa.flac"), false);
        using var mixed = new WaveFileReader(wav);
        if (mixed.SampleCount != WaveTrack.Frames(control.Elapsed) || new FileInfo(flac).Length == 0)
            throw new InvalidDataException("La mezcla de los tres tramos de audio no es válida.");
        Console.WriteLine("Audio · tres tramos · dos reanudaciones · detención en pausa · WAV y FLAC");
    }

    internal sealed class TestSource(WaveTrack track, int channels) : DualRecorder.IAudioSource
    {
        private readonly TaskCompletionSource<Exception?> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<Exception?> Stopped => stopped.Task;
        public bool Disposed { get; private set; }
        public void Start() => SendPacket();
        public void Stop() => stopped.SetResult(null);
        public void Dispose() => Disposed = true;

        public void SendPacket()
        {
            var samples = new byte[480 * channels * 2];
            for (var i = 0; i < 480; i++)
            {
                var tone = (short)(6000 * Math.Sin(Math.Tau * (channels == 1 ? 440 : 660) * i / 48000));
                for (var channel = 0; channel < channels; channel++)
                    BitConverter.TryWriteBytes(samples.AsSpan((i * channels + channel) * 2), tone);
            }
            var qpc = (long)((double)Stopwatch.GetTimestamp() * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
            track.Write(samples, 0, 0, qpc);
        }
    }
}
