using System.Runtime.InteropServices;
using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

// One translucent layer over the live desktop. No bitmap of the user's screens is taken.
internal sealed class ScreenPicker : Form
{
    private readonly CaptureMode mode;
    private readonly Rectangle[] monitors = Screen.AllScreens.Select(screen => screen.Bounds).ToArray();
    private Point origin;
    private Rectangle monitor;
    private Rectangle selection;
    private bool dragging;

    public VideoTarget? Target { get; private set; }

    public ScreenPicker(CaptureMode mode)
    {
        this.mode = mode;
        Text = mode == CaptureMode.Area ? "Seleccionar área" : "Seleccionar pantalla";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        BackColor = Color.FromArgb(9, 17, 27);
        TransparencyKey = Color.Magenta;
        Opacity = .68;
        Cursor = mode == CaptureMode.Area ? Cursors.Cross : Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // WinForms can adjust the initial bounds when the monitors use different DPI settings.
        Bounds = SystemInformation.VirtualScreen;
        Activate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape)
            return base.ProcessCmdKey(ref msg, keyData);

        DialogResult = DialogResult.Cancel;
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (selection.IsEmpty)
        {
            var hint = mode == CaptureMode.Area
                ? "Arrastra para seleccionar un área en una pantalla.  Esc para cancelar."
                : "Haz clic en la pantalla que quieres grabar.  Esc para cancelar.";
            foreach (var bounds in monitors)
            {
                var line = RectangleToClient(bounds);
                line.Y += 36;
                line.Height = 48;
                TextRenderer.DrawText(e.Graphics, hint, Font, line, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }
            return;
        }

        var region = RectangleToClient(selection);
        e.Graphics.FillRectangle(Brushes.Magenta, region);
        using var border = new Pen(Color.White, 3);
        e.Graphics.DrawRectangle(border, region.X, region.Y, region.Width - 1, region.Height - 1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        origin = PointToScreen(e.Location);
        monitor = monitors.FirstOrDefault(bounds => bounds.Contains(origin));
        if (monitor.IsEmpty)
            return;

        dragging = true;
        Capture = true;
        UpdateSelection(origin);
    }

    private void UpdateSelection(Point point)
    {
        if (mode == CaptureMode.Monitor)
            selection = monitor;
        else
        {
            // Both end pixels are included. Clamp to the monitor where the drag began.
            selection = Rectangle.Intersect(monitor, Rectangle.FromLTRB(
                Math.Min(origin.X, point.X), Math.Min(origin.Y, point.Y),
                Math.Max(origin.X, point.X) + 1, Math.Max(origin.Y, point.Y) + 1));
        }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
            UpdateSelection(PointToScreen(e.Location));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging || e.Button != MouseButtons.Left)
            return;

        dragging = false;
        Capture = false;
        UpdateSelection(PointToScreen(e.Location));
        if (selection.Width >= 2 && selection.Height >= 2)
        {
            Update();
            switch (ConfirmSelection())
            {
                case DialogResult.OK:
                    var handle = MonitorFromPoint(origin, 0);
                    if (handle == 0 || Screen.FromPoint(origin).Bounds != monitor)
                    {
                        MessageBox.Show(this, "La pantalla cambió. Inicia la selección de nuevo.", Text);
                        DialogResult = DialogResult.Cancel;
                        return;
                    }
                    Target = new VideoTarget(mode, handle, selection.Left - monitor.Left,
                        selection.Top - monitor.Top, monitor.Right - selection.Right, monitor.Bottom - selection.Bottom);
                    DialogResult = DialogResult.OK;
                    return;
                case DialogResult.Retry:
                    break;
                default:
                    DialogResult = DialogResult.Cancel;
                    return;
            }
        }
        selection = Rectangle.Empty;
        Invalidate();
    }

    private DialogResult ConfirmSelection()
    {
        var label = mode == CaptureMode.Area ? "Área" : "Pantalla completa";
        using var dialog = new Form
        {
            Text = $"{label} de {selection.Width} × {selection.Height} px",
            StartPosition = FormStartPosition.Manual,
            Location = monitor.Location,
            FormBorderStyle = FormBorderStyle.FixedToolWindow,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ShowInTaskbar = false, TopMost = true
        };
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Padding = new Padding(8)
        };
        var start = new Button { Text = "&Iniciar", AutoSize = true, DialogResult = DialogResult.OK };
        var retry = new Button { Text = "&Volver a elegir", AutoSize = true, DialogResult = DialogResult.Retry };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([start, retry, cancel]);
        dialog.Controls.Add(actions);
        dialog.AcceptButton = start;
        dialog.CancelButton = cancel;
        dialog.Load += (_, _) =>
        {
            var x = monitor.Left + (monitor.Width - dialog.Width) / 2;
            var y = selection.Top - dialog.Height - 12;
            if (y < monitor.Top)
                y = selection.Bottom + dialog.Height + 12 <= monitor.Bottom ? selection.Bottom + 12 : monitor.Top + 12;
            dialog.Location = new Point(x, y);
        };
        return dialog.ShowDialog(this);
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);
}
