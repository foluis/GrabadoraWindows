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
    private string? error;
    private bool choosing;

    private bool IsBusy => Session.IsCapturing || Session.IsClosing || choosing;
    private bool CanStop => Session.IsCapturing && !Session.IsStopping && !Session.IsClosing;
    private bool CanStart => !IsBusy && microphoneId.Length > 0 && outputId.Length > 0;
    private string StatusClass => !CanStop ? "" : Session.IsPaused ? "paused" : "recording";

    private string SelectedFormat => mode == CaptureMode.Audio
        ? Settings.Format == RecordingFormat.Wav ? "WAV" : "FLAC sin pérdida"
        : Settings.VideoFormat == VideoFormat.Mp4 ? "MP4 · 30 FPS" : "MKV sin pérdida · 15 FPS";

    private string Status => Session switch
    {
        { IsClosing: true } => "Guardando antes de cerrar…",
        { IsStopping: true } => "Deteniendo…",
        { IsChangingPause: true } => Session.IsPaused ? "Reanudando…" : "Pausando…",
        { IsPaused: true } => "En pausa",
        { IsCapturing: true } => "Grabando",
        _ when choosing => "Seleccionando…",
        _ => CanStart ? "Listo para grabar" : "Sin dispositivos",
    };

    protected override void OnInitialized()
    {
        clock.Tick += (_, _) => Refresh();
        Settings.Changed += Refresh;
        Session.Changed += OnSessionChanged;
        LoadDevices();
    }

    public void Dispose()
    {
        clock.Dispose();
        Settings.Changed -= Refresh;
        Session.Changed -= OnSessionChanged;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void OnSessionChanged()
    {
        clock.Enabled = CanStop && !Session.IsPaused;
        Refresh();
    }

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
            choosing = mode != CaptureMode.Audio;
            if (choosing)
                await Task.Yield();
            activeFormat = SelectedFormat;
            if (Session.Start(microphoneId, outputId, mode))
                error = null;
        }
        catch (Exception exception)
        {
            error = $"No se pudo iniciar la grabación. {exception.Message}";
        }
        finally
        {
            choosing = false;
        }
    }

    private void OpenFolder(string filePath)
    {
        error = null;
        try
        {
            RecordingExplorer.ShowInFolder(filePath);
        }
        catch (Exception exception)
        {
            error = $"Windows no pudo abrir la carpeta. {exception.Message}";
        }
    }
}
