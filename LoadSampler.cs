using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// One sampler shared by all new tabs. No process names leave this class.
sealed class LoadSampler : IDisposable
{
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo {
        public uint Size,Used;
        public ulong Physical,Available,PageFile,FreePageFile,Virtual,FreeVirtual,Extended;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);
    public int? Ram()
    {
        var info=new MemoryInfo{Size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
        return GlobalMemoryStatusEx(ref info)?(int?)info.Used:null;
    }
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)]
    static extern uint PdhOpenQueryW(string source, IntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)]
    static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")]
    static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format,
        ref uint bytes, out uint count, IntPtr output);

    [StructLayout(LayoutKind.Sequential)]
    struct Item
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    long lastIdle, lastTotal;
    IntPtr query, counter;
    IntPtr buffer;
    uint capacity;
    readonly Dictionary<string,double> totals=new Dictionary<string,double>();

    public int? Cpu()
    {
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) return null;
        long total = kernel + user, elapsed = total - lastTotal;
        long busy = elapsed - (idle - lastIdle);
        bool primed = lastTotal != 0;
        lastTotal = total;
        lastIdle = idle;
        if (!primed || elapsed <= 0) return null;
        return Percent(100.0 * busy / elapsed);
    }

    static int Percent(double n)
    {
        return (int)Math.Round(Math.Min(100, Math.Max(0, n)));
    }

    public int? Gpu()
    {
        const uint MoreData = 0x800007d2, FormatDouble = 0x200;
        if (query == IntPtr.Zero)
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) return null;
            if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage",
                IntPtr.Zero, out counter) != 0) { Dispose(); return null; }
            PdhCollectQueryData(query);
            return null;
        }
        if (PdhCollectQueryData(query) != 0) { Dispose(); return null; }
        uint bytes = 0, count;
        if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref bytes, out count, IntPtr.Zero) != MoreData
            || bytes == 0 || bytes > 64*1024*1024) return null;
        if(bytes>capacity)
        {
            if(buffer!=IntPtr.Zero)Marshal.FreeHGlobal(buffer);
            buffer=IntPtr.Zero;capacity=0;
            buffer=Marshal.AllocHGlobal((int)bytes);
            capacity=bytes;
        }
        bytes=capacity;
        totals.Clear();
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref bytes, out count, buffer) != 0) return null;
            int size = Marshal.SizeOf(typeof(Item));
            double peak = -1;
            for (int i = 0; i < count; i++)
            {
                var item = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, i*size), typeof(Item));
                if (item.Status > 1 || item.Name == IntPtr.Zero || double.IsNaN(item.Value)) continue;
                string name = Marshal.PtrToStringUni(item.Name);
                int start = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                int end = name.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                if (start < 0 || end <= start) continue;
                // Sum processes using the same physical engine, then select the busiest engine.
                string key = name.Substring(start, end-start);
                double previous;
                totals.TryGetValue(key, out previous);
                totals[key] = previous + item.Value;
                peak = Math.Max(peak, totals[key]);
            }
            if (peak < 0) return null;
            return Percent(peak);
    }

    public void CloseGpu()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        if(buffer!=IntPtr.Zero)Marshal.FreeHGlobal(buffer);
        buffer=IntPtr.Zero;capacity=0;
        query = counter = IntPtr.Zero;
    }
    public void Dispose()
    {
        CloseGpu();
        lastTotal = 0;
    }
}
