using System;
using System.IO;
using System.Runtime.InteropServices;
sealed class Recorder : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort format, channels; public uint rate, bytes; public ushort align, bits, extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr data; public uint length, used; public IntPtr user; public uint flags, loops; public IntPtr next, reserved;
    }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint id, ref Format format, IntPtr cb, IntPtr user, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr p, int n);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
    IntPtr h, p, data; int n = Marshal.SizeOf(typeof(Header)); bool ready;
    static void check(int v)
    {
        if (v != 0)
            throw new InvalidOperationException("Mikrofon tidak tersedia. Periksa izin dan perangkat input Windows.");
    }
    public void Start()
    {
        Format f = new Format { format = 1, channels = 1, rate = 16000, bytes = 32000, align = 2, bits = 16 };
        check(waveInOpen(out h, UInt32.MaxValue, ref f, IntPtr.Zero, IntPtr.Zero, 0));
        p = Marshal.AllocHGlobal(n);
        data = Marshal.AllocHGlobal(960000);
        Marshal.StructureToPtr(new Header { data = data, length = 960000 }, p, false);
        check(waveInPrepareHeader(h, p, n));
        ready = true;
        check(waveInAddBuffer(h, p, n));
        check(waveInStart(h));
    }
    public byte[] End()
    {
        check(waveInReset(h));
        int count = (int)((Header)Marshal.PtrToStructure(p, typeof(Header))).used;
        if (count < 4800 || count > 960000)
            throw new InvalidOperationException("Rekaman terlalu pendek.");
        byte[] pcm = new byte[count];
        Marshal.Copy(data, pcm, 0, count);
        return Wav(pcm);
    }
    public static byte[] Wav(byte[] pcm)
    {
        using (var m = new MemoryStream())
        using (var w = new BinaryWriter(m))
        {
            w.Write(0x46464952);
            w.Write(36 + pcm.Length);
            w.Write(0x45564157);
            w.Write(0x20746d66);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(16000);
            w.Write(32000);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(0x61746164);
            w.Write(pcm.Length);
            w.Write(pcm);
            return m.ToArray();
        }
    }
    public void Dispose()
    {
        if (h != IntPtr.Zero)
        {
            waveInReset(h);
            if (ready)
                waveInUnprepareHeader(h, p, n);
            waveInClose(h);
            h = IntPtr.Zero;
        }
        if (data != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(data);
            data = IntPtr.Zero;
        }
        if (p != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(p);
            p = IntPtr.Zero;
        }
    }
}
