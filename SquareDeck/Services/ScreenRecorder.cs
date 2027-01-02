using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace SquareDeck.Services;

/// <summary>
/// SquareDeck's own screen recorder, without Game Bar. The picture Windows is showing stays on the graphics card the whole
/// way: it's captured (Windows' own screen capture, or desktop duplication when that isn't possible), turned into video
/// colors by a small shader (with HDR brought back to normal brightness, as for screenshots), and encoded by the graphics
/// card's video encoder into an MP4 (H.264 with AAC sound). The sound is what the device plays.
///
/// <see cref="Open"/> gets everything ready (during the countdown), <see cref="Begin"/> starts it, <see cref="Stop"/>
/// finishes the file. None of them belong on the interface's thread. Nothing runs while nothing is recorded.
/// </summary>
public sealed class ScreenRecorder
{
    /// <summary>How a recording is made. Height 0: the screen's own.</summary>
    public sealed record Options(int Fps, int MaxHeight, double Megabits);

    public static Options For(string quality) => quality switch
    {
        "standard" => new Options(30, 1080, 8),
        "best" => new Options(60, 0, 32),
        _ => new Options(60, 0, 16),
    };

    private const long Second = 10_000_000; // every time here is in tenths of a microsecond, as Windows' own

    private readonly string _file;
    private readonly Options _options;
    private readonly IntPtr _monitor;
    private readonly List<IntPtr> _owned = new();
    private readonly object _write = new(), _clock = new();
    private IntPtr _device, _context, _writer;
    private IntPtr _vertex, _luma, _chroma, _sampler;
    private ISource? _source;
    private readonly List<Slot> _slots = new();
    private int _width, _height, _fps, _videoStream, _soundStream;
    private bool _mediaOn;
    private Thread? _videoThread, _soundThread;
    private volatile bool _stop, _running, _paused;
    private long _offset, _pausedAt;

    /// <summary>It stopped by itself (the disk is full, the graphics driver went away): <see cref="Stop"/> still has to be called. On another thread.</summary>
    public event Action? Ended;

    /// <summary>Why it stopped by itself, or null.</summary>
    public string? Problem { get; private set; }

    public bool Paused => _paused;

    /// <summary>How long the recording is so far.</summary>
    public TimeSpan Length => _running ? TimeSpan.FromTicks(Math.Max(0, Now())) : TimeSpan.Zero;

    public ScreenRecorder(string file, IntPtr monitor, Options options)
    {
        _file = file;
        _monitor = monitor;
        _options = options;
    }

    // ---------------------------------------------------------------- starting and stopping

