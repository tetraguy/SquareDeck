using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// Radeon Image Sharpening and Radeon Chill, switched through AMD's own ADLX library (amdadlx64.dll, installed with
/// the Radeon driver), the way AMD Software itself changes them. The interfaces are called straight through their
/// tables of functions, in the order AMD's ADLX SDK headers give them (github.com/GPUOpen-LibrariesAndSDKs/ADLX,
/// SDK/Include/ISystem.h and I3DSettings.h, MIT license). Everything answers null/false where there's no AMD driver.
/// </summary>
public static class AmdAdlx
{
    // ADLX 2.0.0.125, the SDK version these tables come from.
    private const ulong Version = (2UL << 48) | (0UL << 32) | (0UL << 16) | 125UL;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitFn(ulong version, out IntPtr system);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOut(IntPtr self, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetForGpu(IntPtr self, IntPtr gpu, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint SizeFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AtFn(IntPtr self, uint location, out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int BoolOut(IntPtr self, out byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int BoolIn(IntPtr self, byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ReleaseFn(IntPtr self);

    // Positions in each table (IADLXInterface's Acquire, Release and QueryInterface come first, except on IADLXSystem).
    private const int SystemGetGPUs = 1, System3DSettings = 7;
    private const int Release = 1;
    private const int ListSize = 3, ListAtGpu = 11;
    private const int ServicesGetChill = 4, ServicesGetImageSharpening = 6;
    private const int ChillSupported = 3, ChillEnabled = 4, ChillSetEnabled = 8;
    private const int SharpenSupported = 3, SharpenEnabled = 4, SharpenSetEnabled = 7;

    private static readonly object Lock = new();
    private static bool _tried;
    private static IntPtr _system, _gpu, _services;

    private static T Fn<T>(IntPtr iface, int index) where T : Delegate
    {
        IntPtr table = Marshal.ReadIntPtr(iface);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, index * IntPtr.Size));
    }

    private static bool Ok(int result) => result is 0 or 1 or 2; // OK, already enabled, already initialized

    /// <summary>Starts ADLX once (on first use) and finds the first AMD GPU and its 3D settings.</summary>
    private static bool Ready()
    {
        if (_services != IntPtr.Zero) return true;
        if (_tried) return false;
        _tried = true;
        try
        {
            if (!NativeLibrary.TryLoad("amdadlx64.dll", out var lib)) return false;
            IntPtr init = NativeLibrary.TryGetExport(lib, "ADLXInitialize", out var a) ? a : IntPtr.Zero;
            if (init == IntPtr.Zero) return false;
            int r = Marshal.GetDelegateForFunctionPointer<InitFn>(init)(Version, out _system);
            if (!Ok(r) && NativeLibrary.TryGetExport(lib, "ADLXInitializeWithIncompatibleDriver", out var older))
                r = Marshal.GetDelegateForFunctionPointer<InitFn>(older)(Version, out _system);
            if (!Ok(r) || _system == IntPtr.Zero) return false;
            if (!Ok(Fn<GetOut>(_system, SystemGetGPUs)(_system, out var list)) || list == IntPtr.Zero) return false;
            try
            {
                if (Fn<SizeFn>(list, ListSize)(list) == 0) return false;
                if (!Ok(Fn<AtFn>(list, ListAtGpu)(list, 0, out _gpu)) || _gpu == IntPtr.Zero) return false;
            }
            finally { Fn<ReleaseFn>(list, Release)(list); }
            if (!Ok(Fn<GetOut>(_system, System3DSettings)(_system, out _services))) { _services = IntPtr.Zero; return false; }
            return _services != IntPtr.Zero;
        }
        catch (Exception) { _services = IntPtr.Zero; return false; }
    }

    /// <summary>Gets a feature's interface, does something with it and lets it go.</summary>
    private static T? With<T>(int getter, Func<IntPtr, T?> use)
    {
        lock (Lock)
        {
            if (!Ready()) return default;
            IntPtr feature = IntPtr.Zero;
            try
            {
                if (!Ok(Fn<GetForGpu>(_services, getter)(_services, _gpu, out feature)) || feature == IntPtr.Zero) return default;
                return use(feature);
            }
            catch (Exception) { return default; }
            finally { if (feature != IntPtr.Zero) try { Fn<ReleaseFn>(feature, Release)(feature); } catch (Exception) { } }
        }
    }

    private static bool? Get(int getter, int supported, int enabled) => With<bool?>(getter, f =>
    {
        if (!Ok(Fn<BoolOut>(f, supported)(f, out var sup)) || sup == 0) return null;
        return Ok(Fn<BoolOut>(f, enabled)(f, out var on)) ? on != 0 : null;
    });

    private static bool Set(int getter, int supported, int setter, bool on) => With(getter, f =>
        Ok(Fn<BoolOut>(f, supported)(f, out var sup)) && sup != 0 && Ok(Fn<BoolIn>(f, setter)(f, on ? (byte)1 : (byte)0)));

    /// <summary>Radeon Image Sharpening: on, off, or null where it isn't available.</summary>
    public static bool? ImageSharpening => Get(ServicesGetImageSharpening, SharpenSupported, SharpenEnabled);
    public static bool SetImageSharpening(bool on) => Set(ServicesGetImageSharpening, SharpenSupported, SharpenSetEnabled, on);

    /// <summary>Radeon Chill: on, off, or null where it isn't available. (Turning it on turns Anti-Lag off, as AMD Software does.)</summary>
    public static bool? Chill => Get(ServicesGetChill, ChillSupported, ChillEnabled);
    public static bool SetChill(bool on) => Set(ServicesGetChill, ChillSupported, ChillSetEnabled, on);

    // ---- 8.0: a frame rate cap for one game (Experimental "Frame rate cap per game")

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IntOut(IntPtr self, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IntIn(IntPtr self, int value);

    // IADLX3DFrameRateTargetControl (I3DSettings.h): IsSupported, IsEnabled, GetFPS, GetFPSRange, SetEnabled, SetFPS.
    private const int ServicesGetFrtc = 9;
    private const int FrtcSupported = 3, FrtcEnabled = 4, FrtcGetFps = 5, FrtcSetEnabled = 7, FrtcSetFps = 8;
    // IADLX3DChill: IsSupported, IsEnabled, GetFPSRange, GetMinFPS, GetMaxFPS, SetEnabled, SetMinFPS, SetMaxFPS.
    private const int ChillGetMin = 6, ChillGetMax = 7, ChillSetMin = 9, ChillSetMax = 10;

    /// <summary>
    /// What the frame limiter was set to before a cap, to put back afterwards, and the cap SquareDeck set
    /// (<paramref name="Applied"/>; 0 when not known, from a version before 8.5.86).
    /// </summary>
    public sealed record CapState(string Method, bool Enabled, int First, int Second, int Applied = 0);

    /// <summary>The lowest rate ever put back: a lower one left in the snapshot turns the limiter off instead (8.5.86).</summary>
    public const int LowestRestore = 30;

    /// <summary>
    /// Caps the frame rate: Radeon's Frame Rate Target Control where the driver offers it, otherwise Radeon Chill with
    /// its lowest and highest rate both set to the cap. Returns what was there before (null: no AMD limiter).
    /// </summary>
    public static CapState? ApplyCap(int fps)
    {
        var frtc = With<CapState?>(ServicesGetFrtc, f =>
        {
            if (!Ok(Fn<BoolOut>(f, FrtcSupported)(f, out var sup)) || sup == 0) return null;
            Fn<BoolOut>(f, FrtcEnabled)(f, out var on);
            Fn<IntOut>(f, FrtcGetFps)(f, out var old);
            var before = new CapState("frtc", on != 0, old, 0, fps);
            if (!Ok(Fn<IntIn>(f, FrtcSetFps)(f, fps)) || !Ok(Fn<BoolIn>(f, FrtcSetEnabled)(f, 1))) return null;
            return before;
        });
        if (frtc != null) return frtc;
        return With<CapState?>(ServicesGetChill, f =>
        {
            if (!Ok(Fn<BoolOut>(f, ChillSupported)(f, out var sup)) || sup == 0) return null;
            Fn<BoolOut>(f, ChillEnabled)(f, out var on);
            Fn<IntOut>(f, ChillGetMin)(f, out var min);
            Fn<IntOut>(f, ChillGetMax)(f, out var max);
            var before = new CapState("chill", on != 0, min, max, fps);
            // The highest first when lowering, the lowest first when raising, so min never goes above max.
            if (fps < max) { Fn<IntIn>(f, ChillSetMin)(f, fps); Fn<IntIn>(f, ChillSetMax)(f, fps); }
            else { Fn<IntIn>(f, ChillSetMax)(f, fps); Fn<IntIn>(f, ChillSetMin)(f, fps); }
            if (!Ok(Fn<BoolIn>(f, ChillSetEnabled)(f, 1))) return null;
            return before;
        });
    }

    /// <summary>
    /// Puts the frame limiter back as <see cref="ApplyCap"/> found it. 8.5.86, so a stale snapshot can't drag the limiter
    /// back to an old setting (it kept coming back at 15 FPS):
    ///  - only while the limiter still holds SquareDeck's own cap: changed since (in AMD Software, Armoury Crate, a
    ///    Default Game Profile...), it's left as it is now;
    ///  - never to a rate under 30 FPS: a snapshot that low turns the limiter off instead.
    /// </summary>
    public static void RestoreCap(CapState before)
    {
        if (before.Method == "frtc")
            With<bool>(ServicesGetFrtc, f =>
            {
                Fn<IntOut>(f, FrtcGetFps)(f, out var now);
                if (before.Applied > 0 && now > 0 && now != before.Applied) return false; // someone else's setting now
                bool usable = before.First >= LowestRestore;
                if (usable) Fn<IntIn>(f, FrtcSetFps)(f, before.First);
                Fn<BoolIn>(f, FrtcSetEnabled)(f, before.Enabled && usable ? (byte)1 : (byte)0);
                return true;
            });
        else
            With<bool>(ServicesGetChill, f =>
            {
                Fn<IntOut>(f, ChillGetMax)(f, out var now);
                if (before.Applied > 0 && now > 0 && now != before.Applied) return false;
                bool usable = before.First >= LowestRestore && before.Second >= before.First;
                if (usable) { Fn<IntIn>(f, ChillSetMax)(f, before.Second); Fn<IntIn>(f, ChillSetMin)(f, before.First); }
                Fn<BoolIn>(f, ChillSetEnabled)(f, before.Enabled && usable ? (byte)1 : (byte)0);
                return true;
            });
    }

    // ---- 10.1.0: the rest of AMD Software's graphics switches (Settings > Performance > GPU Settings, and game profiles)

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string interfaceId, out IntPtr result);
    [StructLayout(LayoutKind.Sequential)] private struct IntRange { public int Min, Max, Step; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int RangeOut(IntPtr self, out IntRange range);

    private const int QueryInterface = 2;
    private static IntPtr _services1, _services3;
    private static bool _queried;

    /// <summary>
    /// Where a feature is and where its functions sit in its table (I3DSettings.h, I3DSettings1.h and I3DSettings3.h).
    /// From: 0 the 3D settings, for this GPU; 1 the 3D settings, for the whole system; 2 IADLX3DSettingsServices1, for
    /// the whole system; 3 IADLX3DSettingsServices3, for this GPU. IsSupported is 3 and IsEnabled 4 on every one.
    /// </summary>
    private sealed record Spec(int From, int Getter, int SetEnabled, int Range = -1, int Get = -1, int Set = -1, int Get2 = -1, int Set2 = -1);

    private static readonly Dictionary<string, Spec> Specs = new()
    {
        ["antilag"] = new(0, 3, 5),                              // IADLX3DAntiLag
        ["chill"] = new(0, 4, 8, 5, 6, 9, 7, 10),                // IADLX3DChill: range, min, set min, max, set max
        ["boost"] = new(0, 5, 7, 5, 6, 8),                       // IADLX3DBoost: the lowest resolution, in percent
        ["sharpen"] = new(0, 6, 7, 5, 6, 8),                     // IADLX3DImageSharpening: sharpness
        ["rsr"] = new(1, 14, 5, 6, 7, 8),                        // IADLX3DRadeonSuperResolution: sharpness
        ["afmf"] = new(2, 17, 5),                                // IADLX3DAMDFluidMotionFrames
        ["fsr"] = new(3, 19, 5),                                 // IADLX3DFidelityFXSuperResolution (the driver's FSR upgrade)
    };

    /// <summary>Whether AMD's driver library answered (an AMD GPU with its driver installed).</summary>
    public static bool Available { get { lock (Lock) return Ready(); } }

    private static T? WithSpec<T>(string id, Func<IntPtr, Spec, T?> use)
    {
        if (!Specs.TryGetValue(id, out var spec)) return default;
        lock (Lock)
        {
            if (!Ready()) return default;
            if (!_queried)
            {
                _queried = true; // the newer sets of settings, where this driver has them
                try { if (Ok(Fn<QueryFn>(_services, QueryInterface)(_services, "IADLX3DSettingsServices1", out var one))) _services1 = one; } catch (Exception) { }
                try { if (Ok(Fn<QueryFn>(_services, QueryInterface)(_services, "IADLX3DSettingsServices3", out var three))) _services3 = three; } catch (Exception) { }
            }
            IntPtr from = spec.From switch { 2 => _services1, 3 => _services3, _ => _services };
            if (from == IntPtr.Zero) return default;
            IntPtr feature = IntPtr.Zero;
            try
            {
                int r = spec.From is 0 or 3 ? Fn<GetForGpu>(from, spec.Getter)(from, _gpu, out feature) : Fn<GetOut>(from, spec.Getter)(from, out feature);
                if (!Ok(r) || feature == IntPtr.Zero) return default;
                if (!Ok(Fn<BoolOut>(feature, 3)(feature, out var supported)) || supported == 0) return default;
                return use(feature, spec);
            }
            catch (Exception) { return default; }
            finally { if (feature != IntPtr.Zero) try { Fn<ReleaseFn>(feature, Release)(feature); } catch (Exception) { } }
        }
    }

    /// <summary>A feature by its id (rsr, afmf, fsr, antilag, boost, chill, sharpen): on, off, or null where this GPU or driver doesn't have it.</summary>
    public static bool? IsOn(string id) => WithSpec<bool?>(id, (f, _) => Ok(Fn<BoolOut>(f, 4)(f, out var on)) ? on != 0 : null);

    /// <summary>Turns a feature on or off. The driver turns off what can't run beside it, as AMD Software does. True when it took.</summary>
    public static bool SetOn(string id, bool on) => WithSpec(id, (f, spec) => Ok(Fn<BoolIn>(f, spec.SetEnabled)(f, on ? (byte)1 : (byte)0)));

    /// <summary>A feature's amount and what it may be: sharpness, Boost's lowest resolution, or Chill's idle (second: false) and peak (second: true) FPS. Null where there's none.</summary>
    public static (int Min, int Max, int Step, int Value)? Level(string id, bool second = false) => WithSpec<(int, int, int, int)?>(id, (f, spec) =>
    {
        int get = second ? spec.Get2 : spec.Get;
        if (spec.Range < 0 || get < 0) return null;
        if (!Ok(Fn<RangeOut>(f, spec.Range)(f, out var range)) || !Ok(Fn<IntOut>(f, get)(f, out var value))) return null;
        return (range.Min, range.Max, Math.Max(1, range.Step), value);
    });

    public static bool SetLevel(string id, int value, bool second = false) => WithSpec(id, (f, spec) =>
    {
        int set = second ? spec.Set2 : spec.Set;
        if (set < 0) return false;
        if (spec.Get2 >= 0)
        {
            // Chill: the idle rate never above the peak. The other end moves with it when they'd cross.
            Fn<IntOut>(f, spec.Get)(f, out var min);
            Fn<IntOut>(f, spec.Get2)(f, out var max);
            if (!second && value > max) Fn<IntIn>(f, spec.Set2)(f, value);
            if (second && value < min) Fn<IntIn>(f, spec.Set)(f, value);
        }
        return Ok(Fn<IntIn>(f, set)(f, value));
    });

    /// <summary>Which limiter a cap would use: "Frame Rate Target Control", "Radeon Chill", or null (none here).</summary>
    public static string? CapMethod()
    {
        bool frtc = With<bool>(ServicesGetFrtc, f => Ok(Fn<BoolOut>(f, FrtcSupported)(f, out var sup)) && sup != 0);
        if (frtc) return "Frame Rate Target Control";
        return Chill != null ? "Radeon Chill" : null;
    }

    // ---- 10.6.3: Variable Graphics Memory (how much RAM is set aside for the graphics), the way AMD Software's own
    // Performance > Tuning page changes it. ADLX SDK/Include/ISystem3.h: IADLXSystem3 (asked for from IADLXSystem by
    // name), IADLXVariableGraphicsMemory, its option and its option list. Needs a driver new enough to have it and a
    // processor AMD offers it on; null everywhere else. Setting an option makes the driver restart the PC.

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DoubleOut(IntPtr self, out double value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetPtr(IntPtr self, IntPtr value);

    private const int SystemQueryInterface = 2;      // IADLXSystem: GetHybridGraphicsType, GetGPUs, QueryInterface, ...
    private const int System3GetVgm = 6;             // IADLXSystem3: Acquire, Release, QueryInterface, power tuning, multimedia, apps list, this
    private const int VgmSupported = 3, VgmGetDefault = 4, VgmGetOption = 5, VgmGetOptions = 6, VgmSetOption = 7;
    private const int OptionName = 3, OptionMode = 4, OptionCarved = 5, OptionRemaining = 6;
    private const int ListAt = 7;                    // IADLXList.At (the item as IADLXInterface)

    /// <summary>One choice of graphics memory: the driver's name for it, whether it's Auto, the GB set aside and the GB left for Windows.</summary>
    public sealed record VramOption(int Index, string Name, bool Auto, double Gb, double LeftGb);

    /// <summary>What the driver offers, with the one in use (by position in <see cref="Options"/>; -1 when it couldn't be matched).</summary>
    public sealed record VramChoices(List<VramOption> Options, int Current);

    private static VramOption ReadOption(IntPtr option, int index)
    {
        string name = Ok(Fn<GetOut>(option, OptionName)(option, out var text)) && text != IntPtr.Zero ? Marshal.PtrToStringAnsi(text) ?? "" : "";
        Fn<IntOut>(option, OptionMode)(option, out var mode);
        Fn<DoubleOut>(option, OptionCarved)(option, out var gb);
        Fn<DoubleOut>(option, OptionRemaining)(option, out var left);
        return new VramOption(index, name, mode == 0, gb, left);
    }

    /// <summary>Opens the Variable Graphics Memory interface, uses it and lets it go. Default where the driver hasn't got it.</summary>
    private static T? WithVgm<T>(Func<IntPtr, T?> use)
    {
        lock (Lock)
        {
            Ready(); // starts ADLX; the 3D settings it also looks for aren't needed here
            if (_system == IntPtr.Zero) return default;
            IntPtr system3 = IntPtr.Zero, vgm = IntPtr.Zero;
            try
            {
                if (!Ok(Fn<QueryFn>(_system, SystemQueryInterface)(_system, "IADLXSystem3", out system3)) || system3 == IntPtr.Zero) return default;
                if (!Ok(Fn<GetOut>(system3, System3GetVgm)(system3, out vgm)) || vgm == IntPtr.Zero) return default;
                if (!Ok(Fn<BoolOut>(vgm, VgmSupported)(vgm, out var supported)) || supported == 0) return default;
                return use(vgm);
            }
            catch (Exception) { return default; }
            finally
            {
                if (vgm != IntPtr.Zero) try { Fn<ReleaseFn>(vgm, Release)(vgm); } catch (Exception) { }
                if (system3 != IntPtr.Zero) try { Fn<ReleaseFn>(system3, Release)(system3); } catch (Exception) { }
            }
        }
    }

    /// <summary>The graphics memory choices the AMD driver offers on this PC, or null where it offers none.</summary>
    public static VramChoices? VramOptions() => WithVgm<VramChoices>(vgm =>
    {
        if (!Ok(Fn<GetOut>(vgm, VgmGetOptions)(vgm, out var list)) || list == IntPtr.Zero) return null;
        var options = new List<VramOption>();
        try
        {
            uint count = Fn<SizeFn>(list, ListSize)(list);
            for (uint i = 0; i < count && i < 32; i++)
            {
                if (!Ok(Fn<AtFn>(list, ListAt)(list, i, out var item)) || item == IntPtr.Zero) continue;
                try { options.Add(ReadOption(item, (int)i)); }
                finally { Fn<ReleaseFn>(item, Release)(item); }
            }
        }
        finally { Fn<ReleaseFn>(list, Release)(list); }
        if (options.Count == 0) return null;
        int current = -1;
        if (Ok(Fn<GetOut>(vgm, VgmGetOption)(vgm, out var now)) && now != IntPtr.Zero)
        {
            try
            {
                var o = ReadOption(now, -1);
                current = options.FindIndex(x => x.Auto == o.Auto && Math.Abs(x.Gb - o.Gb) < 0.26 && (x.Name == o.Name || o.Name.Length == 0));
                if (current < 0) current = options.FindIndex(x => x.Auto == o.Auto && Math.Abs(x.Gb - o.Gb) < 0.26);
            }
            finally { Fn<ReleaseFn>(now, Release)(now); }
        }
        return new VramChoices(options, current);
    });

    /// <summary>
    /// Sets the graphics memory to one of <see cref="VramOptions"/> (by its Index). The driver restarts the PC itself to
    /// apply it, so ask first. False when the driver refused.
    /// </summary>
    public static bool SetVramOption(int index) => WithVgm<bool>(vgm =>
    {
        if (!Ok(Fn<GetOut>(vgm, VgmGetOptions)(vgm, out var list)) || list == IntPtr.Zero) return false;
        try
        {
            if (index < 0 || index >= Fn<SizeFn>(list, ListSize)(list)) return false;
            if (!Ok(Fn<AtFn>(list, ListAt)(list, (uint)index, out var item)) || item == IntPtr.Zero) return false;
            try { return Ok(Fn<SetPtr>(vgm, VgmSetOption)(vgm, item)); }
            finally { Fn<ReleaseFn>(item, Release)(item); }
        }
        finally { Fn<ReleaseFn>(list, Release)(list); }
    });
}
