using System.Diagnostics;

namespace RegionRec;

partial class MainForm
{
    readonly ImageList thumbs = new() { ColorDepth = ColorDepth.Depth32Bit };
    readonly Dictionary<string, Bitmap> thumbCache = [];
    readonly HashSet<string> thumbPending = [];
    readonly ToolStripButton viewButton = new() { TextAlign = ContentAlignment.MiddleLeft };
    readonly List<ToolStripMenuItem> sortItems = [];
    Bitmap? placeholder;

    void BuildList()
    {
        // ImageList tops out at 256
        float scale = Math.Min(DeviceDpi / 96f, 1.6f);
        thumbs.ImageSize = new Size((int)(160 * scale), (int)(90 * scale));
        list.LargeImageList = thumbs;
        list.ShowItemToolTips = true;
        viewButton.Click += (_, _) => { settings.Thumbnails = !settings.Thumbnails; ApplyView(); SaveSettings(); };
        side.Items.Add(viewButton);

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
        var fileItems = menu.Items.Cast<ToolStripItem>().ToList();
        // no column headers to click in thumbnail view
        var sortSeparator = new ToolStripSeparator();
        menu.Items.Add(sortSeparator);
        foreach (var by in Enum.GetValues<SortBy>())
        {
            var item = new ToolStripMenuItem($"Sort by {by.ToString().ToLowerInvariant()}");
            item.Click += (_, _) => SortList(by);
            sortItems.Add(item);
            menu.Items.Add(item);
        }
        menu.Opening += (_, e) =>
        {
            bool selected = list.SelectedItems.Count > 0, sorting = settings.Thumbnails;
            if (!selected && !sorting) { e.Cancel = true; return; }
            foreach (var i in fileItems) i.Visible = selected;
            sortSeparator.Visible = selected && sorting;
            for (int i = 0; i < sortItems.Count; i++)
            {
                sortItems[i].Visible = sorting;
                sortItems[i].Checked = (int)settings.SortBy == i;
            }
            menu.ShowCheckMargin = sorting;
        };
        list.ContextMenuStrip = menu;
        ApplyView(false); // filled once the window shows
    }

    void ApplyView(bool refresh = true)
    {
        list.View = settings.Thumbnails ? View.LargeIcon : View.Details;
        viewButton.Text = settings.Thumbnails ? "Show as list" : "Show thumbnails";
        if (refresh) RefreshList();
    }

    void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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
            var folder = new DirectoryInfo(settings.OutputFolder);
            var files = folder.EnumerateFiles("*.mp4").Concat(folder.EnumerateFiles("*.png"))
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
                var item = new ListViewItem([f.Name, f.LastWriteTime.ToString("g"), $"{f.Length / 1048576.0:0.0} MB"])
                {
                    Tag = f.FullName,
                    ImageKey = $"{f.FullName}|{f.LastWriteTimeUtc.Ticks}|{f.Length}", // new key when the file changes
                    ToolTipText = settings.Thumbnails ? $"{f.Name}\n{f.LastWriteTime:g}\n{f.Length / 1048576.0:0.0} MB" : ""
                };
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
        if (settings.Thumbnails) FillThumbnails();
        list.EndUpdate();
        if (!settings.Thumbnails) Native.SetSortArrow(list, (int)settings.SortBy, settings.SortDescending);
    }

    void FillThumbnails()
    {
        var keys = list.Items.Cast<ListViewItem>().Select(i => i.ImageKey).ToHashSet();
        foreach (var gone in thumbCache.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            thumbCache[gone].Dispose();
            thumbCache.Remove(gone);
        }
        placeholder ??= Thumbnails.Placeholder(thumbs.ImageSize);
        thumbs.Images.Clear();
        foreach (var key in keys)
        {
            thumbs.Images.Add(key, thumbCache.GetValueOrDefault(key) ?? placeholder);
            if (thumbCache.ContainsKey(key) || !IsHandleCreated || !thumbPending.Add(key)) continue; // results come back through the handle
            Thumbnails.Request(key[..key.IndexOf('|')], thumbs.ImageSize, bmp => OnUi(() => ThumbnailLoaded(key, bmp)));
        }
    }

    void ThumbnailLoaded(string key, Bitmap? bmp)
    {
        thumbPending.Remove(key);
        if (bmp == null) return; // keep the placeholder
        thumbCache[key] = bmp;
        int index = thumbs.Images.IndexOfKey(key);
        if (index < 0) return;
        thumbs.Images[index] = bmp;
        thumbs.Images.SetKeyName(index, key);
        foreach (ListViewItem item in list.Items)
            if (item.ImageKey == key) list.RedrawItems(item.Index, item.Index, false);
    }

    void SortList(SortBy column)
    {
        settings.SortDescending = settings.SortBy == column ? !settings.SortDescending : column != SortBy.Name;
        settings.SortBy = column;
        RefreshList();
        SaveSettings();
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
