using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSession(RecordingSettings settings)
{
    private CancellationTokenSource? stop;
    private RecordingControl? control;
    private readonly List<RecordingSave> saves = [];

    public Form Owner { private get; set; } = null!;
    public bool IsCapturing => stop is not null;
    public bool IsStopping => stop?.IsCancellationRequested == true;
    public bool IsClosing { get; private set; }
    public bool IsPaused => control?.IsPaused == true;
    public bool IsChangingPause => control?.IsChangingPause == true;
    public TimeSpan Elapsed => control?.Elapsed ?? TimeSpan.Zero;
    public RecordingName Name { get; private set; } = new();
    public string Extension { get; private set; } = "";
    public IReadOnlyList<RecordingSave> Saves => saves;
    public Task Completion { get; private set; } = Task.CompletedTask;
    public event Action? Changed;

    public bool Start(string microphoneId, string outputId, CaptureMode mode)
    {
        if (IsClosing || IsCapturing)
            return false;

        // The modal video picker pumps UI messages. Keep any result that arrives while it is open.
        var startNewBatch = Completion.IsCompleted;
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
                    return false;
                Owner.WindowState = FormWindowState.Minimized;
            }
            finally
            {
                if (target is null)
                    Owner.WindowState = previousState;
            }
        }

        // Keep the results of overlapping recordings together until the next batch.
        if (startNewBatch)
            saves.Clear();
        Name = new RecordingName();
        Extension = target is null
            ? settings.Format == RecordingFormat.Wav ? ".wav" : ".flac"
            : settings.VideoFormat == VideoFormat.Mp4 ? ".mp4" : ".mkv";
        stop = new CancellationTokenSource();
        control = new RecordingControl();
        var previous = Completion;
        var recording = RecordAsync(microphoneId, outputId, target, previousState, stop, control, previous);
        // A failed start can finish before the preceding save. Closing must wait for both.
        Completion = previous.IsCompleted ? recording : Task.WhenAll(previous, recording);
        Changed?.Invoke();
        return true;
    }

    public Task StopAsync()
    {
        if (stop is not { IsCancellationRequested: false } cancellation)
            return Task.CompletedTask;

        var stopped = cancellation.CancelAsync();
        Changed?.Invoke();
        return stopped;
    }

    public async Task FinishAsync()
    {
        IsClosing = true;
        Changed?.Invoke();
        await StopAsync();
        await Completion;
    }

    public async Task TogglePauseAsync()
    {
        if (control is not { } current || current.IsChangingPause || IsStopping || IsClosing)
            return;
        var change = current.TogglePauseAsync();
        Changed?.Invoke();
        await change;
        if (control == current)
            Changed?.Invoke();
    }

    private async Task RecordAsync(string microphoneId, string outputId, VideoTarget? target,
        FormWindowState previousState, CancellationTokenSource cancellation, RecordingControl current, Task previous)
    {
        RecordingBar? bar = null;
        Task<MeetingRecordingResult> recording;
        try
        {
            if (target is not null)
            {
                bar = new RecordingBar(this);
                bar.Show();
            }

            recording = DualRecorder.RecordMeetingAsync(settings.Folder, microphoneId, outputId,
                cancellation.Token, settings.Format, target, settings.VideoFormat, control: current, previousSave: previous);

            // A device or encoder can fail to start before CaptureEnded is signalled.
            await Task.WhenAny(current.CaptureEnded, recording);
        }
        catch (Exception error)
        {
            recording = Task.FromException<MeetingRecordingResult>(error);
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

        // The UI owns the list. A completion updates only its own row, even if
        // another capture is now running with a different format, name or folder.
        var save = new RecordingSave(Name, Extension);
        saves.Add(save);
        Changed?.Invoke();
        await save.FinishAsync(recording);
        Changed?.Invoke();
    }
}