    /// <summary>Gets the capture, the encoder and the file ready. Throws when this device can't record.</summary>
    public void Open()
    {
        IntPtr before = IntPtr.Zero;
        try { before = SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (Exception) { }
        try
        {
            var (output, hdr, rotation) = OpenDevice();
            try { _source = new CaptureSource(_device, _monitor, hdr); }
            catch (Exception ex)
            {
                CrashLog.Write("Recorder: screen capture, using desktop duplication instead", ex);
                _source = new DuplicationSource(_device, output, hdr, rotation);
            }
            var (w, h) = _source.Size;
            if (w <= 0 || h <= 0) throw new InvalidOperationException("The screen's size couldn't be read");
            double scale = 1;
            if (_options.MaxHeight > 0) scale = Math.Min(scale, _options.MaxHeight / (double)Math.Min(w, h));
            scale = Math.Min(scale, Math.Min(4096.0 / w, 4096.0 / h)); // the most H.264 encoders take
            _width = Math.Max(2, (int)(w * scale) & ~1);
            _height = Math.Max(2, (int)(h * scale) & ~1);
            _fps = _options.Fps;

            OpenShaders(hdr);
            for (int i = 0; i < 12; i++) _slots.Add(new Slot(this));

            Check(MFStartup(0x20070, 0), "MFStartup");
            _mediaOn = true;
            try { OpenWriter(hardware: true); }
            catch (Exception ex)
            {
                CrashLog.Write("Recorder: the graphics card's encoder, using Windows' own instead", ex);
                _fps = Math.Min(_fps, 30);
                OpenWriter(hardware: false);
            }
            _videoThread = new Thread(VideoLoop) { IsBackground = true, Name = "SquareDeck recorder (picture)", Priority = ThreadPriority.AboveNormal };
            _soundThread = new Thread(SoundLoop) { IsBackground = true, Name = "SquareDeck recorder (sound)", Priority = ThreadPriority.AboveNormal };
            _videoThread.Start();
            _soundThread.Start();
        }
        catch (Exception)
        {
            _stop = true;
            Close();
            throw;
        }
        finally { if (before != IntPtr.Zero) try { SetThreadDpiAwarenessContext(before); } catch (Exception) { } }
    }

    /// <summary>From now on it's recorded.</summary>
    public void Begin()
    {
        lock (_clock) _offset = Raw();
        _running = true;
    }

    public void Pause()
    {
        lock (_clock)
        {
            if (_paused || !_running) return;
            _pausedAt = Raw();
            _paused = true;
        }
    }

    public void Resume()
    {
        lock (_clock)
        {
            if (!_paused) return;
            _offset += Raw() - _pausedAt;
            _paused = false;
        }
    }

    /// <summary>Ends the recording and finishes the file. True when there's a video in it.</summary>
    public bool Stop()
    {
        _stop = true;
        _soundThread?.Join(3000);
        _videoThread?.Join(3000);
        bool good = false;
        // The sound goes on to the end of the picture (the last quarter of a second may not have been written yet).
        try { if (_soundThread?.IsAlive != true && _writer != IntPtr.Zero && _wrotePicture) Silence(_pictureEnd * Rate / Second - _sounded); }
        catch (Exception ex) { CrashLog.Write("Recorder: end of the sound", ex); }
        lock (_write)
        {
            if (_writer != IntPtr.Zero && _wrotePicture)
            {
                int done = Fn<Plain>(_writer, 11)(_writer); // Finalize: waits for the encoder, then writes the file's index
                good = done >= 0;
                if (!good) Problem ??= "The video couldn't be finished (0x" + done.ToString("X8") + ")";
            }
        }
        Close();
        return good;
    }

    private void Close()
    {
        // A thread that hasn't come back still uses these: left alone then, rather than taken from under it.
        if (_videoThread?.IsAlive == true || _soundThread?.IsAlive == true) return;
        try { _source?.Dispose(); } catch (Exception) { }
        _source = null;
        lock (_write)
        {
            if (_writer != IntPtr.Zero) Marshal.Release(_writer);
            _writer = IntPtr.Zero;
        }
        foreach (var slot in _slots) slot.Close();
        _slots.Clear();
        for (int i = _owned.Count - 1; i >= 0; i--) Marshal.Release(_owned[i]);
        _owned.Clear();
        _device = _context = IntPtr.Zero;
        if (_mediaOn) { _mediaOn = false; try { MFShutdown(); } catch (Exception) { } }
    }

    private void Fail(string why)
    {
        if (_stop) return;
        Problem ??= why;
        _stop = true;
        Ended?.Invoke();
    }

    // ---------------------------------------------------------------- time

    private static long Raw() => (long)(Stopwatch.GetTimestamp() * ((double)Second / Stopwatch.Frequency));

    /// <summary>The recording's own time for a moment: without the pauses.</summary>
    private long At(long raw) { lock (_clock) return raw - _offset; }

    private long Now() { lock (_clock) return (_paused ? _pausedAt : Raw()) - _offset; }

    // ---------------------------------------------------------------- the picture

    private bool _wrotePicture;
    private long _pictureEnd;

    private void VideoLoop()
    {
        IntPtr timer = IntPtr.Zero, hurry = Hurry();
        try
        {
            try { timer = CreateWaitableTimerEx(IntPtr.Zero, IntPtr.Zero, 2 /*precise*/, 0x1F0003); } catch (Exception) { }
            long last = -1, seen = Raw(), space = 0;
            int shown = -1;
            while (!_stop)
            {
                long raw = Raw();
                // The device slept (or everything stood still): that time isn't part of the video.
                if (_running && !_paused && raw - seen > 2 * Second) lock (_clock) _offset += raw - seen;
                seen = raw;
                if (!_running || _paused)
                {
                    // Ready with a picture for the moment it starts.
                    if (!_running) shown = Take(shown);
                    Thread.Sleep(15);
                    continue;
                }
                long n = Now() * _fps / Second;
                if (n <= last)
                {
                    long wait = (last + 1) * Second / _fps - Now();
                    if (wait > 0) Rest(timer, wait);
                    continue;
                }
                shown = Take(shown);
                if (shown >= 0 && _slots[shown].Waiting < 4) // not when the encoder can't keep up
                {
                    WritePicture(_slots[shown], n);
                    last = n;
                }
                else Thread.Sleep(2);
                if (raw - space > 5 * Second) { space = raw; if (FreeSpace(_file) < 300L << 20) Fail("The disk is almost full"); }
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("Recorder: picture", ex);
            Fail("The picture stopped coming");
        }
        finally
        {
            if (timer != IntPtr.Zero) CloseHandle(timer);
            NoHurry(hurry);
        }
    }

    /// <summary>Asks Windows to let this thread run on time even when the game keeps the processor busy, as it does for other recorders.</summary>
    private static IntPtr Hurry()
    {
        uint task = 0;
        try { return AvSetMmThreadCharacteristics("Capture", ref task); } catch (Exception) { return IntPtr.Zero; }
    }

    private static void NoHurry(IntPtr hurry)
    {
        try { if (hurry != IntPtr.Zero) AvRevertMmThreadCharacteristics(hurry); } catch (Exception) { }
    }

    private static void Rest(IntPtr timer, long ticks)
    {
        long due = -ticks;
        if (timer != IntPtr.Zero && SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(timer, 100);
        else Thread.Sleep((int)Math.Clamp(ticks / 10_000, 1, 50));
    }

    /// <summary>Draws the newest picture, if there is one, and returns where it is (else the one from before).</summary>
    private int Take(int shown)
    {
        int free = -1;
        for (int i = 0; i < _slots.Count; i++) if (i != shown && _slots[i].Waiting <= 0) { free = i; break; }
        if (free < 0) return shown;
        return _source!.Next((texture, turn) => Draw(texture, turn, _slots[free])) ? free : shown;
    }

    private void WritePicture(Slot slot, long n)
    {
        IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
        try
        {
            var id = TextureId;
            Check(MFCreateDXGISurfaceBuffer(ref id, slot.Texture, 0, false, out buffer), "MFCreateDXGISurfaceBuffer");
            Check(Fn<SetUint>(buffer, 6)(buffer, (uint)(_width * _height * 3 / 2)), "SetCurrentLength");
            long time = n * Second / _fps;
            sample = Sample(buffer, time, (n + 1) * Second / _fps - time);
            int done;
            lock (_write) done = Fn<WriteSample>(_writer, 6)(_writer, (uint)_videoStream, sample);
            if (done < 0) Fail("The video encoder stopped (0x" + done.ToString("X8") + ")");
            else { _wrotePicture = true; _pictureEnd = (n + 1) * Second / _fps; }
        }
        finally
        {
            if (sample != IntPtr.Zero) Marshal.Release(sample);
            if (buffer != IntPtr.Zero) Marshal.Release(buffer);
        }
    }

    private static IntPtr Sample(IntPtr buffer, long time, long length)
    {
        Check(MFCreateSample(out var sample), "MFCreateSample");
        Fn<SetLong>(sample, 36)(sample, time);
        Fn<SetLong>(sample, 38)(sample, length);
        int added = Fn<OneThing>(sample, 42)(sample, buffer);
        if (added < 0) { Marshal.Release(sample); Check(added, "AddBuffer"); }
        return sample;
    }

    private static long FreeSpace(string file)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(file))!).AvailableFreeSpace; }
        catch (Exception) { return long.MaxValue; } // a network folder: nobody knows
    }

    /// <summary>Whether there's room to start a recording in this folder.</summary>
    public static bool HasRoom(string folder) => FreeSpace(Path.Combine(folder, "x")) > 1L << 30;

    /// <summary>One picture in the encoder's own format. It's free again once the encoder has let go of it.</summary>
    private sealed class Slot
    {
        public IntPtr Texture, Luma, Chroma;
        private readonly int _resting;

        public Slot(ScreenRecorder owner)
        {
            var d = new TextureDesc { Width = (uint)owner._width, Height = (uint)owner._height, Mips = 1, Array = 1, Format = 103 /*NV12*/, Samples = 1, Bind = 0x20 | 0x8 };
            Check(Fn<CreateTexture>(owner._device, 5)(owner._device, ref d, IntPtr.Zero, out Texture), "CreateTexture2D (NV12)");
            var view = new ViewDesc { Format = 61 /*R8*/, Dimension = 4 };
            int made = Fn<CreateView>(owner._device, 9)(owner._device, Texture, ref view, out Luma);
            view.Format = 49; // R8G8
            if (made >= 0) made = Fn<CreateView>(owner._device, 9)(owner._device, Texture, ref view, out Chroma);
            if (made < 0) { Close(); Check(made, "CreateRenderTargetView (NV12)"); }
            _resting = Count();
        }

        private int Count() { Marshal.AddRef(Texture); return Marshal.Release(Texture); }

        /// <summary>How many times the encoder still holds it.</summary>
        public int Waiting => Count() - _resting;

        public void Close()
        {
            foreach (var p in new[] { Chroma, Luma, Texture }) if (p != IntPtr.Zero) Marshal.Release(p);
            Chroma = Luma = Texture = IntPtr.Zero;
        }
    }

    // ---------------------------------------------------------------- drawing into the encoder's colors

    private const string Shader = @"
