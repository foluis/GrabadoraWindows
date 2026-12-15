using System.Runtime.InteropServices;
using System.Text;
using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal static class VideoPicker
{
    public static VideoTarget? Pick(Form owner, CaptureMode mode)
    {
        if (mode == CaptureMode.Window)
            return PickWindow(owner);

        if (mode is not (CaptureMode.Area or CaptureMode.Monitor))
            throw new ArgumentOutOfRangeException(nameof(mode));

        using var overlay = new ScreenPicker(mode);
        return overlay.ShowDialog() == DialogResult.OK ? overlay.Target : null;
    }

    private static VideoTarget? PickWindow(Form owner)
    {
        using var dialog = new Form
        {
            Text = "Grabar una ventana",
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(600, 360),
            MinimumSize = new Size(380, 260),
            Padding = new Padding(14),
        };
        var hint = new Label { Dock = DockStyle.Top, Height = 48 };
        var windows = new ListBox
        {
            Dock = DockStyle.Fill, HorizontalScrollbar = true,
            IntegralHeight = false, DisplayMember = nameof(WindowChoice.Title)
        };
        var start = new Button { Text = "&Iniciar", AutoSize = true, Enabled = false };
        var refresh = new Button { Text = "&Actualizar", AutoSize = true };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0),
            FlowDirection = FlowDirection.RightToLeft
        };
        actions.Controls.AddRange([cancel, start, refresh]);
        dialog.Controls.AddRange([windows, hint, actions]);
        dialog.AcceptButton = start;
        dialog.CancelButton = cancel;

        void RefreshList()
        {
            windows.Items.Clear();
            EnumWindows((handle, _) =>
            {
                if (GetChoice(handle) is { } choice)
                    windows.Items.Add(choice);
                return true;
            }, 0);
            windows.ClearSelected();
            start.Enabled = false;
            hint.Text = windows.Items.Count == 0
                ? "No hay ventanas disponibles. Abre o restaura una ventana y pulsa Actualizar."
                : "Selecciona una ventana abierta. Mantenla sin minimizar mientras grabas.";
        }

        VideoTarget? selected = null;
        windows.SelectedIndexChanged += (_, _) => start.Enabled = windows.SelectedItem is WindowChoice;
        refresh.Click += (_, _) => RefreshList();
        start.Click += (_, _) =>
        {
            if (windows.SelectedItem is not WindowChoice choice)
                return;

            // Recheck identity at confirmation. A closed window's handle can be reused.
            if (GetChoice(choice.Handle) is not { } current || current.ProcessId != choice.ProcessId)
            {
                RefreshList();
                hint.Text = "La ventana ya no está disponible. Selecciona otra o vuelve a actualizar.";
                return;
            }
            selected = new VideoTarget(CaptureMode.Window, choice.Handle);
            dialog.DialogResult = DialogResult.OK;
        };
        RefreshList();
        return dialog.ShowDialog(owner) == DialogResult.OK ? selected : null;
    }

    private sealed record WindowChoice(nint Handle, uint ProcessId, string Title);

    private static WindowChoice? GetChoice(nint handle)
    {
        const int DwmwaCloaked = 14;
        const int GwlExStyle = -20;
        const int WsExToolWindow = 0x80;

        GetWindowThreadProcessId(handle, out var pid);
        if (pid == 0 || pid == Environment.ProcessId || !IsWindowVisible(handle) || IsIconic(handle)
            || handle == GetShellWindow() || (GetWindowLongW(handle, GwlExStyle) & WsExToolWindow) != 0
            || (DwmGetWindowAttribute(handle, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
            || (GetWindowDisplayAffinity(handle, out var affinity) && affinity != 0))
            return null;

        var caption = new StringBuilder(1024);
        GetWindowTextW(handle, caption, caption.Capacity);
        var title = caption.ToString().Trim();
        return title.Length == 0 ? null : new WindowChoice(handle, pid, title);
    }

    private delegate bool EnumWindowsCallback(nint handle, nint data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint handle);

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint handle, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetWindowTextW(nint handle, StringBuilder text, int size);

    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(nint handle, out uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint handle, int attribute, out int value, int size);
}
