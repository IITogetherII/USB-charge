using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PeripheralBattery {
public sealed class BatteryReading {
    public string Key, Name, Kind, Status, Detail;
    public int? Percent;
    public bool Charging, Fresh, ReceiverPresent;
    public DateTime? Updated;
    public string ValueText { get { return Percent.HasValue ? Percent.Value+"%" : "—"; } }
}
public static class BatteryProtocol {
    public static byte[] MouseQuery() { var b=new byte[17];b[0]=8;b[1]=4;b[16]=0x49;return b; }
    public static byte[] KeyboardQuery() { var b=new byte[33];b[1]=0xaa;b[2]=0x10;b[3]=0x18;return b; }
    public static bool ParseMouse(byte[] b,out int level,out bool charging) {
        level=0;charging=false;
        if(b==null||b.Length!=17||b[0]!=8||b[1]!=4||b[6]>100)return false;
        int sum=0;foreach(byte x in b)sum+=x;
        if((sum&255)!=0x55)return false;
        // 00 00 00 00 with no voltage is a receiver placeholder, not a valid 0%.
        int voltage=(b[8]<<8)|b[9];if(voltage<2500||voltage>5500)return false;
        level=b[6];charging=b[7]!=0;return true;
    }
    public static bool ParseKeyboard(byte[] b,out int level,out bool charging) {
        level=0;charging=false;
        if(b==null||b.Length!=33||b[0]!=0||b[1]!=0x55||b[2]!=0x10||b[3]!=0x18||b[4]!=0||b[5]!=0)return false;
        // Huafenda info payload starts at wire byte 8 (Windows prepends report 0).
        // Only accept the attached X87 family: VID 0C45, PID 8006 or 80BB.
        int vid=b[13]|(b[14]<<8),pid=b[15]|(b[16]<<8);
        if(vid!=0x0c45||(pid!=0x8006&&pid!=0x80bb)||b[25]>2||b[26]>100||b[27]>2)return false;
        level=b[26];charging=b[27]!=0;return true;
    }
}
public sealed class BatteryMonitor {
    readonly Dictionary<string,BatteryReading> previous=new Dictionary<string,BatteryReading>();
    public List<string> Diagnostics=new List<string>();
    public List<BatteryReading> Poll() {
        Diagnostics=new List<string>();
        List<HidInfo> devices;
        try { devices=HidNative.Enumerate(); }
        catch(Exception e) { Diagnostics.Add(e.ToString());return new List<BatteryReading> { Failed("mouse","雷神 ML6 Pro","鼠标",null,e.Message),Failed("keyboard","前行者 X87","键盘",null,e.Message) }; }
        foreach(var d in devices.Where(d=>d.Vid==0x3554||d.Vid==0x0c45))Diagnostics.Add(d+"\r\n  "+d.Path);
        var result=new List<BatteryReading>();
        var mouse=devices.FirstOrDefault(d=>d.Vid==0x3554&&(d.Pid==0xf5d5||d.Pid==0xf511||d.Pid==0xf54d||d.Pid==0xf55e||d.Pid==0xf54f)&&d.UsagePage==0xff02&&d.Usage==2&&d.InputLength==17&&d.OutputLength==17);
        result.Add(Query("mouse","雷神 ML6 Pro","鼠标",mouse));
        var keyboard=devices.FirstOrDefault(d=>d.Vid==0x0c45&&(d.Pid==0xfefe||d.Pid==0x8006||d.Pid==0x80bb)&&d.UsagePage==0xff60&&d.Usage==0x61&&d.InputLength==33&&d.OutputLength==33);
        result.Add(Query("keyboard","前行者 X87","键盘",keyboard));
        return result;
    }
    BatteryReading Query(string key,string name,string kind,HidInfo device) {
        if(device==null)return Failed(key,name,kind,null,null);
        try { using(var h=HidNative.Open(device.Path,true)) {
            if(h.IsInvalid)throw new System.ComponentModel.Win32Exception();
            // Only status queries are sent; no configuration or pairing commands.
            for(int attempt=0;attempt<2;attempt++) {
                HidNative.Write(h,key=="mouse"?BatteryProtocol.MouseQuery():BatteryProtocol.KeyboardQuery(),400);
                DateTime deadline=DateTime.UtcNow.AddMilliseconds(key=="mouse"?500:800);
                while(DateTime.UtcNow<deadline) {
                    byte[] b=HidNative.Read(h,device.InputLength,200);if(b.Length==0)continue;
                    Diagnostics.Add(key+" RX "+BitConverter.ToString(b));
                    int level;bool charge;bool valid=key=="mouse"?BatteryProtocol.ParseMouse(b,out level,out charge):BatteryProtocol.ParseKeyboard(b,out level,out charge);
                    if(!valid)continue;
                    var reading=new BatteryReading { Key=key,Name=name,Kind=kind,Percent=level,Charging=charge,Fresh=true,ReceiverPresent=true,Updated=DateTime.Now,Status=charge?"正在充电":"电池供电",Detail="通过 USB 接收器读取" };
                    previous[key]=reading;return reading;
                }
                Thread.Sleep(50);
            }
        } return Failed(key,name,kind,device,null); }
        catch(Exception e) { Diagnostics.Add(key+" "+e.Message);return Failed(key,name,kind,device,e.Message); }
    }
    BatteryReading Failed(string key,string name,string kind,HidInfo device,string error) {
        BatteryReading old;previous.TryGetValue(key,out old);
        return new BatteryReading { Key=key,Name=name,Kind=kind,ReceiverPresent=device!=null,Fresh=false,
            Percent=old==null?null:old.Percent,Updated=old==null?null:old.Updated,
            Status=error!=null?"读取失败":device==null?"未检测到接收器":"休眠 / 暂无响应",
            Detail=error!=null?"可从右键菜单导出诊断":device==null?"请检查 USB 接收器":"唤醒设备后将自动重试" };
    }
}
}
