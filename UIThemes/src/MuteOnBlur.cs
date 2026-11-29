using System.Diagnostics;
using System.Runtime.InteropServices;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Mutes the game while another program has focus. Instead of touching the game's volume settings, it mutes
/// this process's audio sessions in Windows (the same switch as the volume mixer), so music and effects stop
/// together and the saved settings never change.
///
/// - Waits <see cref="DelaySeconds"/> before muting, so a quick Alt+Tab doesn't cut the sound.
/// - Only unmutes sessions it muted itself; a session already muted in the mixer is left alone.
/// - A marker file remembers that it muted the game, so a crash while muted gets undone at the next start
///   (Windows remembers an app's mute in the mixer).
/// - Ctrl+Alt+S turns it on or off for the session (<see cref="Toggle"/>); the setting is the start value.
///
/// Came from Window Fit, the author's personal mod, merged into UI Themes in 0.6.0.
/// </summary>
internal static class MuteOnBlur
{
    private const double DelaySeconds = 0.5;
    private const string MarkerName = "muted.flag";

    private static readonly Stopwatch unfocusedFor = new();
    private static readonly uint pid = (uint)Environment.ProcessId;
    private static bool muted;
    private static bool startupChecked;
    private static bool failed;
    private static Guid eventContext = Guid.NewGuid();

    private static string Marker => Path.Combine(Core.OutDir, MarkerName);

    /// <summary>False when the setting is off: only the after-crash unmute still runs.</summary>
    public static bool Enabled;

    /// <summary>Ctrl+Alt+S: on/off for this session. Turning it off while muted gives the sound back now.</summary>
    public static bool Toggle()
    {
        Enabled = !Enabled;
        failed = false; // Turning it on again also retries after an error.
        if (!Enabled)
        {
            unfocusedFor.Reset();
            Unmute("turned off");
        }
        Log.Info($"Mute when unfocused: {(Enabled ? "on" : "off")} (hotkey).");
        return Enabled;
    }

