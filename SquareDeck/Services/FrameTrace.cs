using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// Counts the frames programs draw, from Windows itself: a live event trace of the graphics system's "present" events
/// (Direct3D 10 to 12 through DXGI, Direct3D 9, and the graphics kernel for Vulkan and OpenGL), the same events
/// Xbox Game Bar's counter reads. No other program is involved; this is Windows' own tracing, called directly.
/// Windows only lets an administrator (or a member of "Performance Log Users") start a trace.
/// </summary>
internal sealed class FrameTrace
{
    public const byte Dxgi = 0, Direct3D9 = 1, Kernel = 2;

    private const string SessionName = "SquareDeckFrames";
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly Guid KernelProvider = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private const ushort DxgiPresent = 42, D3D9Present = 1, KernelPresent = 184;
    private const ulong KernelKeywords = 0x8000001; // Base and Present

    private static readonly (long Lo, long Hi) DxgiId = Halves(DxgiProvider), D3D9Id = Halves(D3D9Provider), KernelId = Halves(KernelProvider);

    private static (long, long) Halves(Guid g)
    {
        var b = g.ToByteArray();
        return (BitConverter.ToInt64(b, 0), BitConverter.ToInt64(b, 8));
    }

    private delegate void RecordCallback(IntPtr record);

    private readonly Action<int, byte, long> _frame;
    private readonly RecordCallback _callback; // kept, so it isn't collected while Windows still calls it
    private ulong _session, _trace = ulong.MaxValue;
    private IntPtr _logfile, _name;
    private Thread? _thread;

    /// <param name="frame">Called for each frame: the process, where it was seen, and when (Windows file time, UTC).</param>
    public FrameTrace(Action<int, byte, long> frame)
    {
        _frame = frame;
        _callback = OnRecord;
    }

    public bool Running => _thread is { IsAlive: true };

    // ---- EVENT_TRACE_PROPERTIES (120 bytes), followed by room for the session's name
    private const int PropsSize = 120, PropsTotal = PropsSize + 2 * 520;

    private static IntPtr NewProps(bool millisecondFlush)
    {
        IntPtr p = Marshal.AllocHGlobal(PropsTotal);
        for (int i = 0; i < PropsTotal; i += 8) Marshal.WriteInt64(p, i, 0);
        Marshal.WriteInt32(p, 0, PropsTotal);          // Wnode.BufferSize
        Marshal.WriteInt32(p, 40, 1);                  // Wnode.ClientContext: the precise clock
        Marshal.WriteInt32(p, 44, 0x00020000);         // Wnode.Flags: WNODE_FLAG_TRACED_GUID
        Marshal.WriteInt32(p, 48, 64);                 // BufferSize, KB
        Marshal.WriteInt32(p, 64, millisecondFlush ? 0x110 : 0x100); // LogFileMode: real time (and the flush timer in ms)
        Marshal.WriteInt32(p, 68, millisecondFlush ? 200 : 1);       // FlushTimer
        Marshal.WriteInt32(p, 116, PropsSize);         // LoggerNameOffset
        return p;
    }

    /// <summary>Starts counting. 0 when it started, else Windows' error number (5: not allowed).</summary>
    public int Start()
    {
        if (Running) return 0;
        // One left behind by a copy that didn't close properly.
        IntPtr old = NewProps(false);
        ControlTraceW(0, SessionName, old, 1);
        Marshal.FreeHGlobal(old);

        IntPtr props = NewProps(true);
        uint rc = StartTraceW(out _session, SessionName, props);
        if (rc == 87) // an older Windows that doesn't take the flush timer in milliseconds
        {
            Marshal.FreeHGlobal(props);
            props = NewProps(false);
            rc = StartTraceW(out _session, SessionName, props);
        }
        Marshal.FreeHGlobal(props);
        if (rc != 0) { _session = 0; return (int)rc; }

        Enable(DxgiProvider, 5, 0);
        Enable(D3D9Provider, 5, 0);
        Enable(KernelProvider, 4, KernelKeywords);

        // EVENT_TRACE_LOGFILEW (448 bytes on 64-bit Windows): the session's name, real time, one callback per event.
        _logfile = Marshal.AllocHGlobal(448);
        for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(_logfile, i, 0);
        _name = Marshal.StringToHGlobalUni(SessionName);
        Marshal.WriteIntPtr(_logfile, 8, _name);
        Marshal.WriteInt32(_logfile, 28, 0x10000100); // PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD
        Marshal.WriteIntPtr(_logfile, 424, Marshal.GetFunctionPointerForDelegate(_callback));
        _trace = OpenTraceW(_logfile);
        if (_trace == ulong.MaxValue || _trace == 0xFFFFFFFF)
        {
            int error = Marshal.GetLastWin32Error();
            _trace = ulong.MaxValue;
            Stop();
            return error == 0 ? 1 : error;
        }
        ulong handle = _trace;
        _thread = new Thread(() => { try { ProcessTrace(new[] { handle }, 1, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { } })
        {
            IsBackground = true, Name = "SquareDeck frame counter"
        };
        _thread.Start();
        return 0;
    }

    private void Enable(Guid provider, byte level, ulong keywords) =>
        EnableTraceEx2(_session, ref provider, 1, level, keywords, 0, 0, IntPtr.Zero);

    public void Stop()
    {
        if (_session != 0)
        {
            IntPtr props = NewProps(false);
            ControlTraceW(_session, null, props, 1);
            Marshal.FreeHGlobal(props);
            _session = 0;
        }
        if (_trace != ulong.MaxValue) { CloseTrace(_trace); _trace = ulong.MaxValue; }
        try { _thread?.Join(2000); } catch (Exception) { }
        if (_thread is not { IsAlive: true })
        {
            if (_logfile != IntPtr.Zero) { Marshal.FreeHGlobal(_logfile); _logfile = IntPtr.Zero; }
            if (_name != IntPtr.Zero) { Marshal.FreeHGlobal(_name); _name = IntPtr.Zero; }
        }
        _thread = null;
    }

    /// <summary>One event (EVENT_RECORD): the process at 12, the time at 16, the provider at 24, the event's number at 40.</summary>
    private void OnRecord(IntPtr record)
    {
        try
        {
            long lo = Marshal.ReadInt64(record, 24), hi = Marshal.ReadInt64(record, 32);
            ushort id = (ushort)Marshal.ReadInt16(record, 40);
            byte source;
            if (lo == KernelId.Lo && hi == KernelId.Hi) { if (id != KernelPresent) return; source = Kernel; }
            else if (lo == DxgiId.Lo && hi == DxgiId.Hi) { if (id != DxgiPresent) return; source = Dxgi; }
            else if (lo == D3D9Id.Lo && hi == D3D9Id.Hi) { if (id != D3D9Present) return; source = Direct3D9; }
            else return;
            _frame(Marshal.ReadInt32(record, 12), source, Marshal.ReadInt64(record, 16));
        }
        catch (Exception) { } // never back into Windows
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong handle, string name, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong handle, string? name, IntPtr properties, uint code);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern ulong OpenTraceW(IntPtr logfile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong handle);
}
