using System.Runtime.InteropServices;

namespace Grabadora.BlazorHybrid;

internal sealed class RecordingBar : Form
{
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 250 };
    private readonly RecordingSession session;
    private readonly Label time;
    private readonly Button pauseButton;
    private readonly Button stopButton;

    public RecordingBar(RecordingSession session)
    {
        this.session = session;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Grabación en curso";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(21, 42, 64);
        ForeColor = Color.White;
        ClientSize = new Size(410, 48);
        Padding = new Padding(7);

        time = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.SizeAll,
            AccessibleName = "Tiempo de grabación"
        };
        pauseButton = new Button
        {
            Dock = DockStyle.Right, Width = 106,
            BackColor = Color.FromArgb(38, 79, 111), FlatStyle = FlatStyle.Flat
        };
        pauseButton.FlatAppearance.BorderSize = 0;
        pauseButton.Click += async (_, _) => await session.TogglePauseAsync();
        stopButton = new Button
        {
            Text = "■  Detener", Dock = DockStyle.Right, Width = 95,
            BackColor = Color.FromArgb(152, 46, 71), FlatStyle = FlatStyle.Flat
        };
        stopButton.FlatAppearance.BorderSize = 0;
        stopButton.Click += async (_, _) => await StopOnceAsync();
        Controls.AddRange([time, pauseButton, stopButton]);
        ResumeLayout();
        clock.Tick += (_, _) => UpdateTime();
        session.PauseChanged += UpdatePause;
        session.Saving += ShowSaving;

        Point dragOrigin = default;
        time.MouseDown += (_, e) => dragOrigin = new Point(time.Left + e.X, time.Top + e.Y);
        time.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || !time.Capture)
                return;

            // Keep the stop button accessible, including when moving across monitors.
            var pointer = Cursor.Position;
            var area = Screen.FromPoint(pointer).WorkingArea;
            Location = new Point(
                Math.Clamp(pointer.X - dragOrigin.X, area.Left, Math.Max(area.Left, area.Right - Width)),
                Math.Clamp(pointer.Y - dragOrigin.Y, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const uint WdaExcludeFromCapture = 0x11;
        SetWindowDisplayAffinity(Handle, WdaExcludeFromCapture);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + LogicalToDeviceUnits(12));
        UpdatePause();
    }

    private void UpdatePause()
    {
        if (!stopButton.Enabled)
            return;

        pauseButton.Enabled = !session.IsChangingPause;
        pauseButton.Text = session.IsPaused ? "▶  Reanudar" : "Ⅱ  Pausar";
        time.ForeColor = session.IsPaused ? Color.FromArgb(255, 215, 136) : Color.White;
        clock.Enabled = !session.IsPaused;
        UpdateTime();
    }

    private void UpdateTime()
    {
        var status = session.IsChangingPause
            ? session.IsPaused ? "Reanudando…" : "Pausando…"
            : session.IsPaused ? "En pausa" : "Grabando";
        time.Text = $@"●  {status}   {session.Elapsed:hh\:mm\:ss}";
    }

    private void ShowSaving()
    {
        pauseButton.Enabled = stopButton.Enabled = false;
        clock.Stop();
        time.Text = "Guardando…";
    }

    private async Task StopOnceAsync()
    {
        if (!stopButton.Enabled)
            return;

        ShowSaving();
        await session.StopAsync();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            _ = StopOnceAsync();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            session.PauseChanged -= UpdatePause;
            session.Saving -= ShowSaving;
            clock.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(nint handle, uint affinity);
}