Texture2D t : register(t0);
SamplerState s : register(s0);
struct V { float4 p : SV_Position; float2 uv : TEXCOORD0; };
float2 Corner(uint i) { return float2((i << 1) & 2, i & 2); }
V Make(float2 c, float2 uv) { V o; o.p = float4(c * float2(2, -2) + float2(-1, 1), 0, 1); o.uv = uv; return o; }
V vs1(uint i : SV_VertexID) { float2 c = Corner(i); return Make(c, c); }
V vs2(uint i : SV_VertexID) { float2 c = Corner(i); return Make(c, float2(c.y, 1 - c.x)); }
V vs3(uint i : SV_VertexID) { float2 c = Corner(i); return Make(c, 1 - c); }
V vs4(uint i : SV_VertexID) { float2 c = Corner(i); return Make(c, float2(1 - c.y, c.x)); }
float3 Plain(float2 uv) { return saturate(t.Sample(s, uv).rgb); }
float3 Light(float2 uv)
{
    float3 c = max(t.Sample(s, uv).rgb, 0) / 2.5375;
    float3 high = 0.75 + 0.25 * (1 - exp(-(c - 0.75) / 0.25));
    c = lerp(c, high, step(0.75, c));
    return saturate(lerp(1.055 * pow(max(c, 0.0001), 1 / 2.4) - 0.055, c * 12.92, step(c, 0.0031308)));
}
float Y(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
float4 OutY(float3 c) { return float4((16 + 219 * Y(c)) / 255, 0, 0, 1); }
float4 OutC(float3 c) { float y = Y(c); return float4((128 + 224 * (c.b - y) / 1.8556) / 255, (128 + 224 * (c.r - y) / 1.5748) / 255, 0, 1); }
float4 lumaSdr(V i) : SV_Target { return OutY(Plain(i.uv)); }
float4 chromaSdr(V i) : SV_Target { return OutC(Plain(i.uv)); }
float4 lumaHdr(V i) : SV_Target { return OutY(Light(i.uv)); }
float4 chromaHdr(V i) : SV_Target { return OutC(Light(i.uv)); }
";

    private int _turn; // the turn the vertex shader in use is for

    private void OpenShaders(bool hdr)
    {
        _luma = Keep(Compile(hdr ? "lumaHdr" : "lumaSdr", pixel: true));
        _chroma = Keep(Compile(hdr ? "chromaHdr" : "chromaSdr", pixel: true));
        var d = new SamplerDesc { Filter = 0x15 /*linear*/, U = 3, V = 3, W = 3, Anisotropy = 1, Comparison = 1, MaxLod = float.MaxValue };
        Check(Fn<CreateSampler>(_device, 23)(_device, ref d, out _sampler), "CreateSamplerState");
        Keep(_sampler);
    }

    private IntPtr Compile(string entry, bool pixel)
    {
        var text = Encoding.ASCII.GetBytes(Shader);
        int done = D3DCompile(text, (nuint)text.Length, null, IntPtr.Zero, IntPtr.Zero, entry, pixel ? "ps_5_0" : "vs_5_0", 1 << 15, 0, out var code, out var errors);
        if (errors != IntPtr.Zero)
        {
            string said = done < 0 ? Marshal.PtrToStringAnsi(Fn<GetPointer>(errors, 3)(errors)) ?? "" : "";
            Marshal.Release(errors);
            if (done < 0) { if (code != IntPtr.Zero) Marshal.Release(code); throw new InvalidOperationException("Shader " + entry + ": " + said); }
        }
        Check(done, "D3DCompile " + entry);
        try
        {
            Check(Fn<CreateShader>(_device, pixel ? 15 : 12)(_device, Fn<GetPointer>(code, 3)(code), (nuint)(nint)Fn<GetPointer>(code, 4)(code), IntPtr.Zero, out var shader), "CreateShader " + entry);
            return shader;
        }
        finally { Marshal.Release(code); }
    }

    private void Draw(IntPtr texture, int turn, Slot slot)
    {
        if (_vertex == IntPtr.Zero || turn != _turn)
        {
            _vertex = Keep(Compile("vs" + (turn is 2 or 3 or 4 ? turn : 1), pixel: false));
            _turn = turn;
        }
        Fn<GetTextureDesc>(texture, 10)(texture, out var d);
        double w = d.Width, h = d.Height;
        // Only the part with the picture in it, in its own shape: the game may have changed the resolution since.
        var (sw, sh) = (w, h);
        if (turn is 2 or 4) (sw, sh) = (h, w);
        double fit = Math.Min(_width / sw, _height / sh);
        float vw = (float)Math.Min(_width, Math.Round(sw * fit)), vh = (float)Math.Min(_height, Math.Round(sh * fit));
        if (_width - vw < 4) vw = _width;
        if (_height - vh < 4) vh = _height;
        float x = (float)Math.Floor((_width - vw) / 4) * 2, y = (float)Math.Floor((_height - vh) / 4) * 2;

        Check(Fn<CreateAnyView>(_device, 7)(_device, texture, IntPtr.Zero, out var view), "CreateShaderResourceView");
        var c = _context;
        try
        {
            Fn<SetThing>(c, 17)(c, IntPtr.Zero);                     // no vertex layout: the corners come from the shader
            Fn<SetNumber>(c, 24)(c, 4);                              // triangles
            Fn<SetShader>(c, 11)(c, _vertex, IntPtr.Zero, 0);
            Fn<SetThings>(c, 10)(c, 0, 1, new[] { _sampler });
            Fn<SetThings>(c, 8)(c, 0, 1, new[] { view });
            bool bars = vw < _width || vh < _height;
            for (int pass = 0; pass < 2; pass++)
            {
                var target = pass == 0 ? slot.Luma : slot.Chroma;
                float half = pass == 0 ? 1 : 0.5f;
                if (bars) Fn<ClearTarget>(c, 50)(c, target, pass == 0 ? new[] { 16 / 255f, 0, 0, 1 } : new[] { 128 / 255f, 128 / 255f, 0, 1 });
                Fn<SetTargets>(c, 33)(c, 1, new[] { target }, IntPtr.Zero);
                var port = new Viewport { X = x * half, Y = y * half, W = vw * half, H = vh * half, Far = 1 };
                Fn<SetViewports>(c, 44)(c, 1, ref port);
                Fn<SetShader>(c, 9)(c, pass == 0 ? _luma : _chroma, IntPtr.Zero, 0);
                Fn<DrawCall>(c, 13)(c, 3, 0);
            }
            Fn<SetTargets>(c, 33)(c, 0, null, IntPtr.Zero);
            Fn<SetThings>(c, 8)(c, 0, 1, new[] { IntPtr.Zero });
            Fn<Nothing>(c, 111)(c); // sent off now, before the picture is handed back
        }
        finally { Marshal.Release(view); }
    }

    // ---------------------------------------------------------------- the graphics card

    private IntPtr Keep(IntPtr p) { if (p != IntPtr.Zero) _owned.Add(p); return p; }

    /// <summary>A device on the graphics card the screen is connected to, the screen itself, and whether HDR is on.</summary>
    private (IntPtr Output, bool Hdr, int Rotation) OpenDevice()
    {
        var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        Check(CreateDXGIFactory1(ref factoryId, out var factory), "CreateDXGIFactory1");
        Keep(factory);
        for (uint a = 0; Fn<EnumOut>(factory, 7)(factory, a, out var adapter) >= 0; a++)
        {
            Keep(adapter);
            for (uint o = 0; Fn<EnumOut>(adapter, 7)(adapter, o, out var output) >= 0; o++)
            {
                Keep(output);
                if (Fn<GetOutputDesc>(output, 7)(output, out var desc) < 0 || desc.Monitor != _monitor) continue;
                int made = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20 | 0x800 /*BGRA, video*/, IntPtr.Zero, 0, 7, out _device, out _, out _context);
                if (made < 0) made = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out _device, out _, out _context);
                Check(made, "D3D11CreateDevice");
                Keep(_device);
                Keep(_context);
                // The encoder uses it from its own threads.
                var many = Query(_device, "9b7e4e00-342c-4106-a19f-4f2704f689f0");
                if (many == IntPtr.Zero) many = Query(_context, "9b7e4e00-342c-4106-a19f-4f2704f689f0");
                if (many != IntPtr.Zero) { Fn<SetFlag>(many, 5)(many, 1); Marshal.Release(many); }
                // A game using all of the graphics card doesn't hold the recording up (Windows may say no: fine too).
                var dxgi = Query(_device, "54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                if (dxgi != IntPtr.Zero) { Fn<SetInt>(dxgi, 10)(dxgi, 5); Marshal.Release(dxgi); }
                bool hdr = false;
                var six = Query(output, "068346e8-aaec-4b84-add7-137f513f77a1");
                if (six != IntPtr.Zero)
                {
                    hdr = Fn<GetOutputDesc1>(six, 27)(six, out var d) >= 0 && d.ColorSpace == 12; // HDR10
                    Marshal.Release(six);
                }
                return (output, hdr, desc.Rotation);
            }
        }
        throw new InvalidOperationException("The screen wasn't found");
    }

    // ---------------------------------------------------------------- where the pictures come from

    private interface ISource : IDisposable
    {
        (int Width, int Height) Size { get; }
        /// <summary>Hands over the newest picture, if there's one since the last time.</summary>
        bool Next(Action<IntPtr, int> use);
    }

    /// <summary>Windows' own screen capture (Windows.Graphics.Capture).</summary>
    private sealed class CaptureSource : ISource
    {
        private readonly IDirect3DDevice _device;
        private readonly Direct3D11CaptureFramePool _pool;
        private readonly GraphicsCaptureSession _session;
        private readonly DirectXPixelFormat _format;
        private Windows.Graphics.SizeInt32 _size;

        public (int Width, int Height) Size => (_size.Width, _size.Height);

        public CaptureSource(IntPtr device, IntPtr monitor, bool hdr)
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("Screen capture isn't available");
            var dxgi = Query(device, "54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            int made = CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var plain);
            Marshal.Release(dxgi);
            Check(made, "CreateDirect3D11DeviceFromDXGIDevice");
            try { _device = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(plain); } finally { Marshal.Release(plain); }

            const string Class = "Windows.Graphics.Capture.GraphicsCaptureItem";
            Check(WindowsCreateString(Class, Class.Length, out var name), "WindowsCreateString");
            var interopId = new Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
            made = RoGetActivationFactory(name, ref interopId, out var interop);
            WindowsDeleteString(name);
            Check(made, "RoGetActivationFactory");
            var itemId = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            made = Fn<CreateForMonitor>(interop, 4)(interop, monitor, ref itemId, out var found);
            Marshal.Release(interop);
            Check(made, "CreateForMonitor");
            GraphicsCaptureItem item;
            try { item = GraphicsCaptureItem.FromAbi(found); } finally { Marshal.Release(found); }

            _size = item.Size;
            _format = hdr ? DirectXPixelFormat.R16G16B16A16Float : DirectXPixelFormat.B8G8R8A8UIntNormalized;
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, _format, 2, _size);
            _session = _pool.CreateCaptureSession(item);
            try { _session.IsCursorCaptureEnabled = true; } catch (Exception) { }
            // Without the colored line Windows 11 otherwise draws around the screen.
            try
            {
                var mine = WinRT.MarshalInspectable<GraphicsCaptureSession>.FromManaged(_session);
                var three = Query(mine, "f2cdd966-22ae-5ea1-9596-3a289344c3be");
                Marshal.Release(mine);
                if (three != IntPtr.Zero) { Fn<SetByte>(three, 7)(three, 0); Marshal.Release(three); }
            }
            catch (Exception) { }
            _session.StartCapture();
        }

        public bool Next(Action<IntPtr, int> use)
        {
            Direct3D11CaptureFrame? frame = null;
            while (_pool.TryGetNextFrame() is { } newer) { frame?.Dispose(); frame = newer; }
            if (frame == null) return false;
            using (frame)
            {
                var now = frame.ContentSize;
                if (now.Width != _size.Width || now.Height != _size.Height)
                {
                    // The screen's resolution changed: the next pictures come in the new size.
                    if (now.Width <= 0 || now.Height <= 0) return false;
                    _size = now;
                    _pool.Recreate(_device, _format, 2, now);
                    return false;
                }
                var plain = WinRT.MarshalInterface<IDirect3DSurface>.FromManaged(frame.Surface);
                var access = Query(plain, "a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
                Marshal.Release(plain);
                if (access == IntPtr.Zero) return false;
                var id = TextureId;
                int got = Fn<GetInterface>(access, 3)(access, ref id, out var texture);
                Marshal.Release(access);
                if (got < 0) return false;
                try { use(texture, 1); } finally { Marshal.Release(texture); }
                return true;
            }
        }

        public void Dispose()
        {
            try { _session.Dispose(); } catch (Exception) { }
            try { _pool.Dispose(); } catch (Exception) { }
        }
    }

    /// <summary>Desktop duplication, as the screenshots use, for when Windows' own capture can't be had.</summary>
    private sealed class DuplicationSource : ISource
    {
        private readonly IntPtr _device, _output;
        private readonly bool _hdr;
        private readonly int _turn;
        private IntPtr _copy;
        private long _again;

        public (int Width, int Height) Size { get; }

        public DuplicationSource(IntPtr device, IntPtr output, bool hdr, int rotation)
        {
            (_device, _output, _hdr, _turn) = (device, output, hdr, rotation);
            Check(Fn<GetOutputDesc>(output, 7)(output, out var d), "GetDesc");
            Size = (d.Area.Right - d.Area.Left, d.Area.Bottom - d.Area.Top);
            Check(Open(), "DuplicateOutput");
        }

        private int Open()
        {
            if (_hdr && Query(_output, "80a07424-ab52-42eb-833c-0c42fd282d98") is var five && five != IntPtr.Zero)
            {
                int got = Fn<DuplicateOutput1>(five, 26)(five, _device, 0, 1, new uint[] { 10 }, out _copy);
                Marshal.Release(five);
                return got;
            }
            var one = Query(_output, "00cddea8-939b-4b83-a340-a685226666cc");
            if (one == IntPtr.Zero) return -1;
            int plain = Fn<DuplicateOutput>(one, 22)(one, _device, out _copy);
            Marshal.Release(one);
            return plain;
        }

        public bool Next(Action<IntPtr, int> use)
        {
            if (_copy == IntPtr.Zero)
            {
                // Lost for a moment (the resolution changed, a game took the full screen): tried again twice a second.
                if (Environment.TickCount64 < _again) return false;
                _again = Environment.TickCount64 + 500;
                if (Open() < 0) { _copy = IntPtr.Zero; return false; }
            }
            int got = Fn<AcquireFrame>(_copy, 8)(_copy, 0, out var info, out var resource);
            if (got == unchecked((int)0x887A0027)) return false; // nothing new
            if (got < 0) { Marshal.Release(_copy); _copy = IntPtr.Zero; return false; }
            bool drew = false;
            try
            {
                var texture = info.LastPresentTime != 0 ? Query(resource, TextureId.ToString()) : IntPtr.Zero;
                if (texture != IntPtr.Zero)
                    try { use(texture, _turn); drew = true; } finally { Marshal.Release(texture); }
            }
            finally
            {
                if (resource != IntPtr.Zero) Marshal.Release(resource);
                Fn<Plain>(_copy, 14)(_copy);
            }
            return drew;
        }

        public void Dispose()
        {
            if (_copy != IntPtr.Zero) Marshal.Release(_copy);
            _copy = IntPtr.Zero;
        }
    }

    // ---------------------------------------------------------------- the file

    private static readonly Guid TextureId = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    private static readonly Guid Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        VideoType = new("73646976-0000-0010-8000-00aa00389b71"), AudioType = new("73647561-0000-0010-8000-00aa00389b71"),
        H264 = new("34363248-0000-0010-8000-00aa00389b71"), Nv12 = new("3231564e-0000-0010-8000-00aa00389b71"),
        Aac = new("00001610-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71");

    private const int Rate = 48000;

    private void OpenWriter(bool hardware)
    {
        IntPtr settings = IntPtr.Zero, manager = IntPtr.Zero, writer = IntPtr.Zero, type = IntPtr.Zero;
        void Drop(ref IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); p = IntPtr.Zero; }
        try
        {
            Check(MFCreateDXGIDeviceManager(out uint token, out manager), "MFCreateDXGIDeviceManager");
            Check(Fn<ResetDevice>(manager, 7)(manager, _device, token), "ResetDevice");
            Check(MFCreateAttributes(out settings, 5), "MFCreateAttributes");
            Set(settings, "a634a91c-822b-41b9-a494-4de4643612b0", hardware ? 1u : 0u);  // the graphics card's encoder
            Set(settings, "08b845d8-2b74-4afe-9d53-be16d2d5ae4f", 1u);                  // never makes the recorder wait
            Set(settings, "150ff23f-4abc-478b-ac4f-e1916fba1cca", new Guid("dc6cd05d-b9d0-40ef-bd35-fa622c1ab28a")); // MP4, whatever the file is called for now
            var managerKey = new Guid("ec822da2-e1e9-4b29-a0d8-563c719f5269");
            Check(Fn<SetUnknown>(settings, 27)(settings, ref managerKey, manager), "SetUnknown");
            Check(MFCreateSinkWriterFromURL(_file, IntPtr.Zero, settings, out writer), "MFCreateSinkWriterFromURL");

            double size = _width * (double)_height / (1920 * 1080);
            uint bits = (uint)(_options.Megabits * 1_000_000 * Math.Clamp(size, 0.4, 3) * (_fps < _options.Fps ? 0.6 : 1));
            type = VideoKind(H264);
            Set(type, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", bits);
            Set(type, "ad76a80b-2d5c-4e0b-b375-64e520137036", 100u); // High profile
            Set(type, "c16eb52b-73a1-476f-8d62-839d6a020652", (uint)_fps * 2); // a whole picture every two seconds, to skip through it well
            Check(Fn<AddStream>(writer, 3)(writer, type, out uint video), "AddStream (video)");
            Drop(ref type);
            type = VideoKind(Nv12);
            Check(Fn<SetInput>(writer, 4)(writer, video, type, IntPtr.Zero), "SetInputMediaType (video)");
            Drop(ref type);

            type = SoundKind(Aac, 24000);
            Check(Fn<AddStream>(writer, 3)(writer, type, out uint sound), "AddStream (sound)");
            Drop(ref type);
            type = SoundKind(Pcm, Rate * 4);
            Set(type, "322de230-9eeb-43bd-ab7a-ff412251541d", 4u);
            Set(type, "c9173739-5e56-461c-b713-46fb995cb95f", 1u);
            Check(Fn<SetInput>(writer, 4)(writer, sound, type, IntPtr.Zero), "SetInputMediaType (sound)");

            Check(Fn<Plain>(writer, 5)(writer), "BeginWriting");
            (_writer, _videoStream, _soundStream) = (writer, (int)video, (int)sound);
            writer = IntPtr.Zero;
        }
        finally
        {
            Drop(ref type);
            Drop(ref writer);
            Drop(ref settings);
            Drop(ref manager); // the writer has its own hold on it
        }
    }

    private IntPtr VideoKind(Guid kind)
    {
        Check(MFCreateMediaType(out var t), "MFCreateMediaType");
        Set(t, Major, VideoType);
        Set(t, Subtype, kind);
        Set(t, "1652c33d-d6b2-4012-b834-72030849a37d", (ulong)_width << 32 | (uint)_height);
        Set(t, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", (ulong)_fps << 32 | 1);
        Set(t, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1UL << 32 | 1);
        Set(t, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2u); // progressive
        // BT.709 colors from 16 to 235, as the shader makes them.
        Set(t, "dbfbe4d7-0740-4ee0-8192-850ab0e21935", 2u);
        Set(t, "5fb0fce9-be5c-4935-a811-ec838f8eed93", 5u);
        Set(t, "3e23d450-2c75-4d25-a00e-b91670d12327", 1u);
        Set(t, "c21b8ee5-b956-4071-8daf-325edf5cab11", 2u);
        return t;
    }

    private static IntPtr SoundKind(Guid kind, int bytesPerSecond)
    {
        Check(MFCreateMediaType(out var t), "MFCreateMediaType");
        Set(t, Major, AudioType);
        Set(t, Subtype, kind);
        Set(t, "37e48bf5-645e-4c5b-89de-ada9e29b696a", 2u);
        Set(t, "5faeeae7-0290-4c31-9e8a-c534f68d9dba", (uint)Rate);
        Set(t, "f2deb57f-40fa-4764-aa33-ed4f2d1ff669", 16u);
        Set(t, "1aab75c8-cfef-451c-ab95-ac034b8e1731", (uint)bytesPerSecond);
        return t;
    }

    private static void Set(IntPtr bag, string key, uint value) { var k = new Guid(key); Check(Fn<SetBagUint>(bag, 21)(bag, ref k, value), "SetUINT32"); }
    private static void Set(IntPtr bag, string key, ulong value) { var k = new Guid(key); Check(Fn<SetBagUlong>(bag, 22)(bag, ref k, value), "SetUINT64"); }
    private static void Set(IntPtr bag, string key, Guid value) => Set(bag, new Guid(key), value);
    private static void Set(IntPtr bag, Guid key, Guid value) => Check(Fn<SetBagGuid>(bag, 24)(bag, ref key, ref value), "SetGUID");

    // ---------------------------------------------------------------- the sound

    private long _sounded;                            // how much sound is written, in samples
    private bool _soundLost;
    private readonly byte[] _silence = new byte[Rate / 10 * 4];

    /// <summary>Everything the device plays (the default output), placed by the time it was played, with silence where nothing is.</summary>
    private void SoundLoop()
    {
        IntPtr client = IntPtr.Zero, capture = IntPtr.Zero, hurry = Hurry();
        string device = "";
        long retry = 0, look = 0;
        byte[] piece = Array.Empty<byte>();
        void Shut()
        {
            if (client != IntPtr.Zero) Fn<Plain>(client, 11)(client);
            if (capture != IntPtr.Zero) Marshal.Release(capture);
            if (client != IntPtr.Zero) Marshal.Release(client);
            client = capture = IntPtr.Zero;
        }
        try
        {
            while (!_stop)
            {
                long now = Environment.TickCount64;
                if (client != IntPtr.Zero && now > look)
                {
                    look = now + 2000;
                    if (DefaultDevice() is { Length: > 0 } other && other != device) { Shut(); retry = 0; } // headphones plugged in
                }
                if (client == IntPtr.Zero && now >= retry)
                {
                    retry = now + 1000;
                    if (!OpenSound(out client, out capture, out device)) Shut();
                }
                while (capture != IntPtr.Zero && !_stop)
                {
                    int got = Fn<GetPacket>(capture, 5)(capture, out uint waiting);
                    if (got < 0) { Shut(); break; } // the output went away
                    if (waiting == 0) break;
                    got = Fn<GetSound>(capture, 3)(capture, out var data, out uint frames, out uint flags, out _, out ulong when);
                    if (got < 0) { Shut(); break; }
                    if (frames > 0 && _running && !_paused)
                    {
                        int bytes = (int)frames * 4;
                        if (piece.Length < bytes) piece = new byte[bytes];
                        if ((flags & 2) != 0 || data == IntPtr.Zero) Array.Clear(piece, 0, bytes);
                        else Marshal.Copy(data, piece, 0, bytes);
                        Place(piece, (int)frames, (flags & 4) != 0 || when == 0 ? null : At((long)when));
                    }
                    Fn<SetUint>(capture, 4)(capture, frames);
                }
                // Nothing plays: silence, a little behind, so sound still on its way keeps its place.
                if (_running && !_paused)
                {
                    long behind = (Now() - Second / 4) * Rate / Second;
                    if (behind > _sounded) Silence(behind - _sounded);
                }
                Thread.Sleep(10);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("Recorder: sound", ex);
            Fail("The sound stopped coming");
        }
        finally
        {
            try { Shut(); } catch (Exception) { }
            NoHurry(hurry);
        }
    }

    private void Place(byte[] sound, int frames, long? time)
    {
        int from = 0;
        if (time is long t)
        {
            long gap = t * Rate / Second - _sounded;
            if (gap > Rate / 40) Silence(gap);              // after a quiet moment
            else if (gap < -Rate / 20) from = (int)Math.Min(frames, -gap); // already past: a pause, or silence written meanwhile
        }
        if (frames > from) WriteSound(sound, from * 4, frames - from);
    }

    private void Silence(long samples)
    {
        while (samples > 0 && !_soundLost)
        {
            int n = (int)Math.Min(samples, _silence.Length / 4);
            WriteSound(_silence, 0, n);
            samples -= n;
        }
    }

    private void WriteSound(byte[] sound, int offset, int frames)
    {
        IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
        try
        {
            int bytes = frames * 4;
            Check(MFCreateMemoryBuffer((uint)bytes, out buffer), "MFCreateMemoryBuffer");
            Check(Fn<LockBuffer>(buffer, 3)(buffer, out var to, IntPtr.Zero, IntPtr.Zero), "Lock");
            Marshal.Copy(sound, offset, to, bytes);
            Fn<Plain>(buffer, 4)(buffer);
            Fn<SetUint>(buffer, 6)(buffer, (uint)bytes);
            long time = _sounded * Second / Rate;
            sample = Sample(buffer, time, (_sounded + frames) * Second / Rate - time);
            int done;
            lock (_write) done = Fn<WriteSample>(_writer, 6)(_writer, (uint)_soundStream, sample);
            if (done < 0) { _soundLost = true; Fail("The sound encoder stopped (0x" + done.ToString("X8") + ")"); return; }
            _sounded += frames;
        }
        finally
        {
            if (sample != IntPtr.Zero) Marshal.Release(sample);
            if (buffer != IntPtr.Zero) Marshal.Release(buffer);
        }
    }

    private static IntPtr DefaultEndpoint()
    {
        var type = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
        var id = new Guid("a95664d2-9614-4f35-a746-de8db63617e6");
        if (CoCreateInstance(ref type, IntPtr.Zero, 23, ref id, out var all) < 0) return IntPtr.Zero;
        int got = Fn<GetEndpoint>(all, 4)(all, 0 /*what plays*/, 1 /*multimedia*/, out var endpoint);
        Marshal.Release(all);
        return got < 0 ? IntPtr.Zero : endpoint;
    }

    private static string IdOf(IntPtr endpoint)
    {
        if (Fn<GetText>(endpoint, 5)(endpoint, out var text) < 0) return "";
        string id = Marshal.PtrToStringUni(text) ?? "";
        Marshal.FreeCoTaskMem(text);
        return id;
    }

    private static string DefaultDevice()
    {
        var endpoint = DefaultEndpoint();
        if (endpoint == IntPtr.Zero) return "";
        try { return IdOf(endpoint); } finally { Marshal.Release(endpoint); }
    }

    private static bool OpenSound(out IntPtr client, out IntPtr capture, out string device)
    {
        client = capture = IntPtr.Zero;
        device = "";
        var endpoint = DefaultEndpoint();
        if (endpoint == IntPtr.Zero) return false; // nothing to play on: the video is silent
        try
        {
            device = IdOf(endpoint);
            var id = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
            if (Fn<Activate>(endpoint, 3)(endpoint, ref id, 23, IntPtr.Zero, out client) < 0) return false;
            var format = new WaveFormat { Tag = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * 4, Align = 4, Bits = 16 };
            const uint Loopback = 0x20000, Convert = 0x80000000, GoodQuality = 0x08000000;
            if (Fn<StartClient>(client, 3)(client, 0, Loopback | Convert | GoodQuality, Second, 0, ref format, IntPtr.Zero) < 0) return false;
            var captureId = new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
            if (Fn<GetInterface>(client, 14)(client, ref captureId, out capture) < 0) return false;
            return Fn<Plain>(client, 10)(client) >= 0;
        }
        finally { Marshal.Release(endpoint); }
    }

    // ---------------------------------------------------------------- Windows

    private static void Check(int result, string what)
    {
        if (result < 0) throw new COMException(what + " failed (0x" + result.ToString("X8") + ")", result);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(IntPtr, Type), Delegate> Calls = new();

    private static T Fn<T>(IntPtr com, int slot) where T : Delegate =>
        (T)Calls.GetOrAdd((Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), slot * IntPtr.Size), typeof(T)), static key => Marshal.GetDelegateForFunctionPointer(key.Item1, key.Item2));

    private static IntPtr Query(IntPtr com, string id)
    {
        var guid = new Guid(id);
        return com != IntPtr.Zero && Marshal.QueryInterface(com, in guid, out var found) >= 0 ? found : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Plain(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Nothing(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OneThing(IntPtr self, IntPtr thing);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetUint(IntPtr self, uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetInt(IntPtr self, int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetFlag(IntPtr self, int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetByte(IntPtr self, byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetLong(IntPtr self, long value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate IntPtr GetPointer(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetInterface(IntPtr self, ref Guid id, out IntPtr found);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumOut(IntPtr self, uint index, out IntPtr found);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOutputDesc(IntPtr self, out OutputDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOutputDesc1(IntPtr self, out OutputDesc1 desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DuplicateOutput(IntPtr self, IntPtr device, out IntPtr copy);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DuplicateOutput1(IntPtr self, IntPtr device, uint flags, uint count, [In] uint[] formats, out IntPtr copy);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AcquireFrame(IntPtr self, uint wait, out FrameInfo info, out IntPtr resource);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateForMonitor(IntPtr self, IntPtr monitor, ref Guid id, out IntPtr item);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GetTextureDesc(IntPtr self, out TextureDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTexture(IntPtr self, ref TextureDesc desc, IntPtr data, out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateView(IntPtr self, IntPtr texture, ref ViewDesc desc, out IntPtr view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateAnyView(IntPtr self, IntPtr texture, IntPtr desc, out IntPtr view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateShader(IntPtr self, IntPtr code, nuint size, IntPtr linkage, out IntPtr shader);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateSampler(IntPtr self, ref SamplerDesc desc, out IntPtr sampler);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetThing(IntPtr self, IntPtr thing);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetNumber(IntPtr self, int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetThings(IntPtr self, uint start, uint count, [In] IntPtr[] things);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetShader(IntPtr self, IntPtr shader, IntPtr classes, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetTargets(IntPtr self, uint count, [In] IntPtr[]? targets, IntPtr depth);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ClearTarget(IntPtr self, IntPtr target, [In] float[] color);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetViewports(IntPtr self, uint count, ref Viewport port);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawCall(IntPtr self, uint count, uint start);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ResetDevice(IntPtr self, IntPtr device, uint token);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetBagUint(IntPtr self, ref Guid key, uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetBagUlong(IntPtr self, ref Guid key, ulong value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetBagGuid(IntPtr self, ref Guid key, ref Guid value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetUnknown(IntPtr self, ref Guid key, IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AddStream(IntPtr self, IntPtr type, out uint stream);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetInput(IntPtr self, uint stream, IntPtr type, IntPtr settings);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int WriteSample(IntPtr self, uint stream, IntPtr sample);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int LockBuffer(IntPtr self, out IntPtr data, IntPtr max, IntPtr length);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetEndpoint(IntPtr self, int flow, int role, out IntPtr endpoint);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetText(IntPtr self, out IntPtr text);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Activate(IntPtr self, ref Guid id, uint context, IntPtr settings, out IntPtr found);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int StartClient(IntPtr self, int mode, uint flags, long buffer, long period, ref WaveFormat format, IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetPacket(IntPtr self, out uint frames);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSound(IntPtr self, out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong when);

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
    [StructLayout(LayoutKind.Sequential)] private struct ViewDesc { public uint Format, Dimension, A, B, C; }
    [StructLayout(LayoutKind.Sequential)] private struct SamplerDesc { public int Filter, U, V, W; public float Bias; public uint Anisotropy; public int Comparison; public float R, G, B, A, MinLod, MaxLod; }
    [StructLayout(LayoutKind.Sequential)] private struct Viewport { public float X, Y, W, H, Near, Far; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] private struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra; }

    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);
    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, IntPtr levels, uint count, uint sdk, out IntPtr device, out int level, out IntPtr context);
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(byte[] source, nuint size, string? name, IntPtr defines, IntPtr include, string entry, string target, uint flags, uint effects, out IntPtr code, out IntPtr errors);
    [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(out IntPtr attributes, uint size);
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfplat.dll")] private static extern int MFCreateSample(out IntPtr sample);
    [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(uint size, out IntPtr buffer);
    [DllImport("mfplat.dll")] private static extern int MFCreateDXGIDeviceManager(out uint token, out IntPtr manager);
    [DllImport("mfplat.dll")] private static extern int MFCreateDXGISurfaceBuffer(ref Guid id, IntPtr surface, uint sub, [MarshalAs(UnmanagedType.Bool)] bool bottomUp, out IntPtr buffer);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL(string file, IntPtr stream, IntPtr attributes, out IntPtr writer);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out IntPtr made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr name, ref Guid id, out IntPtr factory);
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid type, IntPtr outer, uint context, ref Guid id, out IntPtr made);
    [DllImport("avrt.dll", CharSet = CharSet.Unicode)] private static extern IntPtr AvSetMmThreadCharacteristics(string task, ref uint index);
    [DllImport("avrt.dll")] private static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWaitableTimerEx(IntPtr security, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr done, IntPtr argument, bool resume);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint wait);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
