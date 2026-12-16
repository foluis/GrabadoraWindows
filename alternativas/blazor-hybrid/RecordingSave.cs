using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSave(RecordingName name, string extension)
{
    public string FileName { get; private set; } =
        (name.ValidationError is not null || string.IsNullOrWhiteSpace(name.Text) ? name.DefaultName : name.Text.Trim()) + extension;
    public bool IsProcessing { get; private set; } = true;
    public string? FilePath { get; private set; }
    public string? Warning { get; private set; }
    public string? Error { get; private set; }

    public async Task FinishAsync(Task<MeetingRecordingResult> recording)
    {
        try
        {
            var result = await recording;
            if (result.MixPath is { } path)
            {
                FilePath = path;
                if (name.ValidationError is { } validation)
                {
                    Warning = $"{validation} Se usó el nombre predeterminado.";
                    name.Text = name.DefaultName;
                }
                try
                {
                    // The destination can be slow or on a network drive.
                    FilePath = await Task.Run(() => name.Rename(path));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Warning = $"Se conservó el archivo con el nombre original. {error.Message}";
                }
                FileName = Path.GetFileName(FilePath);
            }

            if (result.MixError is { } mixError)
                Error = $"No se pudo guardar la grabación. {mixError} {result.CaptureError}".TrimEnd();
            else if (result.CaptureError is { } captureError)
                Error = FilePath is null ? $"La captura se interrumpió. {captureError}" : $"Grabación parcial. {captureError}";
            else if (result.HasSilentTrack)
                Warning = $"{Warning} Windows reportó silencio en una o ambas pistas. Revisa los dispositivos y escucha el archivo.".TrimStart();
        }
        catch (Exception error)
        {
            Error = $"No se pudo completar la grabación. {error.Message}";
        }
        finally
        {
            IsProcessing = false;
        }
    }
}