    public static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(DWGame), "Update"),
            postfix: new HarmonyMethod(typeof(MuteOnBlur), nameof(UpdatePostfix)));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Unmute("game closing");
    }

    private static void UpdatePostfix()
    {
        if (failed)
        {
            return;
        }
        try
        {
            if (!startupChecked)
            {
                startupChecked = true;
                if (File.Exists(Marker))
                {
                    Log.Info("The game was muted on focus loss when it last closed; unmuting once its audio starts.");
                    recovery.Start();
                }
            }
            RecoverAfterCrash();
            if (!Enabled)
            {
                return;
            }

            if (IsForeground())
            {
                unfocusedFor.Reset();
                if (muted)
                {
                    Unmute("focus back");
                }
                return;
            }
            if (!unfocusedFor.IsRunning)
            {
                unfocusedFor.Start();
            }
            if (!muted && unfocusedFor.Elapsed.TotalSeconds >= DelaySeconds)
            {
                int n = SetSessionsMute(true, all: false);
                muted = true;
                File.WriteAllText(Marker, DateTime.Now.ToString("O"));
                Log.Info($"Focus lost: muted {n} audio session(s).");
            }
        }
        catch (Exception e)
        {
            failed = true;
            Log.Error("Mute on focus loss failed, turned off for this session: " + e);
        }
    }

    private static void Unmute(string why)
    {
        if (!muted)
        {
            return;
        }
        muted = false;
        try
        {
            int n = SetSessionsMute(false, all: false);
            File.Delete(Marker);
            Log.Info($"Unmuted {n} audio session(s) ({why}).");
        }
        catch (Exception e)
        {
            Log.Error("Unmuting failed: " + e);
        }
    }

    // After a crash while muted: the game's audio sessions may only appear a while after the start, so this
    // tries once a second for half a minute, while the game has focus.
    private static readonly Stopwatch recovery = new();
    private static double nextRecoveryTry;

    private static void RecoverAfterCrash()
    {
        if (!recovery.IsRunning || !IsForeground() || recovery.Elapsed.TotalSeconds < nextRecoveryTry)
        {
            return;
        }
        nextRecoveryTry = recovery.Elapsed.TotalSeconds + 1;
        int n = SetSessionsMute(false, all: true);
        bool gaveUp = recovery.Elapsed.TotalSeconds > 30;
        if (n > 0 || gaveUp)
        {
            recovery.Reset();
            File.Delete(Marker);
            Log.Info(n > 0 ? $"Unmuted {n} audio session(s) left muted by the last run." : "No muted audio session found to restore.");
        }
    }

    /// <summary>The foreground window belongs to this process (the game window or one of its dialogs).</summary>
    private static bool IsForeground()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
        {
            return false;
        }
        GetWindowThreadProcessId(fg, out uint owner);
        return owner == pid;
    }

    // Sessions this mod muted, by session instance id, so it only unmutes those.
    private static readonly HashSet<string> mutedByUs = new();

    /// <summary>
    /// Mutes or unmutes this process's sessions on every active output device. Muting skips sessions that are
    /// already muted (the player's choice); unmuting touches only the ones this mod muted, or with
    /// <paramref name="all"/> (after a crash, when that list is gone) every muted one. Returns how many changed.
    /// </summary>
    private static int SetSessionsMute(bool mute, bool all)
    {
        int changed = 0;
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(EnumeratorType);
        try
        {
            enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceStateActive, out var devices);
            devices.GetCount(out uint deviceCount);
            for (uint d = 0; d < deviceCount; d++)
            {
                devices.Item(d, out var device);
                var iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out object o);
                var manager = (IAudioSessionManager2)o;
                manager.GetSessionEnumerator(out var sessions);
                sessions.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    sessions.GetSession(i, out var session);
                    if (session.GetProcessId(out uint sessionPid) < 0 || sessionPid != pid)
                    {
                        continue;
                    }
                    session.GetSessionInstanceIdentifier(out IntPtr idPtr);
                    string id = Marshal.PtrToStringUni(idPtr) ?? "";
                    Marshal.FreeCoTaskMem(idPtr);
                    var volume = (ISimpleAudioVolume)session;
                    volume.GetMute(out int isMuted);
                    if (mute)
                    {
                        if (isMuted != 0)
                        {
                            continue; // Muted by the player in the mixer: not ours to undo.
                        }
                        volume.SetMute(1, ref eventContext);
                        mutedByUs.Add(id);
                        changed++;
                    }
                    else if (isMuted != 0 && (all || mutedByUs.Contains(id)))
                    {
                        volume.SetMute(0, ref eventContext);
                        changed++;
                    }
                }
            }
        }
        finally
        {
            if (!mute)
            {
                mutedByUs.Clear();
            }
        }
        return changed;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    // ── Windows Core Audio (mmdeviceapi.h, audiopolicy.h) ──

    private const uint DeviceStateActive = 1;
    private const int ClsctxAll = 23;

    private enum EDataFlow { Render = 0 }

    // Created from the CLSID and cast only to the interface (a QueryInterface). The game (NAudio) and other mods
    // declare their own MMDeviceEnumerator class; once one of them has created the enumerator, .NET hands back
    // that same wrapper, typed as their class, and `new OurClass()` then fails with "Unable to cast object of
    // type 'MMDeviceEnumerator' to type 'MMDeviceEnumerator'" (seen 2026-11-29).
    private static readonly Type EnumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), throwOnError: true);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(EDataFlow dataFlow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        void RegisterEndpointNotificationCallback(IntPtr client);
        void UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(int access, out IntPtr properties);
        void GetId(out IntPtr id);
        void GetState(out uint state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        void RegisterSessionNotification(IntPtr notification);
        void UnregisterSessionNotification(IntPtr notification);
        void RegisterDuckNotification(IntPtr sessionId, IntPtr notification);
        void UnregisterDuckNotification(IntPtr notification);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        void GetState(out int state);
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, IntPtr eventContext);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, IntPtr eventContext);
        void GetGroupingParam(out Guid grouping);
        void SetGroupingParam(IntPtr grouping, IntPtr eventContext);
        void RegisterAudioSessionNotification(IntPtr notification);
        void UnregisterAudioSessionNotification(IntPtr notification);
        // IAudioSessionControl2
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint processId);
        [PreserveSig] int IsSystemSoundsSession();
        void SetDuckingPreference(int optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid eventContext);
        void GetMasterVolume(out float level);
        void SetMute(int mute, ref Guid eventContext);
        void GetMute(out int mute);
    }
}
