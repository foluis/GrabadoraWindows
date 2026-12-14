using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSession(RecordingSettings settings)
{
    private CancellationTokenSource? stop;
    public Task<MeetingRecordingResult>? ActiveRecording { get; private set; }

    public Task<MeetingRecordingResult> Start(string microphoneId, string outputId)
    {
        if (ActiveRecording is { IsCompleted: false })
            throw new InvalidOperationException("Ya hay una grabación en curso.");

        stop = new CancellationTokenSource();
        ActiveRecording = RecordAsync(microphoneId, outputId, stop);
        return ActiveRecording;
    }

    public Task StopAsync() => stop?.CancelAsync() ?? Task.CompletedTask;

    private async Task<MeetingRecordingResult> RecordAsync(
        string microphoneId, string outputId, CancellationTokenSource cancellation)
    {
        try
        {
            return await DualRecorder.RecordMeetingAsync(settings.Folder, microphoneId, outputId, cancellation.Token, settings.Format);
        }
        finally
        {
            stop = null;
            cancellation.Dispose();
        }
    }
}
