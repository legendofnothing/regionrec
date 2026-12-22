using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace RegionRec;

// same thumbnails Explorer shows, from its cache when it has them
static unsafe class Thumbnails
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, in Guid riid, out IntPtr item);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    struct NativeSize { public int Width, Height; }

    static readonly BlockingCollection<(string Path, Size Size, Action<Bitmap?> Done)> Queue = [];

    static Thumbnails() => new Thread(() =>
    {
        foreach (var (path, size, done) in Queue.GetConsumingEnumerable()) done(Load(path, size));
    }) { IsBackground = true, Name = "Thumbnails" }.Start();

    // done runs on the worker thread
    public static void Request(string path, Size size, Action<Bitmap?> done) => Queue.Add((path, size, done));

    static Bitmap? Load(string path, Size size)
    {
        var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"); // IShellItemImageFactory
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, in iid, out var factory) < 0) return null;
        IntPtr hbitmap = default;
        try
        {
            var want = new NativeSize { Width = size.Width, Height = size.Height };
            // IShellItemImageFactory::GetImage, SIIGBF_THUMBNAILONLY so no file icons
            if (((delegate* unmanaged<IntPtr, NativeSize, int, IntPtr*, int>)(*(void***)factory)[3])(factory, want, 0x8, &hbitmap) < 0) return null;
            using var frame = Image.FromHbitmap(hbitmap);
            return Fit(frame, size);
        }
        catch (Exception e) when (e is ExternalException or ArgumentException) { return null; }
        finally
        {
            if (hbitmap != default) DeleteObject(hbitmap);
            Marshal.Release(factory);
        }
    }

    // letterbox so every tile is the same shape
    static Bitmap Fit(Image frame, Size size)
    {
        var bmp = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Theme.Line);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        float scale = Math.Min((float)size.Width / frame.Width, (float)size.Height / frame.Height);
        int w = (int)(frame.Width * scale), h = (int)(frame.Height * scale);
        g.DrawImage(frame, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
        return bmp;
    }

    public static Bitmap Placeholder(Size size)
    {
        var bmp = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Theme.Line);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = size.Height / 5f, x = size.Width / 2f, y = size.Height / 2f;
        using var brush = new SolidBrush(Theme.Hover);
        g.FillPolygon(brush, [new PointF(x - s * 0.8f, y - s), new PointF(x - s * 0.8f, y + s), new PointF(x + s, y)]);
        return bmp;
    }
}
