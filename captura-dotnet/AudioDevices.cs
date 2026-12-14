using NAudio.CoreAudioApi;

namespace Captura.DotNet;

public sealed record AudioDevice(string Id, string Name, bool IsDefault, bool IsCommunicationsDefault);

public static class AudioDevices
{
    public static IReadOnlyList<AudioDevice> Inputs() => Enumerate(DataFlow.Capture);
    public static IReadOnlyList<AudioDevice> Outputs() => Enumerate(DataFlow.Render);

    private static List<AudioDevice> Enumerate(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var multimedia = enumerator.HasDefaultAudioEndpoint(flow, Role.Multimedia)
            ? enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia) : null;
        using var communications = enumerator.HasDefaultAudioEndpoint(flow, Role.Communications)
            ? enumerator.GetDefaultAudioEndpoint(flow, Role.Communications) : null;

        var devices = new List<AudioDevice>();
        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (device)
            {
                devices.Add(new AudioDevice(
                    device.ID, device.FriendlyName, device.ID == multimedia?.ID, device.ID == communications?.ID));
            }
        }

        return devices.OrderByDescending(device => device.IsDefault).ThenBy(device => device.Name).ToList();
    }
}
