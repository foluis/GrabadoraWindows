using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSession(RecordingSettings settings)
{
    private CancellationTokenSource? stop;
    private RecordingControl? control;
    public bool IsPaused => control?.IsPaused == true;
    public bool IsChangingPause => control?.IsChangingPause == true;
    public TimeSpan Elapsed => control?.Elapsed ?? TimeSpan.Zero;
    public event Action? PauseChanged;
    public Form Owner { private get; set; } = null!;
    public event Action? Saving;
    public Task<MeetingRecordingResult>? ActiveRecording { get; private set; }
    public RecordingName Name { get; private set; } = new();
    public string Extension { get; private set; } = "";
    public string? NameWarning { get; private set; }

    public Task<MeetingRecordingResult>? Start(string microphoneId, string outputId, CaptureMode mode)
    {
        if (ActiveRecording is { IsCompleted: false })
            throw new InvalidOperationException("Ya hay una grabación en curso.");

        var previousState = Owner.WindowState;
        VideoTarget? target = null;
        if (mode != CaptureMode.Audio)
        {
            try
            {
                if (mode != CaptureMode.Window)
                    Owner.WindowState = FormWindowState.Minimized;
                target = VideoPicker.Pick(Owner, mode);
                if (target is null)
                    return null;
                Owner.WindowState = FormWindowState.Minimized;
            }
            finally
            {
                if (target is null)
                    Owner.WindowState = previousState;
            }
        }

        Name = new RecordingName();
        NameWarning = null;
        Extension = target is null
            ? settings.Format == RecordingFormat.Wav ? ".wav" : ".flac"
            : settings.VideoFormat == VideoFormat.Mp4 ? ".mp4" : ".mkv";
        stop = new CancellationTokenSource();
        control = new RecordingControl();
        ActiveRecording = RecordAsync(microphoneId, outputId, stop, target, previousState, control);
        return ActiveRecording;
    }

    public Task StopAsync() => stop?.CancelAsync() ?? Task.CompletedTask;

    public async Task TogglePauseAsync()
    {
        if (control is not { } current || current.IsChangingPause || stop is not { IsCancellationRequested: false })
            return;
        var change = current.TogglePauseAsync();
        PauseChanged?.Invoke();
        await change;
        if (control == current)
            PauseChanged?.Invoke();
    }

    private async Task<MeetingRecordingResult> RecordAsync(
        string microphoneId, string outputId, CancellationTokenSource cancellation,
        VideoTarget? target, FormWindowState previousState, RecordingControl current)
    {
        RecordingBar? bar = null;
        void ShowSaving()
        {
            if (stop != cancellation)
                return;
            bar?.Dispose();
            bar = null;
            if (target is not null && Owner.WindowState == FormWindowState.Minimized)
                Owner.WindowState = previousState;
            Saving?.Invoke();
        }

        try
        {
            if (target is not null)
            {
                bar = new RecordingBar(this);
                bar.Show();
            }
            var result = await DualRecorder.RecordMeetingAsync(settings.Folder, microphoneId, outputId,
                cancellation.Token, settings.Format, target, settings.VideoFormat,
                onSaving: () => Owner.BeginInvoke(ShowSaving), control: current);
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
                NameWarning = $"Se guardó la grabación con el nombre original. {error.Message}";
            }
            return result with { MixPath = path };
        }
        finally
        {
            bar?.Dispose();
            if (target is not null && Owner.WindowState == FormWindowState.Minimized)
                Owner.WindowState = previousState;
            stop = null;
            control = null;
            cancellation.Dispose();
        }
    }
}
