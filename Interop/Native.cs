using System.Diagnostics;
using System.Runtime.InteropServices;

// System32 only, so a fake DLL next to the exe can't load
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace RegionRec;

static unsafe class Native
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")]
    public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);

    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    public static bool RegisterHotkey(IntPtr hWnd, int id, Keys k)
    {
        uint modifiers = 0x4000; // no repeat
        if ((k & Keys.Alt) != 0) modifiers |= 1;
        if ((k & Keys.Control) != 0) modifiers |= 2;
        if ((k & Keys.Shift) != 0) modifiers |= 4;
        return RegisterHotKey(hWnd, id, modifiers, (uint)(k & Keys.KeyCode));
    }

    public static bool TestHotkey(IntPtr hWnd, Keys k) => RegisterHotkey(hWnd, 99, k) && UnregisterHotKey(hWnd, 99);

    [StructLayout(LayoutKind.Sequential)]
    struct HeaderItem
    {
        public uint Mask;
        public int Width;
        public IntPtr Text, Bitmap;
        public int TextMax, Format;
        public IntPtr Param;
        public int Image, Order;
        public uint Type;
        public IntPtr Filter;
        public uint State;
    }

    [DllImport("user32.dll")]
    static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, void* lParam);

    public static void SetSortArrow(ListView list, int column, bool descending)
    {
        var header = SendMessageW(list.Handle, 0x101F, 0, null); // LVM_GETHEADER
        for (int i = 0; i < list.Columns.Count; i++)
        {
            var item = new HeaderItem { Mask = 0x4 }; // HDI_FORMAT
            SendMessageW(header, 0x120B, i, &item);   // HDM_GETITEMW
            item.Format &= ~0x600;
            if (i == column) item.Format |= descending ? 0x200 : 0x400; // HDF_SORTDOWN : HDF_SORTUP
            SendMessageW(header, 0x120C, i, &item);   // HDM_SETITEMW
        }
    }

    public static void DarkTitleBar(IntPtr hWnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hWnd, 20, ref on, sizeof(int));
    }

    // ddagrab uses DXGI's monitor order, not WinForms'

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory1(in Guid riid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential)]
    struct OutputDesc
    {
        public fixed char DeviceName[32];
        public int Left, Top, Right, Bottom;
        public int AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    static void** Vtbl(IntPtr p) => *(void***)p;

    public static int FindOutputIndex(string deviceName)
    {
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        if (CreateDXGIFactory1(in iid, out var factory) < 0) return -1;
        IntPtr adapter = default;
        try
        {
            // IDXGIFactory::EnumAdapters
            if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Vtbl(factory)[7])(factory, 0, &adapter) < 0) return -1;
            for (uint i = 0; ; i++)
            {
                IntPtr output;
                // IDXGIAdapter::EnumOutputs
                if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Vtbl(adapter)[7])(adapter, i, &output) < 0) return -1;
                OutputDesc desc;
                // IDXGIOutput::GetDesc
                int hr = ((delegate* unmanaged<IntPtr, OutputDesc*, int>)Vtbl(output)[7])(output, &desc);
                Marshal.Release(output);
                if (hr >= 0 && new string(desc.DeviceName) == deviceName) return (int)i;
            }
        }
        finally
        {
            if (adapter != default) Marshal.Release(adapter);
            Marshal.Release(factory);
        }
    }

    // kills ffmpeg if the app dies

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);
    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(IntPtr job, int infoClass, void* info, int length);
    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public fixed ulong IoInfo[6];
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    static readonly IntPtr Job = CreateKillOnCloseJob();

    static IntPtr CreateKillOnCloseJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        var limits = new ExtendedLimits { LimitFlags = 0x2000 }; // KILL_ON_JOB_CLOSE
        SetInformationJobObject(job, 9, &limits, sizeof(ExtendedLimits));
        return job;
    }

    public static void TieToThisProcess(Process p) => AssignProcessToJobObject(Job, p.Handle);
}
