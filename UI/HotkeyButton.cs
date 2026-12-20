using System.ComponentModel;

namespace RegionRec;

sealed class HotkeyButton : Button
{
    Keys hotkey;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Keys Hotkey
    {
        get => hotkey;
        set { hotkey = value; Text = Describe(value); }
    }

    public HotkeyButton(string action, Keys value)
    {
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Size = new Size(200, 28);
        Hotkey = value;
        Click += (_, _) =>
        {
            using var prompt = new KeyPrompt(action, Hotkey);
            if (prompt.ShowDialog(FindForm()) == DialogResult.OK) Hotkey = prompt.Picked;
        };
    }

    public static string Describe(Keys k) => k == Keys.None ? "None" : new KeysConverter().ConvertToInvariantString(k)!;
}
