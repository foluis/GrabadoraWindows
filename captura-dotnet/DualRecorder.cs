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
        RecordingFormat format = RecordingFormat.Flac)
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
        var staging = Directory.CreateTempSubdirectory("GrabadoraWindows-");

        try
        {
            var recording = await CaptureTracksAsync(staging.FullName, microphoneId, outputId, stopRecording,
                alignPartialTracks: true).ConfigureAwait(false);
            var hasAudio = recording.Microphone.SignalPackets > 0 || recording.Output.SignalPackets > 0;
            if (recording.CaptureError is null || hasAudio)
                recording = WriteMix(recording, Path.Combine(outputDirectory, $"reunion_{timestamp}{extension}"), uniqueName: true);

            return new MeetingRecordingResult(
                recording.MixPath, recording.Duration,
                recording.Microphone.SignalPackets == 0 || recording.Output.SignalPackets == 0,
                recording.CaptureError, recording.MixError);
        }
        finally
        {
            File.Delete(Path.Combine(staging.FullName, "microfono.wav"));
            File.Delete(Path.Combine(staging.FullName, "salida.wav"));
            staging.Delete();
        }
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
        bool alignPartialTracks = false)
    {
        stopRecording.ThrowIfCancellationRequested();

        using var devices = new MMDeviceEnumerator();
        using var microphone = devices.GetDevice(microphoneId);
        using var output = devices.GetDevice(outputId);

        var micFormat = new WaveFormat(SampleRate, 16, 1);
        var outputFormat = new WaveFormat(SampleRate, 16, 2);
        using var micRecorder = new WasapiRecorderBuilder().WithDevice(microphone).WithFormat(micFormat).Build();
        using var outputRecorder = new WasapiRecorderBuilder().WithDevice(output).WithLoopbackCapture()
            .WithFormat(outputFormat).Build();

        Directory.CreateDirectory(sessionDirectory);
        var micPath = Path.Combine(sessionDirectory, "microfono.wav");
        var outputPath = Path.Combine(sessionDirectory, "salida.wav");
        var startedAt = Stopwatch.GetTimestamp();
        using var micTrack = new WaveTrack(micPath, micFormat, startedAt);
        using var outputTrack = new WaveTrack(outputPath, outputFormat, startedAt);
        micRecorder.DataAvailable += micTrack.Write;
        outputRecorder.DataAvailable += outputTrack.Write;

        var micStopped = ObserveStop(micRecorder);
        var outputStopped = ObserveStop(outputRecorder);
        var micStarted = false;
        var outputStarted = false;
        string? captureError = null;
        var duration = TimeSpan.Zero;

        try
        {
            micRecorder.StartRecording();
            micStarted = true;
            outputRecorder.StartRecording();
            outputStarted = true;

            using var timer = CancellationTokenSource.CreateLinkedTokenSource(stopRecording);
            await Task.WhenAny(micStopped, outputStopped, Task.Delay(MaximumDuration, timer.Token))
                .ConfigureAwait(false);
            await timer.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var source = micStarted ? "Salida" : "Micrófono";
            captureError = $"{source}: {error.Message}";
        }
        finally
        {
            duration = Stopwatch.GetElapsedTime(startedAt);
            micRecorder.StopRecording();
            outputRecorder.StopRecording();

            if (micStarted && await micStopped.ConfigureAwait(false) is { } micError)
                captureError = JoinErrors(captureError, $"Micrófono: {micError.Message}");

            if (outputStarted && await outputStopped.ConfigureAwait(false) is { } outputError)
                captureError = JoinErrors(captureError, $"Salida: {outputError.Message}");
        }

        if (alignPartialTracks || (micStarted && outputStarted && captureError is null))
        {
            var frames = Math.Max(WaveTrack.Frames(duration), Math.Max(micTrack.TotalFrames, outputTrack.TotalFrames));
            micTrack.PadTo(frames);
            outputTrack.PadTo(frames);
            duration = TimeSpan.FromSeconds((double)frames / SampleRate);
        }

        return new RecordingResult(
            new CapturedTrack(micPath, micTrack.SignalPackets),
            new CapturedTrack(outputPath, outputTrack.SignalPackets),
            duration, captureError);
    }

    private static Task<Exception?> ObserveStop(WasapiRecorder recorder)
    {
        var completion = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        recorder.RecordingStopped += (_, args) => completion.TrySetResult(args.Exception);
        return completion.Task;
    }

    private static string JoinErrors(string? previous, string next) =>
        previous is null ? next : $"{previous}{Environment.NewLine}{next}";
}
