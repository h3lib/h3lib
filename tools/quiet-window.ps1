# Keeps a test run out of the way. Dot-source it, then call these every second or so while the program runs:
#   Move-ToSecondDesktop <process id> [-Desktop 1]   moves its windows to the second virtual desktop, or that one, as they appear
#   Set-Speaker <process id> <name>     plays its sound on another output, such as 'Digital Audio (S/PDIF)'. It counts for
#                                       programs that play on the default speaker. Windows remembers it, as with Set-Mute.
#   Set-Mute <process id>               mutes its sound. Windows remembers that for the program's path, also after it ended,
#                                       so only use it on a copy of the program that nobody plays with.
# Moving is only for Windows 10 build 19041 to 19045: Windows has no public way
# to move another program's window, and the private one changes with each version. It does nothing with only one desktop.
Add-Type -ErrorAction Stop -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class SecondDesktop
{
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider10 { [PreserveSig] int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetAt(int index, ref Guid iid, out IntPtr item); }

    [ComImport, Guid("F31574D6-B682-4CDC-BD56-1827860ABEC6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int MoveViewToDesktop(IntPtr view, IntPtr desktop);
        [PreserveSig] int CanViewMoveDesktops(IntPtr view, out int can);
        [PreserveSig] int GetCurrentDesktop(out IntPtr desktop);
        [PreserveSig] int GetDesktops(out IObjectArray desktops);
    }

    [ComImport, Guid("1841C6D7-4F9D-42C0-AF41-8747538F10E5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IViews
    {
        [PreserveSig] int GetViews(out IntPtr views);
        [PreserveSig] int GetViewsByZOrder(out IntPtr views);
        [PreserveSig] int GetViewsByAppUserModelId(IntPtr id, out IntPtr views);
        [PreserveSig] int GetViewForHwnd(IntPtr window, out IntPtr view);
    }

    delegate bool EnumProc(IntPtr window, IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr arg);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    static readonly HashSet<IntPtr> moved = new HashSet<IntPtr>();

    static object Service(object shell, string service, Type type)
    {
        Guid s = new Guid(service), i = type.GUID;
        object result;
        Marshal.ThrowExceptionForHR(((IServiceProvider10)shell).QueryService(ref s, ref i, out result));
        return result;
    }

    // To the desktop with that number, from 1. With 0, to the second, or another one if that is in front.
    public static int Move(int process, int number)
    {
        var windows = new List<IntPtr>();
        EnumWindows((w, a) => { uint p; GetWindowThreadProcessId(w, out p); if (p == process && IsWindowVisible(w) && !moved.Contains(w)) windows.Add(w); return true; }, IntPtr.Zero);
        if (windows.Count == 0) return 0;

        object shell = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2F03A33-21F5-47FA-B4BB-156362A2F239")));
        var manager = (IManager)Service(shell, "C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B", typeof(IManager));
        var views = (IViews)Service(shell, "1841C6D7-4F9D-42C0-AF41-8747538F10E5", typeof(IViews));
        IObjectArray desktops;
        Marshal.ThrowExceptionForHR(manager.GetDesktops(out desktops));
        int count;
        desktops.GetCount(out count);
        if (count < 2) return 0;
        Guid id = new Guid("FF72FFDD-BE7E-43FC-9C03-AD81681E88E4");
        IntPtr current, target;
        manager.GetCurrentDesktop(out current);
        Marshal.ThrowExceptionForHR(desktops.GetAt(number > 0 ? number - 1 : 1, ref id, out target));
        if (target == current && number == 0) Marshal.ThrowExceptionForHR(desktops.GetAt(count > 2 ? 2 : 0, ref id, out target));   // they are on the second

        int done = 0;
        foreach (IntPtr w in windows)
        {
            IntPtr view;
            if (views.GetViewForHwnd(w, out view) != 0 || view == IntPtr.Zero) continue;   // not one the taskbar knows
            if (manager.MoveViewToDesktop(view, target) == 0) { moved.Add(w); done++; }
        }
        return done;
    }
}

public static class ProgramSound
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IDeviceList list); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceList { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int GetSessionEnumerator(out ISessionList list); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionList { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int index, out ISession session); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E();
        [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J(); [PreserveSig] int K();
        [PreserveSig] int GetProcessId(out int process);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context); [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context); [PreserveSig] int GetMute(out int mute);
    }

    // On every speaker, as the program picks its own. Returns how many of its sounds are muted now.
    public static int Mute(int process)
    {
        var devices = (IDevices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IDeviceList list;
        Marshal.ThrowExceptionForHR(devices.EnumAudioEndpoints(0, 1, out list));
        int count, muted = 0;
        list.GetCount(out count);
        for (int i = 0; i < count; i++)
        {
            IDevice device; object found; ISessionList sessions; int n;
            Guid id = typeof(ISessions).GUID, none = Guid.Empty;
            if (list.Item(i, out device) != 0 || device.Activate(ref id, 23, IntPtr.Zero, out found) != 0) continue;
            if (((ISessions)found).GetSessionEnumerator(out sessions) != 0) continue;
            sessions.GetCount(out n);
            for (int j = 0; j < n; j++)
            {
                ISession session; int owner, on;
                if (sessions.GetSession(j, out session) != 0) continue;
                session.GetProcessId(out owner);
                if (owner != process) continue;
                var volume = (IVolume)session;
                volume.SetMute(1, ref none);
                if (volume.GetMute(out on) == 0 && on != 0) muted++;
            }
        }
        return muted;
    }
}

// The "app volume and device" page of Windows' settings; also private, this one up to Windows 10.
public static class ProgramSpeaker
{
    [ComImport, Guid("2A59116D-6C4F-45E0-A74F-707E3FEF9258"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IPolicy
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        void K(); void L(); void M(); void N(); void O(); void P(); void Q(); void R(); void S();
        [PreserveSig] int SetPersistedDefaultAudioEndpoint(int process, int flow, int role, IntPtr device);
        [PreserveSig] int GetPersistedDefaultAudioEndpoint(int process, int flow, int role, out IntPtr device);
    }
    [DllImport("combase.dll", PreserveSig = false)] static extern void RoGetActivationFactory(IntPtr name, ref Guid iid, [MarshalAs(UnmanagedType.IInspectable)] out object factory);
    [DllImport("combase.dll", PreserveSig = false)] static extern void WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string text, int length, out IntPtr made);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr text, out int length);

    public static bool Set(int process, string device)
    {
        const string Name = "Windows.Media.Internal.AudioPolicyConfig";
        IntPtr name, id;
        WindowsCreateString(Name, Name.Length, out name);
        WindowsCreateString(device, device.Length, out id);
        Guid iid = typeof(IPolicy).GUID;
        object factory;
        RoGetActivationFactory(name, ref iid, out factory);
        var policy = (IPolicy)factory;
        for (int role = 0; role < 2; role++) Marshal.ThrowExceptionForHR(policy.SetPersistedDefaultAudioEndpoint(process, 0, role, id));
        IntPtr now; int length;
        Marshal.ThrowExceptionForHR(policy.GetPersistedDefaultAudioEndpoint(process, 0, 1, out now));
        bool same = string.Equals(Marshal.PtrToStringUni(WindowsGetStringRawBuffer(now, out length)), device, StringComparison.OrdinalIgnoreCase);
        WindowsDeleteString(name); WindowsDeleteString(id);
        return same;
    }
}
'@

function Move-ToSecondDesktop([int]$ProcessId, [int]$Desktop = 0) { try { [SecondDesktop]::Move($ProcessId, $Desktop) } catch { Write-Host "couldn't move the window: $($_.Exception.Message)"; 0 } }
function Set-Mute([int]$ProcessId) { try { [ProgramSound]::Mute($ProcessId) } catch { Write-Host "couldn't mute: $($_.Exception.Message)"; 0 } }
function Set-Speaker([int]$ProcessId, [string]$Name) {
    try {
        $d = Get-PnpDevice -Class AudioEndpoint -Status OK -ErrorAction Stop | Where-Object { $_.FriendlyName -like "$Name*" -and $_.InstanceId -like '*{0.0.0.*' } | Select-Object -First 1
        if (-not $d) { Write-Host "no output called $Name"; return $false }
        [ProgramSpeaker]::Set($ProcessId, '\\?\' + $d.InstanceId.Replace('\', '#') + '#{e6327cad-dcec-4949-ae8a-991e976a79d2}')
    } catch { $false }
}
