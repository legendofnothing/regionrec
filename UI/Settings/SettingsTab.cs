namespace RegionRec;

abstract class SettingsTab : TableLayoutPanel
{
    public string Title { get; }

    public event Action? Changed;

    protected SettingsTab(string title)
    {
        Title = title;
        Dock = DockStyle.Fill;
        ColumnCount = 2;
        Padding = new Padding(12, 6, 12, 0);
        AutoSize = true;
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
    }

    public abstract void Apply(Settings s);

    public virtual void RefreshView() { }

    protected void OnChanged()
    {
        RefreshView();
        Changed?.Invoke();
    }

    protected Label Row(string label, Control control)
    {
        int row = NextRow();
        var caption = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
        Controls.Add(caption, 0, row);
        Controls.Add(control, 1, row);
        return caption;
    }

    protected void Wide(Control control)
    {
        Controls.Add(control, 0, NextRow());
        SetColumnSpan(control, 2);
    }

    int NextRow()
    {
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return RowCount++;
    }

    protected static ComboBox Combo(string[] items, int selected)
    {
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill,
            BackColor = Theme.Panel, ForeColor = Theme.Text
        };
        c.Items.AddRange(items);
        c.SelectedIndex = selected;
        return c;
    }

    protected static CheckBox Check(string text, bool on) => new() { Text = text, Checked = on, AutoSize = true };

    protected static Label Note(string text, int width = 330) =>
        new() { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Theme.Faint };

    protected static TextBox Input(string text, string placeholder = "") => new()
    {
        Text = text, PlaceholderText = placeholder, Dock = DockStyle.Fill,
        BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle
    };

    protected static TextBox CodeBox(string text, int height, bool readOnly) => new()
    {
        Text = text, Multiline = true, ReadOnly = readOnly, Height = height, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
        BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9f)
    };

    // add its Parent, not the box
    protected static TextBox PathBox(string value, string placeholder, Action<TextBox> browse)
    {
        var box = Input(value, placeholder);
        var button = Theme.Button("...");
        button.Dock = DockStyle.Right;
        button.Width = 32;
        button.Click += (_, _) => browse(box);
        var panel = new Panel { Dock = DockStyle.Fill, Height = 24 };
        panel.Controls.Add(box);
        panel.Controls.Add(button);
        return box;
    }
}
