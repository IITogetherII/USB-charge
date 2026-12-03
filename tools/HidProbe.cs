using System;
using PeripheralBattery;
class Probe {
    static void Main(string[] args) {
        foreach(var d in HidNative.Enumerate()) {
            if(d.Vid!=0x3554 && d.Vid!=0x0c45 && d.Vid!=0x3654)continue;
            Console.WriteLine(d);Console.WriteLine(d.Path);
            if(args.Length>0 && args[0]=="mouse" && d.Vid==0x3554 && d.UsagePage==0xff02 && d.Usage==2) {
                using(var h=HidNative.Open(d.Path,true)) {
                    byte[] request=new byte[d.OutputLength];request[0]=8;request[1]=4;request[16]=0x49;
                    HidNative.Write(h,request,500);
                    for(int i=0;i<4;i++)Console.WriteLine("reply "+BitConverter.ToString(HidNative.Read(h,d.InputLength,300)));
                }
            }
            if(args.Length>0 && args[0]=="keyboard" && d.Vid==0x0c45 && d.UsagePage==0xff60) {
                using(var h=HidNative.Open(d.Path,true)) {
                    for(int attempt=0;attempt<3;attempt++) {
                        byte[] request=new byte[d.OutputLength];request[1]=0xaa;request[2]=0x10;request[3]=0x18;
                        HidNative.Write(h,request,500);
                        for(int i=0;i<3;i++)Console.WriteLine("reply "+BitConverter.ToString(HidNative.Read(h,d.InputLength,400)));
                    }
                }
            }
        }
    }
}
