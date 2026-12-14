using System.Globalization;
using System.Text.RegularExpressions;

namespace Captura.DotNet;

public sealed class RecordingName
{
    public string DefaultName { get; } = "Grabacion_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm", CultureInfo.InvariantCulture);
    public string Text { get; set; }

    public RecordingName() => Text = DefaultName;

    private string BaseName => string.IsNullOrWhiteSpace(Text) ? DefaultName : Text.Trim();

    public string? ValidationError
    {
        get
        {
            var name = BaseName;
            if (name.Length > 240)
                return "El nombre puede tener hasta 240 caracteres.";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.'))
                return "Quita los caracteres no válidos de Windows o el punto final.";
            var device = name.Split('.')[0].TrimEnd();
            if (Regex.IsMatch(device, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return "Windows reserva ese nombre. Elige otro.";
            return null;
        }
    }

    public string Rename(string source)
    {
        if (ValidationError is { } error)
            throw new ArgumentException(error);

        var target = Path.Combine(Path.GetDirectoryName(source)!, BaseName + Path.GetExtension(source));
        return MoveUnique(source, target);
    }

    internal static string MoveUnique(string source, string target)
    {
        var candidate = target;
        for (var suffix = 2; ; suffix++)
        {
            if (source == candidate && File.Exists(source))
                return source;
            try
            {
                File.Move(source, candidate);
                return candidate;
            }
            catch (IOException) when (File.Exists(source) && (File.Exists(candidate) || Directory.Exists(candidate)))
            {
                candidate = $"{Path.ChangeExtension(target, null)}_{suffix}{Path.GetExtension(target)}";
            }
        }
    }
}
