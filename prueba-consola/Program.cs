using System.Text;
using Captura.DotNet;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length > 0 && (args[0] is not "--list" || args.Length != 1))
{
    Console.Error.WriteLine("Uso: Prueba.Consola [--list]");
    return 2;
}

try
{
    var microphones = AudioDevices.Inputs();
    var outputs = AudioDevices.Outputs();
    ShowDevices("Micrófonos", microphones);
    ShowDevices("Salidas", outputs);

    if (args.Length == 1)
        return 0;

    if (Console.IsInputRedirected)
    {
        Console.Error.WriteLine("Ejecuta la prueba desde una terminal interactiva.");
        return 2;
    }

    if (microphones.Count == 0 || outputs.Count == 0)
    {
        Console.Error.WriteLine("Windows debe mostrar al menos un micrófono y una salida activos.");
        return 1;
    }

    var microphone = SelectDevice("micrófono", microphones);
    var output = SelectDevice("salida", outputs);
    if (microphone is null || output is null)
        return 0;

    var localFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    var outputDirectory = Path.Combine(localFolder, "GrabadoraWindows", "grabaciones");

    Console.WriteLine();
    Console.WriteLine($"Micrófono: {microphone.Name}");
    Console.WriteLine($"Salida:    {output.Name}");
    Console.WriteLine($"Carpeta:   {outputDirectory}");
    Console.Write("Pulsa Enter para grabar o escribe Q para salir: ");
    if (Console.ReadLine() is not "")
        return 0;

    using var stop = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stop.Cancel();
    };
    Console.CancelKeyPress += onCancel;

    RecordingResult result;
    try
    {
        var recording = DualRecorder.RecordAsync(outputDirectory, microphone.Id, output.Id, stop.Token);
        if (!recording.IsCompleted)
        {
            Console.WriteLine("Grabando. Pulsa Enter o Ctrl+C para detener.");
            var input = Task.Run(Console.ReadLine);
            if (await Task.WhenAny(input, recording) == input)
            {
                Console.WriteLine("Guardando las pistas y la mezcla...");
                await stop.CancelAsync();
            }
        }

        result = await recording;
    }
    finally
    {
        Console.CancelKeyPress -= onCancel;
    }

    Console.WriteLine($"Duración de la sesión: {result.Duration.TotalSeconds:F1} s");
    ShowTrack(result.Microphone);
    ShowTrack(result.Output);
    if (result.CaptureError is { } error)
    {
        Console.Error.WriteLine($"Grabación parcial: {error}");
        return 1;
    }

    if (result.MixError is { } mixError)
    {
        Console.Error.WriteLine($"Se guardaron las pistas por separado. Error al crear reunion.wav: {mixError}");
        return 1;
    }

    Console.WriteLine($"Mezcla: {result.MixPath}");

    return result.Microphone.SignalPackets > 0 && result.Output.SignalPackets > 0 ? 0 : 1;
}
catch (OperationCanceledException)
{
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Error de la prueba: {error.Message}");
    return 1;
}

static void ShowDevices(string title, IReadOnlyList<AudioDevice> devices)
{
    Console.WriteLine(title);
    for (var index = 0; index < devices.Count; index++)
    {
        var device = devices[index];
        var multimedia = device.IsDefault ? " [predeterminado]" : "";
        var communications = device.IsCommunicationsDefault ? " [comunicaciones]" : "";
        Console.WriteLine($"  {index + 1}. {device.Name}{multimedia}{communications}");
    }

    if (devices.Count == 0)
        Console.WriteLine("  Windows no reporta dispositivos activos.");
}

static AudioDevice? SelectDevice(string kind, IReadOnlyList<AudioDevice> devices)
{
    while (true)
    {
        Console.Write($"Selecciona el {kind} (1–{devices.Count}, Q para salir): ");
        var input = Console.ReadLine()?.Trim();
        if (input is null || input.Equals("Q", StringComparison.OrdinalIgnoreCase))
            return null;

        if (int.TryParse(input, out var number) && number >= 1 && number <= devices.Count)
            return devices[number - 1];

        Console.WriteLine("Selecciona un número de la lista.");
    }
}

static void ShowTrack(CapturedTrack track)
{
    Console.WriteLine(track.Path);
    if (track.SignalPackets == 0)
        Console.WriteLine("  Windows no entregó paquetes que marcara como distintos de silencio.");
}
