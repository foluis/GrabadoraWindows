using Captura.DotNet;

namespace Grabadora.BlazorHybrid;

internal sealed class SettingsWindow : Form
{
    private readonly RecordingSettings settings;
    private readonly TextBox folder;
    private readonly ComboBox format;
    private readonly ComboBox videoFormat;

    public SettingsWindow(RecordingSettings settings)
    {
        this.settings = settings;
        Text = "Configuración";
        ClientSize = new Size(552, 290);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;

        var label = new Label { Text = "&Carpeta de grabaciones", AutoSize = true, Anchor = AnchorStyles.Left };
        folder = new TextBox { Text = settings.Folder, Dock = DockStyle.Fill };
        var browse = new Button { Text = "E&xaminar…", AutoSize = true, Anchor = AnchorStyles.Right };
        var formatLabel = new Label { Text = "Formato para solo &audio", AutoSize = true, Anchor = AnchorStyles.Left };
        format = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        format.Items.AddRange(["FLAC (sin pérdida)", "WAV"]);
        format.SelectedIndex = settings.Format == RecordingFormat.Wav ? 1 : 0;
        var videoLabel = new Label { Text = "Formato para &video con audio", AutoSize = true, Anchor = AnchorStyles.Left };
        videoFormat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        videoFormat.Items.AddRange(["MKV · 15 FPS (VP9 sin pérdida + H.264 compatible + FLAC)", "MP4 · 30 FPS (H.264 + AAC)"]);
        videoFormat.SelectedIndex = settings.VideoFormat == VideoFormat.Mp4 ? 1 : 0;
        var save = new Button { Text = "&Guardar", AutoSize = true };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var defaults = new Button { Text = "Usar carpeta predeterminada", AutoSize = true, Anchor = AnchorStyles.Left };

        browse.Click += (_, _) => Browse();
        defaults.Click += (_, _) => folder.Text = RecordingSettings.DefaultFolder;
        save.Click += (_, _) => SaveSettings();
        AcceptButton = save;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Dock = DockStyle.Fill,
        };
        buttons.Controls.AddRange([cancel, save]);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 7,
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int field = 0; field < 3; field++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(label, 0, 0);
        layout.SetColumnSpan(label, 2);
        layout.Controls.Add(folder, 0, 1);
        layout.Controls.Add(browse, 1, 1);
        layout.Controls.Add(formatLabel, 0, 2);
        layout.SetColumnSpan(formatLabel, 2);
        layout.Controls.Add(format, 0, 3);
        layout.SetColumnSpan(format, 2);
        layout.Controls.Add(videoLabel, 0, 4);
        layout.SetColumnSpan(videoLabel, 2);
        layout.Controls.Add(videoFormat, 0, 5);
        layout.SetColumnSpan(videoFormat, 2);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);
        buttons.Controls.Add(defaults);
        Controls.Add(layout);
    }

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Elige la carpeta donde se guardarán las grabaciones.",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(folder.Text) ? folder.Text : "",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            folder.Text = dialog.SelectedPath;
    }

    private void SaveSettings()
    {
        try
        {
            settings.Save(folder.Text,
                format.SelectedIndex == 1 ? RecordingFormat.Wav : RecordingFormat.Flac,
                videoFormat.SelectedIndex == 1 ? VideoFormat.Mp4 : VideoFormat.Mkv);
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, error.Message, "No se pudo guardar la configuración", MessageBoxButtons.OK, MessageBoxIcon.Error);
            folder.Focus();
        }
    }
}
