using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Extensions.DependencyInjection;

namespace Grabadora.BlazorHybrid;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var services = new ServiceCollection();
        services.AddWindowsFormsBlazorWebView();
        services.AddSingleton<RecordingSettings>();
        services.AddSingleton<RecordingSession>();

        using var provider = services.BuildServiceProvider();
        using var appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using var window = new RecorderWindow(provider);
        if (appIcon is not null)
            window.Icon = appIcon;
        Application.Run(window);
    }
}
