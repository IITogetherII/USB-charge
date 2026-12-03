using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

// Read-only diagnostic. This does not pair devices, start inquiry, or change audio.
class BluetoothProbe {
    [StructLayout(LayoutKind.Sequential)] struct Search {
        public int Size;
        [MarshalAs(UnmanagedType.Bool)] public bool Authenticated;
        [MarshalAs(UnmanagedType.Bool)] public bool Remembered;
        [MarshalAs(UnmanagedType.Bool)] public bool Unknown;
        [MarshalAs(UnmanagedType.Bool)] public bool Connected;
        [MarshalAs(UnmanagedType.Bool)] public bool Inquiry;
        public byte Timeout; public IntPtr Radio;
    }
    [StructLayout(LayoutKind.Sequential)] struct SystemTime {public ushort Year,Month,WeekDay,Day,Hour,Minute,Second,Milliseconds;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Device {
        public int Size;public ulong Address;public uint Class;
        [MarshalAs(UnmanagedType.Bool)] public bool Connected;
        [MarshalAs(UnmanagedType.Bool)] public bool Remembered;
        [MarshalAs(UnmanagedType.Bool)] public bool Authenticated;
        public SystemTime LastSeen,LastUsed;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)] public string Name;
    }
    [StructLayout(LayoutKind.Sequential)] struct DeviceInfo {public int Size;public Guid Class;public uint Instance;public IntPtr Reserved;}
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey {public Guid Format;public uint Id;}
    [DllImport("BluetoothAPIs.dll",SetLastError=true)] static extern IntPtr BluetoothFindFirstDevice(ref Search search,ref Device device);
    [DllImport("BluetoothAPIs.dll",SetLastError=true)] static extern bool BluetoothFindNextDevice(IntPtr handle,ref Device device);
    [DllImport("BluetoothAPIs.dll")] static extern bool BluetoothFindDeviceClose(IntPtr handle);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr SetupDiGetClassDevs(IntPtr guid,IntPtr enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint index,ref DeviceInfo info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr set,ref DeviceInfo info,StringBuilder text,int size,out int needed);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref DeviceInfo info,uint property,out uint type,byte[] data,int size,out int needed);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceProperty(IntPtr set,ref DeviceInfo info,ref PropertyKey key,out uint type,byte[] data,int size,out int needed,uint flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    static bool IsTarget(string name) {return name!=null&&(name.IndexOf("ZG2",StringComparison.OrdinalIgnoreCase)>=0||name.Contains("玄武"));}
    static void Main() {
        var connections=new List<object>();var properties=new List<object>();
        var search=new Search {Size=Marshal.SizeOf(typeof(Search)),Authenticated=true,Remembered=true,Unknown=false,Connected=true,Inquiry=false};
        var device=new Device {Size=Marshal.SizeOf(typeof(Device))};
        IntPtr find=BluetoothFindFirstDevice(ref search,ref device);int error=find==IntPtr.Zero?Marshal.GetLastWin32Error():0;
        if(find!=IntPtr.Zero)try {do {
            if(IsTarget(device.Name))connections.Add(new {Name=device.Name,Address=device.Address.ToString("X12"),Connected=device.Connected,Remembered=device.Remembered});
            device.Size=Marshal.SizeOf(typeof(Device));
        }while(BluetoothFindNextDevice(find,ref device));}finally{BluetoothFindDeviceClose(find);}
        var battery=new PropertyKey {Format=new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),Id=2};
        IntPtr set=SetupDiGetClassDevs(IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,4);
        if(set!=new IntPtr(-1))try {for(uint index=0;;index++) {
            var info=new DeviceInfo {Size=Marshal.SizeOf(typeof(DeviceInfo))};if(!SetupDiEnumDeviceInfo(set,index,ref info))break;
            var id=new StringBuilder(1024);int needed;if(!SetupDiGetDeviceInstanceId(set,ref info,id,id.Capacity,out needed)||!id.ToString().StartsWith("BTH",StringComparison.OrdinalIgnoreCase))continue;
            var bytes=new byte[1024];uint type;
            if(!SetupDiGetDeviceRegistryProperty(set,ref info,12,out type,bytes,bytes.Length,out needed)&&!SetupDiGetDeviceRegistryProperty(set,ref info,0,out type,bytes,bytes.Length,out needed))continue;
            string name=Encoding.Unicode.GetString(bytes).Split('\0')[0];if(!IsTarget(name))continue;
            Array.Clear(bytes,0,bytes.Length);
            if(SetupDiGetDeviceProperty(set,ref info,ref battery,out type,bytes,bytes.Length,out needed,0)) {
                int? value=type==3&&needed>=1?(int?)bytes[0]:type==7&&needed>=4?(int?)BitConverter.ToUInt32(bytes,0):null;
                properties.Add(new {Name=name,InstanceId=id.ToString(),CachedBattery=value,Valid=value>=0&&value<=100});
            }
        }}finally{SetupDiDestroyDeviceInfoList(set);}
        Console.WriteLine(new JavaScriptSerializer().Serialize(new {Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),BluetoothEnumerationError=error,Connections=connections,CachedBatteryProperties=properties}));
    }
}
