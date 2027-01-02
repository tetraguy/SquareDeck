using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SquareDeck.Services;

/// <summary>
/// SquareDeck's own screenshots, without Game Bar: the picture Windows is showing is copied straight from the graphics
/// card (desktop duplication), so games in a borderless window and full screen both work, with no mouse pointer in it.
/// With HDR on, the picture is brought back to normal brightness so it doesn't come out washed out. When that isn't
/// possible, the older way of copying the screen is tried. Saved as a PNG in Videos\Captures, named after the game the
/// way Game Bar does, so every page that shows captures finds it.
/// </summary>
public static class ScreenGrab
{
    /// <summary>A copy of the screen the window in front is on, or null when nothing could be read. Not for the interface thread.</summary>
    public static BitmapSource? Take()
    {
        IntPtr monitor = MonitorFromWindow(GetForegroundWindow(), 2);
        // Windows only hands over HDR pictures to a thread that knows about each screen's own scaling.
        IntPtr before = IntPtr.Zero;
        try { before = SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (Exception) { }
        try
        {
            BitmapSource? picture = null;
            try { picture = Duplicate(monitor); }
            catch (Exception ex) { CrashLog.Write("Screenshot", ex); }
            return picture ?? CopyScreen(monitor);
        }
        finally { if (before != IntPtr.Zero) try { SetThreadDpiAwarenessContext(before); } catch (Exception) { } }
    }

    /// <summary>Saves a picture as "Game 2026-12-29 22-18-30.png" in the folder. Returns its path.</summary>
    public static string Save(BitmapSource picture, string folder, string game, DateTime when)
    {
        Directory.CreateDirectory(folder);
        string file = FileFor(folder, game, when, ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        // Written under another name first, so a page that's open never shows half a picture.
        string part = file + ".part";
        using (var output = File.Create(part)) encoder.Save(output);
        File.Move(part, file);
        return file;
    }

    /// <summary>The path for a capture of a game: named after it and the time, and not taken yet.</summary>
    public static string FileFor(string folder, string game, DateTime when, string extension)
    {
        var bad = Path.GetInvalidFileNameChars();
        string name = string.Join(" ", new string(game.Select(c => bad.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
        if (name.Length > 80) name = name[..80].Trim();
        if (name.Length == 0) name = extension == ".png" ? "Screenshot" : "Recording";
        string stem = Path.Combine(folder, $"{name} {when:yyyy-MM-dd HH-mm-ss}"), file = stem + extension;
        for (int n = 2; File.Exists(file); n++) file = $"{stem} ({n}){extension}";
        return file;
    }

    // ---------------------------------------------------------------- desktop duplication

    private const int WaitTimeout = unchecked((int)0x887A0027);
    private const uint FormatBgra = 87, FormatHalf = 10; // DXGI_FORMAT_B8G8R8A8_UNORM, R16G16B16A16_FLOAT

    private static BitmapSource? Duplicate(IntPtr monitor)
    {
        var owned = new List<IntPtr>();
        IntPtr Keep(IntPtr p) { if (p != IntPtr.Zero) owned.Add(p); return p; }
        try
        {
            var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref factoryId, out var factory) < 0) return null;
            Keep(factory);
            for (uint a = 0; Fn<EnumOut>(factory, 7)(factory, a, out var adapter) >= 0; a++)
            {
                Keep(adapter);
                for (uint o = 0; Fn<EnumOut>(adapter, 7)(adapter, o, out var output) >= 0; o++)
                {
                    Keep(output);
                    if (Fn<GetOutputDesc>(output, 7)(output, out var desc) < 0 || desc.Monitor != monitor) continue;
                    if (D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20 /*BGRA*/, IntPtr.Zero, 0, 7, out var device, out _, out var context) < 0) return null;
                    Keep(device);
                    Keep(context);
                    IntPtr copy = Open(output, device, owned);
                    if (copy == IntPtr.Zero) return null;
                    Keep(copy);
                    return Read(copy, device, context, desc.Rotation);
                }
            }
            return null;
        }
        finally
        {
            for (int i = owned.Count - 1; i >= 0; i--) Marshal.Release(owned[i]);
        }
    }

    /// <summary>Starts copying an output: in HDR's own format while HDR is on, else as ordinary colors.</summary>
    private static IntPtr Open(IntPtr output, IntPtr device, List<IntPtr> owned)
    {
        if (Query(output, "068346e8-aaec-4b84-add7-137f513f77a1") is var six && six != IntPtr.Zero)
        {
            owned.Add(six);
            if (Fn<GetOutputDesc1>(six, 27)(six, out var d) >= 0 && d.ColorSpace == 12 /*HDR10*/ && Query(output, "80A07424-AB52-42EB-833C-0C42FD282D98") is var five && five != IntPtr.Zero)
            {
                owned.Add(five);
                if (Fn<DuplicateOutput1>(five, 26)(five, device, 0, 2, new[] { FormatHalf, FormatBgra }, out var hdr) >= 0) return hdr;
            }
        }
        var one = Query(output, "00cddea8-939b-4b83-a340-a685226666cc");
        if (one == IntPtr.Zero) return IntPtr.Zero;
        owned.Add(one);
        return Fn<DuplicateOutput>(one, 22)(one, device, out var plain) >= 0 ? plain : IntPtr.Zero;
    }

    private static BitmapSource? Read(IntPtr copy, IntPtr device, IntPtr context, int rotation)
    {
        BitmapSource? spare = null;
        for (int i = 0; i < 12; i++)
        {
            int got = Fn<AcquireFrame>(copy, 8)(copy, 120, out var info, out var resource);
            if (got == WaitTimeout) { if (spare != null) break; continue; } // nothing on the screen moves
            if (got < 0) break;
            try
            {
                var texture = Query(resource, "6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                if (texture == IntPtr.Zero) break;
                try
                {
                    var picture = Pixels(texture, device, context, rotation);
                    // The first one can come before anything was drawn into it.
                    if (picture != null && info.LastPresentTime != 0 && !Empty(picture)) return picture;
                    if (picture != null && !Empty(picture)) spare = picture;
                }
                finally { Marshal.Release(texture); }
            }
            finally
            {
                if (resource != IntPtr.Zero) Marshal.Release(resource);
                Fn<Simple>(copy, 14)(copy);
            }
        }
        return spare;
    }

    private static BitmapSource? Pixels(IntPtr texture, IntPtr device, IntPtr context, int rotation)
    {
        Fn<GetTextureDesc>(texture, 10)(texture, out var d);
        if (d.Format is not (FormatBgra or FormatHalf)) return null;
        int w = (int)d.Width, h = (int)d.Height;
        d.Mips = 1; d.Array = 1; d.Samples = 1; d.Quality = 0; d.Usage = 3 /*staging*/; d.Bind = 0; d.Cpu = 0x20000 /*read*/; d.Misc = 0;
        if (Fn<CreateTexture>(device, 5)(device, ref d, IntPtr.Zero, out var plain) < 0) return null;
        try
        {
            Fn<CopyResource>(context, 47)(context, plain, texture);
            if (Fn<Map>(context, 14)(context, plain, 0, 1 /*read*/, 0, out var map) < 0) return null;
            var pixels = new byte[w * h * 4];
            try
            {
                if (d.Format == FormatBgra)
                    for (int y = 0; y < h; y++) Marshal.Copy(map.Data + y * (int)map.RowPitch, pixels, y * w * 4, w * 4);
                else
                {
                    var light = HdrTable.Value;
                    Parallel.For(0, h, () => new short[w * 4], (y, _, row) =>
                    {
                        Marshal.Copy(map.Data + y * (int)map.RowPitch, row, 0, w * 4);
                        int to = y * w * 4;
                        for (int x = 0; x < w * 4; x += 4)
                        {
                            pixels[to + x] = light[(ushort)row[x + 2]];
                            pixels[to + x + 1] = light[(ushort)row[x + 1]];
                            pixels[to + x + 2] = light[(ushort)row[x]];
                        }
                        return row;
                    }, _ => { });
                }
            }
            finally { Fn<Unmap>(context, 15)(context, plain, 0); }
            BitmapSource picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
            double turn = rotation switch { 2 => 90, 3 => 180, 4 => 270, _ => 0 }; // a screen built in sideways
            if (turn != 0) picture = new TransformedBitmap(picture, new RotateTransform(turn));
            picture.Freeze();
            return picture;
        }
        finally { Marshal.Release(plain); }
    }

    /// <summary>
    /// HDR light (every value a half-size number can have) to an ordinary color: normal white is around 203 nits, what's
    /// brighter is eased into the last quarter instead of being cut off.
    /// </summary>
    private static readonly Lazy<byte[]> HdrTable = new(() =>
    {
        var table = new byte[65536];
        for (int i = 0; i < table.Length; i++)
        {
            double v = (double)BitConverter.UInt16BitsToHalf((ushort)i) / (203.0 / 80);
            if (double.IsNaN(v) || v <= 0) continue;
            if (v > 0.75) v = 0.75 + 0.25 * (1 - Math.Exp(-(v - 0.75) / 0.25));
            v = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
            table[i] = (byte)Math.Clamp(v * 255 + 0.5, 0, 255);
        }
        return table;
    });

    /// <summary>Completely black: nothing was drawn, or it may not be copied. (Looked at in a grid of points.)</summary>
    private static bool Empty(BitmapSource picture)
    {
        try
        {
            var dot = new byte[4];
            for (int y = 0; y < 24; y++)
                for (int x = 0; x < 40; x++)
                {
                    picture.CopyPixels(new Int32Rect((int)((x + 0.5) * picture.PixelWidth / 40), (int)((y + 0.5) * picture.PixelHeight / 24), 1, 1), dot, 4, 0);
                    if (dot[0] > 3 || dot[1] > 3 || dot[2] > 3) return false;
                }
            return true;
        }
        catch (Exception) { return false; }
    }

    // ---------------------------------------------------------------- the older way

    private static BitmapSource? CopyScreen(IntPtr monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return null;
        int w = info.Area.Right - info.Area.Left, h = info.Area.Bottom - info.Area.Top;
        IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, w, h), was = SelectObject(memory, bitmap);
        try
        {
            if (!BitBlt(memory, 0, 0, w, h, screen, info.Area.Left, info.Area.Top, 0x00CC0020 | 0x40000000)) return null;
            SelectObject(memory, was);
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
            plain.Freeze();
            return Empty(plain) ? null : plain;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    // ---------------------------------------------------------------- Windows

    private static T Fn<T>(IntPtr com, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), slot * IntPtr.Size));

    private static IntPtr Query(IntPtr com, string id)
    {
        var guid = new Guid(id);
        return Marshal.QueryInterface(com, in guid, out var found) >= 0 ? found : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumOut(IntPtr self, uint index, out IntPtr found);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOutputDesc(IntPtr self, out OutputDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOutputDesc1(IntPtr self, out OutputDesc1 desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DuplicateOutput(IntPtr self, IntPtr device, out IntPtr copy);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DuplicateOutput1(IntPtr self, IntPtr device, uint flags, uint count, [In] uint[] formats, out IntPtr copy);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AcquireFrame(IntPtr self, uint wait, out FrameInfo info, out IntPtr resource);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Simple(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GetTextureDesc(IntPtr self, out TextureDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTexture(IntPtr self, ref TextureDesc desc, IntPtr data, out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void CopyResource(IntPtr self, IntPtr to, IntPtr from);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Map(IntPtr self, IntPtr resource, uint sub, uint type, uint flags, out Mapped map);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Unmap(IntPtr self, IntPtr resource, uint sub);

    [StructLayout(LayoutKind.Sequential)] private struct Rect4 { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OutputDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public Rect4 Area;
        public int Attached, Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OutputDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public Rect4 Area;
        public int Attached, Rotation;
        public IntPtr Monitor;
        public uint Bits;
        public int ColorSpace;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 11)] public float[] Numbers;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameInfo
    {
        public long LastPresentTime, LastMouseTime;
        public uint Frames;
        public int Coalesced, Protected, PointerX, PointerY, PointerVisible;
        public uint MetadataSize, PointerSize;
    }

    [StructLayout(LayoutKind.Sequential)] private struct TextureDesc { public uint Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    [StructLayout(LayoutKind.Sequential)] private struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect4 Area, Work; public uint Flags; }

    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);
    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, IntPtr levels, uint count, uint sdk, out IntPtr device, out int level, out IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr thing);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, uint how);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
