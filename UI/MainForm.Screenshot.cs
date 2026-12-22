using System.Collections.Specialized;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RegionRec;

partial class MainForm
{
    void ScreenshotRegion()
    {
        if (selecting) return;
        selecting = true;
        bool wasVisible = Visible && WindowState != FormWindowState.Minimized;
        try
        {
            if (wasVisible) { Hide(); Application.DoEvents(); Thread.Sleep(60); } // let the desktop repaint
            using var selector = new RegionSelector(new Size(2, 2));
            if (selector.ShowDialog() != DialogResult.OK) { if (wasVisible) ShowWindow(); return; }
            using var image = selector.Snapshot();
            SaveScreenshot(image, selector.Selected);
            if (wasVisible) ShowWindow();
        }
        finally { selecting = false; }
    }

    void SaveScreenshot(Bitmap image, Rectangle area)
    {
        string path;
        try
        {
            Directory.CreateDirectory(settings.OutputFolder);
            var name = FileNames.Build(settings.NamePattern, DateTime.Now, area.Size, SourceWindow.InMiddleOf(area));
            path = FileNames.Unique(settings.OutputFolder, name, ".png");
            image.Save(path, ImageFormat.Png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException)
        {
            ShowWindow();
            MessageBox.Show(this, e.Message, "Could not save the screenshot", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        RefreshList();

        if (settings.CopyWhenDone)
        {
            // image for chats and editors, file for Explorer
            var data = new DataObject();
            data.SetImage(image);
            data.SetFileDropList(new StringCollection { path });
            try { Clipboard.SetDataObject(data, true); }
            catch (ExternalException) { } // clipboard in use
        }
        tray.ShowBalloonTip(3000, "Screenshot saved",
            $"{area.Width} x {area.Height}" + (settings.CopyWhenDone ? ", copied. Paste it in your chat." : ""), ToolTipIcon.None);
    }
}
