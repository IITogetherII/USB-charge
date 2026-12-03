using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PeripheralBattery {
public sealed class HidInfo {
    public string Path, Product, Manufacturer;
    public int Vid, Pid, UsagePage, Usage, InputLength, OutputLength, FeatureLength;
    public override string ToString() { return String.Format("{0:X4}:{1:X4} {2} usage={3:X4}:{4:X4} in={5} out={6} feature={7}", Vid,Pid,Product,UsagePage,Usage,InputLength,OutputLength,FeatureLength); }
}
public static class HidNative {
    [StructLayout(LayoutKind.Sequential)] struct InterfaceData { public int Size; public Guid Guid; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct Attributes { public int Size; public ushort Vid,Pid,Version; }
    [StructLayout(LayoutKind.Sequential)] struct Caps {
        public ushort Usage,UsagePage,InputLength,OutputLength,FeatureLength;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=17)] public ushort[] Reserved;
        public ushort LinkNodes,InputButtons,InputValues,InputIndices,OutputButtons,OutputValues,OutputIndices,FeatureButtons,FeatureValues,FeatureIndices;
    }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr SetupDiGetClassDevs(ref Guid guid,IntPtr enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set,IntPtr device,ref Guid guid,uint index,ref InterfaceData data);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set,ref InterfaceData data,IntPtr detail,uint size,out uint needed,IntPtr device);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle handle,ref Attributes attr);
    [DllImport("hid.dll")] static extern bool HidD_GetProductString(SafeFileHandle handle,byte[] data,int size);
    [DllImport("hid.dll")] static extern bool HidD_GetManufacturerString(SafeFileHandle handle,byte[] data,int size);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle handle,out IntPtr pp);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp,out Caps caps);
    [DllImport("hid.dll",SetLastError=true)] public static extern bool HidD_GetFeature(SafeFileHandle handle,byte[] data,int length);
    [DllImport("hid.dll",SetLastError=true)] public static extern bool HidD_SetFeature(SafeFileHandle handle,byte[] data,int length);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool ReadFile(SafeFileHandle h,IntPtr data,int length,out int count,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteFile(SafeFileHandle h,IntPtr data,int length,out int count,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle h,IntPtr overlapped,out int count,bool wait);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle h,IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern IntPtr CreateEvent(IntPtr security,bool manual,bool initial,string name);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    public static List<HidInfo> Enumerate() {
        var result=new List<HidInfo>(); Guid guid; HidD_GetHidGuid(out guid);
        IntPtr set=SetupDiGetClassDevs(ref guid,IntPtr.Zero,IntPtr.Zero,0x12);
        if(set==new IntPtr(-1)) throw new Win32Exception();
        try { for(uint i=0;;i++) {
            var data=new InterfaceData(); data.Size=Marshal.SizeOf(data);
            if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref guid,i,ref data)) { if(Marshal.GetLastWin32Error()==259) break; throw new Win32Exception(); }
            uint needed; SetupDiGetDeviceInterfaceDetail(set,ref data,IntPtr.Zero,0,out needed,IntPtr.Zero);
            IntPtr detail=Marshal.AllocHGlobal((int)needed);
            try { Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);
                if(!SetupDiGetDeviceInterfaceDetail(set,ref data,detail,needed,out needed,IntPtr.Zero)) continue;
                string path=Marshal.PtrToStringUni(IntPtr.Add(detail,4));
                using(var h=Open(path,false)) {
                    if(h.IsInvalid) continue;
                    var attr=new Attributes();attr.Size=Marshal.SizeOf(attr);
                    if(!HidD_GetAttributes(h,ref attr)) continue;
                    IntPtr pp; if(!HidD_GetPreparsedData(h,out pp))continue;
                    Caps caps; try { if(HidP_GetCaps(pp,out caps)!=0x110000)continue; } finally { HidD_FreePreparsedData(pp); }
                    byte[] str=new byte[512]; HidD_GetProductString(h,str,str.Length);string product=Encoding.Unicode.GetString(str).TrimEnd('\0');
                    Array.Clear(str,0,str.Length);HidD_GetManufacturerString(h,str,str.Length);
                    result.Add(new HidInfo { Path=path,Product=product,Manufacturer=Encoding.Unicode.GetString(str).TrimEnd('\0'),Vid=attr.Vid,Pid=attr.Pid,UsagePage=caps.UsagePage,Usage=caps.Usage,InputLength=caps.InputLength,OutputLength=caps.OutputLength,FeatureLength=caps.FeatureLength });
                }
            } finally { Marshal.FreeHGlobal(detail); }
        }} finally { SetupDiDestroyDeviceInfoList(set); } return result;
    }
    public static SafeFileHandle Open(string path,bool io) { return CreateFile(path,io?0xC0000000u:0u,3,IntPtr.Zero,3,io?0x40000000u:0u,IntPtr.Zero); }
    public static byte[] Read(SafeFileHandle h,int length,int timeout) { byte[] buffer=new byte[length];int count=Transfer(h,buffer,false,timeout); if(count==0)return new byte[0];Array.Resize(ref buffer,count);return buffer; }
    public static void Write(SafeFileHandle h,byte[] bytes,int timeout) { if(Transfer(h,bytes,true,timeout)!=bytes.Length)throw new System.IO.IOException("HID 写入不完整"); }
    static int Transfer(SafeFileHandle h,byte[] bytes,bool write,int timeout) {
        IntPtr memory=Marshal.AllocHGlobal(bytes.Length),ov=Marshal.AllocHGlobal(IntPtr.Size==8?32:20),evt=CreateEvent(IntPtr.Zero,true,false,null);
        try {
            for(int i=0;i<(IntPtr.Size==8?32:20);i++) Marshal.WriteByte(ov,i,0);
            Marshal.WriteIntPtr(ov,IntPtr.Size==8?24:16,evt); if(write)Marshal.Copy(bytes,0,memory,bytes.Length);
            int count; bool ok=write?WriteFile(h,memory,bytes.Length,out count,ov):ReadFile(h,memory,bytes.Length,out count,ov);
            if(!ok) { int err=Marshal.GetLastWin32Error();if(err!=997)throw new Win32Exception(err);
                if(WaitForSingleObject(evt,(uint)timeout)!=0) { CancelIoEx(h,ov);GetOverlappedResult(h,ov,out count,true); return 0; }
                if(!GetOverlappedResult(h,ov,out count,false))throw new Win32Exception();
            }
            if(!write && count>0)Marshal.Copy(memory,bytes,0,count);return count;
        } finally {CloseHandle(evt);Marshal.FreeHGlobal(ov);Marshal.FreeHGlobal(memory);}
    }
}
}
