namespace RegionRec;

sealed class FileNameTab : SettingsTab
{
    readonly TextBox name;
    readonly Label preview;

    public FileNameTab(Settings s) : base("File name")
    {
        name = Input(s.NamePattern, FileNames.Default);
        name.SelectionStart = name.TextLength; // tags go at the end by default
        preview = new Label { AutoSize = true, MaximumSize = new Size(330, 0), UseMnemonic = false };
        var reset = Theme.Button("Reset to default");
        reset.Size = new Size(130, 28);

        Row("File name", name);
        Row("Preview", preview);
        Wide(Legend());
        Row("", Note("Click a tag to insert it."));
        Row("", reset);

        name.TextChanged += (_, _) => OnChanged();
        reset.Click += (_, _) => { name.Text = FileNames.Default; name.SelectionStart = name.TextLength; };
    }

    string Pattern => name.Text.Trim() == "" ? FileNames.Default : name.Text.Trim();

    static string Example(string pattern) =>
        FileNames.Build(pattern, DateTime.Now, new Size(1920, 1080), new SourceWindow("ProgramName", "WindowsTitleName"));

    public override void Apply(Settings s) => s.NamePattern = Pattern;

    public override void RefreshView() => preview.Text = Example(Pattern) + ".mp4";

    TableLayoutPanel Legend()
    {
        var legend = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 4) };
        foreach (int width in new[] { 120, 170, 170 }) legend.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));

        void Line(Label tag, Label meaning, Label example)
        {
            int row = legend.RowCount++;
            legend.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            legend.Controls.Add(tag, 0, row);
            legend.Controls.Add(meaning, 1, row);
            legend.Controls.Add(example, 2, row);
        }
        Line(Cell("Tag", Theme.Faint), Cell("What it adds", Theme.Faint), Cell("Example", Theme.Faint));
        foreach (var (code, meaning) in FileNames.Codes)
        {
            var tag = Cell(code, Theme.Group);
            tag.Cursor = Cursors.Hand;
            tag.Click += (_, _) => name.SelectedText = code;
            Line(tag, Cell(meaning, Theme.Text), Cell(Example(code), Theme.Faint));
        }
        return legend;
    }

    static Label Cell(string text, Color color) =>
        new() { Text = text, ForeColor = color, AutoSize = true, UseMnemonic = false, Margin = new Padding(3) };
}
