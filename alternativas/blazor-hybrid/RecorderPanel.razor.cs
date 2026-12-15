using System.Diagnostics;
using Captura.DotNet;
using Microsoft.AspNetCore.Components;

namespace Grabadora.BlazorHybrid;

public partial class RecorderPanel : IDisposable
{
    [Inject] private RecordingSession Session { get; set; } = default!;
    [Inject] private RecordingSettings Settings { get; set; } = default!;

    private static readonly (CaptureMode Mode, string Title, string Icon)[] Modes =
    [
        (CaptureMode.Audio, "Solo audio", "M3 10v4 M7.5 6v12 M12 3v18 M16.5 7v10 M21 10v4"),
        (CaptureMode.Area, "Área", "M8 4H4v4 M16 4h4v4 M4 16v4h4 M20 16v4h-4 M11 4h2 M11 20h2 M4 11v2 M20 11v2"),
        (CaptureMode.Window, "Ventana", "M5 4h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z M3 9h18 M7 6.5h.1"),
        (CaptureMode.Monitor, "Pantalla completa", "M4 3h16a2 2 0 0 1 2 2v11a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2Z M12 18v3 M8 21h8"),
    ];

    private readonly System.Windows.Forms.Timer clock = new() { Interval = 500 };
    private CaptureMode mode = CaptureMode.Audio;
    private string activeFormat = "";
    private IReadOnlyList<AudioDevice> microphones = [];
    private IReadOnlyList<AudioDevice> outputs = [];
    private string microphoneId = "";
    private string outputId = "";
    private string? mixPath;
    private string? message;
    private string? error;
    private RecordingState state;

    private bool IsBusy => state is RecordingState.Recording or RecordingState.Saving;
    private bool IsPaused => state == RecordingState.Recording && Session.IsPaused;
    private bool CanStart => !IsBusy && microphoneId.Length > 0 && outputId.Length > 0;

    private string SelectedFormat => mode == CaptureMode.Audio
        ? Settings.Format == RecordingFormat.Wav ? "WAV" : "FLAC sin pérdida"
        : Settings.VideoFormat == VideoFormat.Mp4 ? "MP4 · 30 FPS" : "MKV sin pérdida · 15 FPS";

    private string Status => state switch
    {
        RecordingState.Recording when Session.IsChangingPause => IsPaused ? "Reanudando…" : "Pausando…",
        RecordingState.Recording when IsPaused => "En pausa",
        RecordingState.Recording => "Grabando",
        RecordingState.Saving => "Guardando",
        _ => CanStart ? "Listo para grabar" : "Sin dispositivos",
    };

    protected override void OnInitialized()
    {
        clock.Tick += (_, _) => Refresh();
        Settings.Changed += Refresh;
        Session.PauseChanged += OnPauseChanged;
        Session.Saving += OnSaving;
        LoadDevices();
    }

    public void Dispose()
    {
        clock.Dispose();
        Settings.Changed -= Refresh;
        Session.PauseChanged -= OnPauseChanged;
        Session.Saving -= OnSaving;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void OnPauseChanged()
    {
        clock.Enabled = state == RecordingState.Recording && !Session.IsPaused;
        Refresh();
    }

    private void OnSaving() => _ = InvokeAsync(() =>
    {
        if (state == RecordingState.Recording)
        {
            clock.Stop();
            state = RecordingState.Saving;
            StateHasChanged();
        }
    });

    private void LoadDevices()
    {
        error = null;
        try
        {
            microphones = AudioDevices.Inputs();
            outputs = AudioDevices.Outputs();
            microphoneId = PickDevice(microphones, microphoneId);
            outputId = PickDevice(outputs, outputId);
        }
        catch (Exception exception)
        {
            microphones = [];
            outputs = [];
            microphoneId = outputId = "";
            error = $"No se pudieron consultar los dispositivos. {exception.Message}";
        }
    }

    private static string PickDevice(IReadOnlyList<AudioDevice> devices, string previousId) =>
        (devices.FirstOrDefault(device => device.Id == previousId)
            ?? devices.FirstOrDefault(device => device.IsCommunicationsDefault)
            ?? devices.FirstOrDefault(device => device.IsDefault)
            ?? devices.FirstOrDefault())?.Id ?? "";

    private async Task StartAsync()
    {
        if (!CanStart)
            return;

        try
        {
            // Leave WebView2's input callback before entering a native modal picker.
            if (mode != CaptureMode.Audio)
                await Task.Yield();
            var recording = Session.Start(microphoneId, outputId, mode);
            if (recording is null)
                return;

            error = message = mixPath = null;
            activeFormat = SelectedFormat;
            state = RecordingState.Recording;
            clock.Start();
            StateHasChanged();
            var result = await recording;
            mixPath = result.MixPath;

            if (result.MixError is { } mixError)
                error = $"No se pudo guardar la grabación. {mixError} {result.CaptureError}".TrimEnd();
            else if (result.CaptureError is { } captureError)
                error = result.MixPath is null ? $"La captura se interrumpió. {captureError}" : $"Grabación parcial. {captureError}";
            else if (result.HasSilentTrack)
                message = "Windows reportó silencio en una o ambas pistas. Revisa los dispositivos y escucha el archivo.";
        }
        catch (Exception exception)
        {
            error = $"No se pudo completar la grabación. {exception.Message}";
        }
        finally
        {
            clock.Stop();
            state = RecordingState.Ready;
        }
    }

    private async Task StopAsync()
    {
        if (state != RecordingState.Recording)
            return;

        clock.Stop();
        state = RecordingState.Saving;
        await Session.StopAsync();
    }

    private void OpenFolder()
    {
        if (mixPath is null)
            return;

        error = null;
        var path = Path.GetDirectoryName(mixPath);
        try
        {
            if (!Directory.Exists(path))
            {
                error = "Ya no se encuentra la carpeta en su ubicación original.";
                return;
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            error = $"Windows no pudo abrir la carpeta. {exception.Message}";
        }
    }

    private enum RecordingState { Ready, Recording, Saving }
}
