namespace PhonePad.App;

internal static class Ui
{
    /// <summary>A fixed dialog that stacks its controls vertically and sizes itself to them.</summary>
    public static Form Dialog(string title, params Control[] rows)
    {
        var panel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Padding = new Padding(16),
        };
        panel.Controls.AddRange(rows);
        var form = new Form
        {
            Text = title,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
            TopMost = true,
        };
        form.Controls.Add(panel);
        return form;
    }

    public static Label Text(string text, float size = 0) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(3, 3, 3, 10),
        Font = size > 0 ? new Font(SystemFonts.MessageBoxFont!.FontFamily, size, FontStyle.Bold) : SystemFonts.MessageBoxFont,
    };

    public static Button Button(string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(100, 0) };
        button.Click += (_, _) => click();
        return button;
    }

    public static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 3, 0, 3) };
        row.Controls.AddRange(items);
        return row;
    }
}
