using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSession(RecordingSettings settings)
{
    private CancellationTokenSource? stop;
    public Task<MeetingRecordingResult>? ActiveRecording { get; private set; }
    public RecordingName Name { get; private set; } = new();
    public string Extension { get; private set; } = "";
    public string? NameWarning { get; private set; }

    public Task<MeetingRecordingResult> Start(string microphoneId, string outputId)
    {
        if (ActiveRecording is { IsCompleted: false })
            throw new InvalidOperationException("Ya hay una grabación en curso.");

        Name = new RecordingName();
        NameWarning = null;
        Extension = settings.Format == RecordingFormat.Wav ? ".wav" : ".flac";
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
            var result = await DualRecorder.RecordMeetingAsync(settings.Folder, microphoneId, outputId, cancellation.Token, settings.Format);
            if (result.MixPath is not { } path)
                return result;

            // Keep the completed mix even if Windows rejects the requested name.
            if (Name.ValidationError is { } validation)
            {
                NameWarning = $"{validation} Se usó el nombre predeterminado.";
                Name.Text = Name.DefaultName;
            }
            try
            {
                path = Name.Rename(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                NameWarning = $"Se guardó el audio con el nombre original. {error.Message}";
            }
            return result with { MixPath = path };
        }
        finally
        {
            stop = null;
            cancellation.Dispose();
        }
    }
}
