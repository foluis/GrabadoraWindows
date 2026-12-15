using System.Text.Json;
using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingSettings
{
    public const string DefaultFolder = @"C:\Temp\Gravaciones";
    private readonly string settingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GrabadoraWindows", "settings.json");

    public RecordingSettings()
    {
        try
        {
            var saved = File.Exists(settingsFile)
                ? JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(settingsFile))
                : new SavedSettings(File.ReadAllText(Path.Combine(Path.GetDirectoryName(settingsFile)!, "recording-folder.txt")).Trim(),
                    RecordingFormat.Flac);
            if (saved?.Folder is { } savedFolder && Path.IsPathFullyQualified(savedFolder))
                Folder = Path.GetFullPath(savedFolder);
            if (saved is not null && Enum.IsDefined(saved.Format))
                Format = saved.Format;
            if (saved is not null && Enum.IsDefined(saved.VideoFormat))
                VideoFormat = saved.VideoFormat;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            // Use the default until a valid destination is saved.
        }
    }

    public string Folder { get; private set; } = DefaultFolder;
    public RecordingFormat Format { get; private set; } = RecordingFormat.Flac;
    public VideoFormat VideoFormat { get; private set; } = VideoFormat.Mkv;
    public event Action? Changed;

    public void Save(string folder, RecordingFormat format, VideoFormat videoFormat)
    {
        folder = folder.Trim();
        if (!Path.IsPathFullyQualified(folder))
            throw new ArgumentException("Escribe o selecciona la ruta completa de una carpeta.");

        var fullPath = Path.GetFullPath(folder);
        Directory.CreateDirectory(fullPath);
        var settingsDirectory = Path.GetDirectoryName(settingsFile)!;
        Directory.CreateDirectory(settingsDirectory);
        var tempFile = Path.Combine(settingsDirectory, $".recording-settings-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempFile, JsonSerializer.Serialize(new SavedSettings(fullPath, format, videoFormat)));
            File.Move(tempFile, settingsFile, overwrite: true);
            Folder = fullPath;
            Format = format;
            VideoFormat = videoFormat;
        }
        finally
        {
            File.Delete(tempFile);
        }
        Changed?.Invoke();
    }

    private sealed record SavedSettings(string Folder, RecordingFormat Format, VideoFormat VideoFormat = VideoFormat.Mkv);
}
