using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Captura.DotNet;

public sealed record CapturedTrack(string Path, long SignalPackets);

public sealed record RecordingResult(
    CapturedTrack Microphone, CapturedTrack Output, TimeSpan Duration, string? CaptureError)
{
    public string? MixPath { get; init; }
    public string? MixError { get; init; }
}

public sealed record MeetingRecordingResult(
    string? MixPath, TimeSpan Duration, bool HasSilentTrack, string? CaptureError, string? MixError);

public static class DualRecorder
{
    private const int SampleRate = 48000;
    public static TimeSpan MaximumDuration { get; } = TimeSpan.FromHours(2);

    public static async Task<RecordingResult> RecordAsync(
        string outputDirectory, string microphoneId, string outputId, CancellationToken stopRecording)
    {
        var sessionDirectory = Path.Combine(outputDirectory, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Guid.NewGuid():N}");
        var recording = await CaptureTracksAsync(sessionDirectory, microphoneId, outputId, stopRecording)
            .ConfigureAwait(false);
        if (recording.CaptureError is not null)
            return recording;

        return WriteMix(recording, Path.Combine(sessionDirectory, "reunion.wav"));
    }

    public static async Task<MeetingRecordingResult> RecordMeetingAsync(
        string outputDirectory, string microphoneId, string outputId, CancellationToken stopRecording,
        RecordingFormat format = RecordingFormat.Flac, VideoTarget? target = null,
        VideoFormat videoFormat = VideoFormat.Mkv, Action? onSaving = null, RecordingControl? control = null,
        Task? previousSave = null)
    {
        stopRecording.ThrowIfCancellationRequested();
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
        var extension = format switch
        {
            RecordingFormat.Flac => ".flac",
            RecordingFormat.Wav => ".wav",
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
        Directory.CreateDirectory(outputDirectory);
        var outputBase = Path.Combine(outputDirectory, $"reunion_{timestamp}");
        using var video = target is null ? null : new ScreenVideo(outputDirectory, target, videoFormat);
        var staging = Directory.CreateTempSubdirectory("GrabadoraWindows-");
        var keepTracks = false;
        control ??= new RecordingControl();

        string PreserveTracks(string message)
        {
            keepTracks = true;
            var recovery = video?.KeepForRecovery(outputBase);
            message += $" Revisa las pistas de audio en {staging.FullName}.";
            if (recovery is not null)
                message += $" Video sin audio en {recovery}.";
            return message;
        }

        try
        {
            var recording = await CaptureTracksAsync(staging.FullName, microphoneId, outputId, stopRecording,
                alignPartialTracks: true, video: video, control: control, previousSave: previousSave).ConfigureAwait(false);
            onSaving?.Invoke();
            var hasAudio = recording.Microphone.SignalPackets > 0 || recording.Output.SignalPackets > 0;
            if (recording.CaptureError is null || hasAudio || video is { Error: null })
                recording = WriteMix(recording, outputBase + extension, uniqueName: true);

            if (video is not null && recording.MixPath is not null)
                recording = await AddVideoAsync(recording, video, outputBase).ConfigureAwait(false);
            else if (recording.MixError is { } mixError)
                recording = recording with { MixError = PreserveTracks(mixError) };
            else if (video?.Error is { } reason)
            {
                var recovery = video.KeepForRecovery(outputBase);
                var message = recovery is null ? reason : $"{reason} Video sin audio en {recovery}.";
                recording = recording with { CaptureError = JoinErrors(recording.CaptureError, message) };
            }

            return new MeetingRecordingResult(
                recording.MixPath, recording.Duration,
                recording.Microphone.SignalPackets == 0 || recording.Output.SignalPackets == 0,
                recording.CaptureError, recording.MixError);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException &&
            control.CaptureEnded.IsCompleted && control.Elapsed > TimeSpan.Zero)
        {
            // A buffered WAV can fail to flush after the UI has already started
            // the next capture (for example when the volume runs out of space).
            return new MeetingRecordingResult(null, control.Elapsed, false, null, PreserveTracks(error.Message));
        }
        finally
        {
            if (!keepTracks)
            {
                File.Delete(Path.Combine(staging.FullName, "microfono.wav"));
                File.Delete(Path.Combine(staging.FullName, "salida.wav"));
                staging.Delete();
            }
        }
    }

    internal static async Task<RecordingResult> AddVideoAsync(RecordingResult recording, ScreenVideo video, string outputBase)
    {
        var audio = recording.MixPath!;
        string finalPath;
        try
        {
            if (video.Error is { } reason)
                throw new IOException(reason);

            finalPath = await video.MuxAsync(audio, outputBase, recording.Duration).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            var recovery = video.KeepForRecovery(outputBase);
            var message = recovery is null
                ? $"Se conservó solo el audio. {error.Message}"
                : $"Se guardaron por separado el audio y el video. Video en {recovery}. {error.Message}";
            return recording with { CaptureError = JoinErrors(recording.CaptureError, message) };
        }

        // Preserve the standalone mix until a complete file has been moved into place.
        try { File.Delete(audio); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return recording with
            {
                MixPath = finalPath,
                CaptureError = JoinErrors(recording.CaptureError, $"También se conservó el audio en {audio}.")
            };
        }
        return recording with { MixPath = finalPath };
    }

    private static RecordingResult WriteMix(RecordingResult recording, string mixPath, bool uniqueName = false)
    {
        try
        {
            return recording with
            {
                MixPath = MeetingMix.Write(recording.Microphone.Path, recording.Output.Path, mixPath, uniqueName),
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or FormatException or COMException or NotSupportedException or InvalidOperationException)
        {
            return recording with { MixError = error.Message };
        }
    }

    private static async Task<RecordingResult> CaptureTracksAsync(
        string sessionDirectory, string microphoneId, string outputId, CancellationToken stopRecording,
        bool alignPartialTracks = false, ScreenVideo? video = null, RecordingControl? control = null,
        Task? previousSave = null)
    {
        stopRecording.ThrowIfCancellationRequested();

        using var devices = new MMDeviceEnumerator();
        using var microphone = devices.GetDevice(microphoneId);
        using var output = devices.GetDevice(outputId);

        var micFormat = new WaveFormat(SampleRate, 16, 1);
        var outputFormat = new WaveFormat(SampleRate, 16, 2);
        Directory.CreateDirectory(sessionDirectory);
        var micPath = Path.Combine(sessionDirectory, "microfono.wav");
        var outputPath = Path.Combine(sessionDirectory, "salida.wav");
        using var micTrack = new WaveTrack(micPath, micFormat, 0, syncToVideo: video is not null);
        using var outputTrack = new WaveTrack(outputPath, outputFormat, 0, syncToVideo: video is not null);

        return await CaptureSegmentsAsync(micPath, micTrack, outputPath, outputTrack, control ?? new RecordingControl(),
            stopRecording, video, alignPartialTracks,
            () => new AudioSource(new WasapiRecorderBuilder().WithDevice(microphone).WithFormat(micFormat).Build(), micTrack),
            () => new AudioSource(new WasapiRecorderBuilder().WithDevice(output).WithLoopbackCapture()
                .WithFormat(outputFormat).Build(), outputTrack), previousSave).ConfigureAwait(false);
    }

    internal static async Task<RecordingResult> CaptureSegmentsAsync(
        string micPath, WaveTrack micTrack, string outputPath, WaveTrack outputTrack,
        RecordingControl control, CancellationToken stopRecording, ScreenVideo? video, bool alignPartialTracks,
        Func<IAudioSource> openMic, Func<IAudioSource> openOutput, Task? previousSave = null)
    {
        string? captureError = null;
        var duration = TimeSpan.Zero;

        try
        {
            while (!stopRecording.IsCancellationRequested && duration < MaximumDuration)
            {
                bool pause;
                using (var mic = openMic())
                using (var output = openOutput())
                {
                    var startedAt = Stopwatch.GetTimestamp();
                    micTrack.BeginSegment(startedAt);
                    outputTrack.BeginSegment(startedAt);
                    var startedMic = false;
                    var startedOutput = false;
                    try
                    {
                        mic.Start();
                        startedMic = true;
                        output.Start();
                        startedOutput = true;
                        video?.Start(startedAt);
                        control.BeginSegment(startedAt);

                        using var timer = CancellationTokenSource.CreateLinkedTokenSource(stopRecording);
                        var remaining = MaximumDuration - duration - Stopwatch.GetElapsedTime(startedAt);
                        var limit = Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, timer.Token);
                        var request = control.ChangeRequested;
                        var ended = await Task.WhenAny(mic.Stopped, output.Stopped, limit, request, video?.Completion ?? limit)
                            .ConfigureAwait(false);
                        pause = ended == request;
                        if (ended == video?.Completion && !stopRecording.IsCancellationRequested &&
                            duration + Stopwatch.GetElapsedTime(startedAt) < MaximumDuration - TimeSpan.FromSeconds(1))
                            captureError = "Terminó la fuente de video antes de detener la grabación.";
                        timer.Cancel();
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        var source = startedOutput ? "Video" : startedMic ? "Salida" : "Micrófono";
                        captureError = $"{source}: {error.Message}";
                        pause = false;
                    }
                    finally
                    {
                        var segmentDuration = Stopwatch.GetElapsedTime(startedAt);
                        micTrack.EndSegment();
                        outputTrack.EndSegment();
                        var previous = duration;
                        duration += segmentDuration;
                        if (alignPartialTracks || (startedMic && startedOutput && captureError is null))
                        {
                            var frames = Math.Max(WaveTrack.Frames(duration), Math.Max(micTrack.TotalFrames, outputTrack.TotalFrames));
                            duration = TimeSpan.FromSeconds((double)frames / SampleRate);
                        }
                        control.EndSegment(duration);
                        var videoStop = video?.StopAsync(duration - previous);
                        if (startedMic) mic.Stop();
                        if (startedOutput) output.Stop();
                        if (startedMic && await mic.Stopped.ConfigureAwait(false) is { } micError)
                            captureError = JoinErrors(captureError, $"Micrófono: {micError.Message}");
                        if (startedOutput && await output.Stopped.ConfigureAwait(false) is { } outputError)
                            captureError = JoinErrors(captureError, $"Salida: {outputError.Message}");
                        if (videoStop is not null)
                            await videoStop.ConfigureAwait(false);
                    }
                }

                if (!pause || stopRecording.IsCancellationRequested || duration >= MaximumDuration ||
                    captureError is not null || video?.Error is not null)
                    break;

                AlignTracks();
                // No active device, encoder or duration timer while the user is paused.
                await control.WaitForResumeAsync(stopRecording).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stopRecording.IsCancellationRequested) { }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            captureError = JoinErrors(captureError, error.Message);
        }
        finally
        {
            control.Finish();
        }

        // Padding a long silence, mixing and muxing belong to the save, not the
        // capture. Never cancel a save with the stop token or propagate a prior
        // recording's failure into this one. Its owner reports that error.
        await (previousSave ?? Task.CompletedTask).ConfigureAwait(
            ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        if (alignPartialTracks || captureError is null)
        {
            try { AlignTracks(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                captureError = JoinErrors(captureError, error.Message);
            }
        }

        return new RecordingResult(
            new CapturedTrack(micPath, micTrack.SignalPackets),
            new CapturedTrack(outputPath, outputTrack.SignalPackets),
            duration, captureError);

        void AlignTracks()
        {
            var frames = WaveTrack.Frames(duration);
            micTrack.PadTo(frames);
            outputTrack.PadTo(frames);
        }
    }

    internal interface IAudioSource : IDisposable
    {
        Task<Exception?> Stopped { get; }
        void Start();
        void Stop();
    }

    private sealed class AudioSource : IAudioSource
    {
        private readonly WasapiRecorder recorder;
        private readonly TaskCompletionSource<Exception?> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public AudioSource(WasapiRecorder recorder, WaveTrack track)
        {
            this.recorder = recorder;
            recorder.DataAvailable += track.Write;
            recorder.RecordingStopped += (_, args) => stopped.TrySetResult(args.Exception);
        }

        public Task<Exception?> Stopped => stopped.Task;
        public void Start() => recorder.StartRecording();
        public void Stop() => recorder.StopRecording();
        public void Dispose() => recorder.Dispose();
    }

    private static string JoinErrors(string? previous, string next) =>
        previous is null ? next : $"{previous}{Environment.NewLine}{next}";
}
