using System.Diagnostics;

namespace Captura.DotNet;

// One request at a time. The UI sees "paused" only after both audio devices and
// the video process have stopped. Stop is independent and also works while paused.
public sealed class RecordingControl
{
    private readonly object gate = new();
    private readonly TaskCompletionSource captureEnded = NewSignal();
    private TaskCompletionSource request = NewSignal();
    private TaskCompletionSource? pending;
    private bool finished;
    private bool paused;
    private TimeSpan elapsed;
    private long? activeSince;

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Audio devices and the screen encoder are free. Saving may still be in progress.
    public Task CaptureEnded => captureEnded.Task;
    public bool IsPaused { get { lock (gate) return paused; } }
    public bool IsChangingPause { get { lock (gate) return pending is not null; } }
    public TimeSpan Elapsed
    {
        get
        {
            lock (gate)
                return activeSince is long start ? elapsed + Stopwatch.GetElapsedTime(start) : elapsed;
        }
    }

    public Task TogglePauseAsync()
    {
        lock (gate)
        {
            if (finished)
                return Task.CompletedTask;
            if (pending is not null)
                return pending.Task;

            pending = NewSignal();
            request.TrySetResult();
            return pending.Task;
        }
    }

    internal Task ChangeRequested { get { lock (gate) return request.Task; } }

    internal void BeginSegment(long start)
    {
        lock (gate)
        {
            activeSince = start;
            if (paused)
                ConfirmChange(false);
        }
    }

    internal void EndSegment(TimeSpan recorded)
    {
        lock (gate)
        {
            activeSince = null;
            elapsed = recorded;
        }
    }

    internal Task WaitForResumeAsync(CancellationToken stop)
    {
        lock (gate)
        {
            ConfirmChange(true);
            return request.Task.WaitAsync(stop);
        }
    }

    private void ConfirmChange(bool isPaused)
    {
        paused = isPaused;
        request = NewSignal();
        pending?.TrySetResult();
        pending = null;
    }

    internal void Finish()
    {
        lock (gate)
        {
            finished = true;
            activeSince = null;
            pending?.TrySetResult();
            pending = null;
            captureEnded.TrySetResult();
        }
    }
}
