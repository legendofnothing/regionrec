using System.Diagnostics;

namespace RegionRec;

partial class MainForm
{
    void BuildList()
    {
        list.Dock = DockStyle.Fill;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.HeaderStyle = ColumnHeaderStyle.Clickable;
        list.BorderStyle = BorderStyle.None;
        list.BackColor = Theme.Panel;
        list.ForeColor = Theme.Text;
        list.Columns.Add("Name", 270);
        list.Columns.Add("Date recorded", 120);
        list.Columns.Add("Size", 75, HorizontalAlignment.Right);
        list.ColumnClick += (_, e) => SortList((SortBy)e.Column);
        list.DoubleClick += (_, _) => WithSelected(Open);
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) WithSelected(Open);
            else if (e.Control && e.KeyCode == Keys.C) WithSelected(CopyFile);
        };
        // drag into a chat
        list.ItemDrag += (_, _) => WithSelected(p =>
            list.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { p }), DragDropEffects.Copy));

        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ShowImageMargin = false };
        menu.Items.Add("Copy file", null, (_, _) => WithSelected(CopyFile));
        menu.Items.Add("Open", null, (_, _) => WithSelected(Open));
        menu.Items.Add("Show in folder", null, (_, _) => WithSelected(p => Process.Start(Explorer, $"/select,\"{p}\"")));
        menu.Opening += (_, e) => e.Cancel = list.SelectedItems.Count == 0;
        list.ContextMenuStrip = menu;
    }

    void WithSelected(Action<string> action)
    {
        if (list.SelectedItems.Count == 0) return;
        var path = (string)list.SelectedItems[0].Tag!;
        if (File.Exists(path)) action(path); else RefreshList();
    }

    void RefreshList()
    {
        var selected = list.SelectedItems.Count > 0 ? (string)list.SelectedItems[0].Tag! : null;
        list.BeginUpdate();
        list.Items.Clear();
        list.Groups.Clear();
        try
        {
            var files = new DirectoryInfo(settings.OutputFolder).EnumerateFiles("*.mp4")
                .Where(f => !recorder.IsRecording || f.FullName != recorder.FilePath);
            Comparison<FileInfo> order = settings.SortBy switch
            {
                SortBy.Name => (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name),
                SortBy.Size => (a, b) => a.Length.CompareTo(b.Length),
                _ => (a, b) => a.LastWriteTime.CompareTo(b.LastWriteTime)
            };
            var sorted = files.ToList();
            sorted.Sort(settings.SortDescending ? (a, b) => order(b, a) : order);

            ListViewGroup? group = null;
            foreach (var f in sorted)
            {
                // creation date changes when copied
                var item = new ListViewItem([f.Name, f.LastWriteTime.ToString("g"), $"{f.Length / 1048576.0:0.0} MB"]) { Tag = f.FullName };
                if (settings.SortBy == SortBy.Date)
                {
                    var period = Period(f.LastWriteTime, DateTime.Today);
                    if (group?.Header != period) list.Groups.Add(group = new ListViewGroup(period));
                    item.Group = group;
                }
                list.Items.Add(item);
                if (f.FullName == selected) item.Selected = true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        list.EndUpdate();
        Native.SetSortArrow(list, (int)settings.SortBy, settings.SortDescending);
    }

    void SortList(SortBy column)
    {
        settings.SortDescending = settings.SortBy == column ? !settings.SortDescending : column != SortBy.Name;
        settings.SortBy = column;
        RefreshList();
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // same groups as Explorer
    static string Period(DateTime time, DateTime today)
    {
        var week = today.AddDays(-(((int)today.DayOfWeek - (int)System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7));
        var month = new DateTime(today.Year, today.Month, 1);
        if (time >= today) return "Today";
        if (time >= today.AddDays(-1)) return "Yesterday";
        if (time >= week) return "Earlier this week";
        if (time >= week.AddDays(-7)) return "Last week";
        if (time >= month) return "Earlier this month";
        if (time >= month.AddMonths(-1)) return "Last month";
        return time.Year == today.Year ? "Earlier this year" : "A long time ago";
    }
}
