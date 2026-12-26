using System;
using System.Runtime.InteropServices;

public static class GameAudio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Enumerator {}
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Devices {
        void EnumAudioEndpoints(int flow, int mask, out Collection result);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection {
        void GetCount(out int count);
        void Item(int index, out Device device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate(ref Guid iid, int context, IntPtr param, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {
        void Unused1(); void Unused2();
        void GetSessionEnumerator(out Sessions sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Sessions {
        void GetCount(out int count);
        void GetSession(int index, out Session session);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Session {
        void Unused1(); void Unused2(); void Unused3(); void Unused4(); void Unused5();
        void Unused6(); void Unused7(); void Unused8(); void Unused9(); void Unused10(); void Unused11();
        void GetProcessId(out int pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume {
        void Unused1(); void Unused2();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
    public static int Mute(int pid) {
        int count = 0;
        var devices = (Devices)new Enumerator();
        devices.EnumAudioEndpoints(0, 1, out var endpoints);
        endpoints.GetCount(out int n);
        for (int i=0;i<n;i++) {
            endpoints.Item(i, out var device);
            var iid=typeof(Manager).GUID;
            device.Activate(ref iid,23,IntPtr.Zero,out var manager);
            ((Manager)manager).GetSessionEnumerator(out var sessions);
            sessions.GetCount(out int length);
            for(int j=0;j<length;j++) {
                sessions.GetSession(j,out var session);
                session.GetProcessId(out int owner);
                if (owner!=pid) continue;
                var volume=(Volume)session;
                volume.GetMute(out bool muted);
                if (!muted) {
                    var context=Guid.Empty;
                    volume.SetMute(true,ref context);
                }
                count++;
            }
        }
        return count;
    }
}

