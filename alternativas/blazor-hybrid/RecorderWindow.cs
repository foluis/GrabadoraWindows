using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Extensions.DependencyInjection;

namespace Grabadora.BlazorHybrid;

internal sealed class RecorderWindow : Form
{
    private readonly RecordingSession session;
    private bool closingAfterRecording;

    public RecorderWindow(IServiceProvider services)
    {
        session = services.GetRequiredService<RecordingSession>();
        session.Owner = this;
        Text = "Grabadora Windows";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;

        var settings = services.GetRequiredService<RecordingSettings>();
        var menu = new MenuStrip();
        var fileMenu = new ToolStripMenuItem("&Archivo");
        var settingsItem = new ToolStripMenuItem("&Configuración…");
        settingsItem.Click += (_, _) =>
        {
            using var dialog = new SettingsWindow(settings);
            dialog.ShowDialog(this);
        };
        fileMenu.DropDownItems.Add(settingsItem);
        menu.Items.Add(fileMenu);
        MainMenuStrip = menu;

        var view = new BlazorWebView
        {
            Dock = DockStyle.Fill,
            HostPage = "wwwroot/index.html",
            Services = services,
        };
        view.RootComponents.Add<RecorderPanel>("#app");
        Controls.Add(view);
        Controls.Add(menu);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Wait for the window handle so the scale belongs to the selected monitor.
        var area = Screen.FromControl(this).WorkingArea;
        var margin = LogicalToDeviceUnits(8);
        area.Inflate(-margin, -margin);
        var minimum = LogicalToDeviceUnits(new Size(440, 500));
        MinimumSize = new Size(Math.Min(minimum.Width, area.Width), Math.Min(minimum.Height, area.Height));
        var preferred = SizeFromClientSize(LogicalToDeviceUnits(new Size(840, 800)));
        var width = Math.Min(preferred.Width, area.Width);
        var height = Math.Min(preferred.Height, area.Height);
        Bounds = new Rectangle(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2, width, height);
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || session.ActiveRecording is not { IsCompleted: false } pending)
            return;

        e.Cancel = true;
        if (closingAfterRecording)
            return;

        closingAfterRecording = true;
        Text = "Grabadora Windows — Guardando…";
        try
        {
            await session.StopAsync();
            var result = await pending;
            if ((result.CaptureError ?? result.MixError) is { } error)
                ShowSaveError(error);
        }
        catch (Exception error)
        {
            ShowSaveError(error.Message);
        }

        Close();
    }

    private void ShowSaveError(string message) =>
        MessageBox.Show(this, message, "Error al guardar", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
