using System.Diagnostics;
using Captura.DotNet;
using Microsoft.AspNetCore.Components;

namespace Grabadora.BlazorHybrid;

public partial class RecorderPanel
{
    [Inject] private RecordingSession Session { get; set; } = default!;

    private IReadOnlyList<AudioDevice> microphones = [];
    private IReadOnlyList<AudioDevice> outputs = [];
    private string microphoneId = "";
    private string outputId = "";
    private string? mixPath;
    private string? message;
    private string? error;
    private TimeSpan duration;
    private RecordingState state;

    private bool IsBusy => state is RecordingState.Recording or RecordingState.Saving;
    private bool CanStart => !IsBusy && microphoneId.Length > 0 && outputId.Length > 0;

    private string Status => state switch
    {
        RecordingState.Recording => "Grabando",
        RecordingState.Saving => "Guardando",
        _ => CanStart ? "Listo para grabar" : "Sin dispositivos",
    };

    protected override void OnInitialized() => LoadDevices();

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

        error = message = mixPath = null;
        state = RecordingState.Recording;
        try
        {
            var result = await Session.Start(microphoneId, outputId);
            duration = result.Duration;
            mixPath = result.MixPath;

            if (result.MixError is { } mixError)
                error = $"No se pudo guardar el archivo de audio. {mixError} {result.CaptureError}".TrimEnd();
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
            state = RecordingState.Ready;
        }
    }

    private async Task StopAsync()
    {
        if (state != RecordingState.Recording)
            return;

        state = RecordingState.Saving;
        await Session.StopAsync();
    }

    private void OpenMix() => OpenSavedLocation(folder: false);

    private void OpenFolder() => OpenSavedLocation(folder: true);

    private void OpenSavedLocation(bool folder)
    {
        if (mixPath is null)
            return;

        error = null;
        var path = folder ? Path.GetDirectoryName(mixPath)! : mixPath;
        var target = folder ? "la carpeta" : "el archivo";
        try
        {
            if (!(folder ? Directory.Exists(path) : File.Exists(path)))
            {
                error = $"Ya no se encuentra {target} en su ubicación original.";
                return;
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            error = $"Windows no pudo abrir {target}. {exception.Message}";
        }
    }

    private enum RecordingState { Ready, Recording, Saving }
}
