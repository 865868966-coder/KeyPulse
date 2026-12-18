using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KeyPulse {
// This build targets x64. Only button, make/break and device fields are read.
[StructLayout(LayoutKind.Explicit,Size=48)]
internal struct Packet {
    [FieldOffset(0)] public uint Type;
    [FieldOffset(8)] public IntPtr Device;
    [FieldOffset(24)] public ushort Scan;
    [FieldOffset(26)] public ushort Flags;
    [FieldOffset(28)] public ushort Buttons;
    [FieldOffset(30)] public ushort Virtual;
}
internal sealed class Decoder {
    readonly Dictionary<IntPtr,HashSet<int>> held = new Dictionary<IntPtr,HashSet<int>>();
    public void Reset() { held.Clear(); }
    public void Remove(IntPtr id) { held.Remove(id); }
    public void Decode(Packet r,Action<int,int> emit) {
        if(r.Type==0) {
            int down=r.Buttons & 0x155;
            if(down==0) return;
            int n=0; while(down!=0) {down&=down-1; n++;}
            emit(n,0);
        } else if(r.Type==1 && r.Scan!=0xff && r.Virtual<255) {
            int key=(r.Scan==0?0x10000+r.Virtual:r.Scan) | ((r.Flags&6)<<18);
            HashSet<int> keys;
            if(!held.TryGetValue(r.Device,out keys)) held[r.Device]=keys=new HashSet<int>();
            if((r.Flags&1)!=0) keys.Remove(key);
            else if(keys.Add(key)) emit(0,1);
        }
    }
}
internal sealed class Input : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public ushort Page,Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr handle,uint command,out Packet packet,ref uint size,uint header);
    readonly HwndSource sink;
    readonly Action<int,int> emit;
    readonly Decoder decoder=new Decoder();
    public bool Enabled {get;private set;}
    public Input(Action<int,int> hit) {
        emit=hit;
        var options=new HwndSourceParameters("KeyPulse Input"){ParentWindow=new IntPtr(-3), WindowStyle=0,Width=0,Height=0};
        sink=new HwndSource(options); sink.AddHook(Hook);
    }
    public void Listen(bool enable) {
        if(Enabled==enable) return;
        uint flags=enable?0x2100u:1u;
        IntPtr hwnd=enable?sink.Handle:IntPtr.Zero;
        var dev=new Device[]{new Device{Page=1,Usage=2,Flags=flags,Target=hwnd},new Device{Page=1,Usage=6,Flags=flags,Target=hwnd}};
        if(!RegisterRawInputDevices(dev,2,(uint)Marshal.SizeOf(typeof(Device)))) throw new Win32Exception();
        Enabled=enable; decoder.Reset();
    }
    IntPtr Hook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled) {
        if(msg==0xFE && w.ToInt64()==2) decoder.Remove(l);
        if(msg==0xFF && Enabled) {
            Packet p; uint size=48;
            uint read=GetRawInputData(l,0x10000003,out p,ref size,24);
            if(read>=40 && read<=48) decoder.Decode(p,emit);
        }
        return IntPtr.Zero;
    }
    public void Dispose() { try {Listen(false);} finally {sink.Dispose();} }
}
}
