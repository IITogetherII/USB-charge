using System;
using PeripheralBattery;
class ProtocolTests {
    static byte[] Bytes(string s) {return Array.ConvertAll(s.Split('-'),x=>Convert.ToByte(x,16));}
    static void Check(bool value,string message) {if(!value)throw new Exception(message);}
    static void Main() {
        int p;bool c;
        var mouse=Bytes("08-04-00-00-00-02-1E-00-0E-6B-00-00-00-00-00-00-B0");
        Check(BatteryProtocol.ParseMouse(mouse,out p,out c)&&p==30&&!c,"实机鼠标帧");
        mouse[16]++;Check(!BatteryProtocol.ParseMouse(mouse,out p,out c),"拒绝错误校验和");
        mouse[1]=10;Check(!BatteryProtocol.ParseMouse(mouse,out p,out c),"拒绝无关事件");
        var keyboard=Bytes("00-55-10-18-00-00-00-00-00-40-00-00-0C-45-0C-06-80-19-01-FF-FF-02-00-05-00-02-2C-00-00-00-00-00-00");
        Check(BatteryProtocol.ParseKeyboard(keyboard,out p,out c)&&p==44&&!c,"实机键盘帧");
        keyboard[27]=2;Check(BatteryProtocol.ParseKeyboard(keyboard,out p,out c)&&c,"键盘充电标志");
        keyboard[26]=255;Check(!BatteryProtocol.ParseKeyboard(keyboard,out p,out c),"拒绝未知电量");
        keyboard[26]=0;Check(BatteryProtocol.ParseKeyboard(keyboard,out p,out c)&&p==0,"保留合法零电量");
        keyboard[15]=7;Check(!BatteryProtocol.ParseKeyboard(keyboard,out p,out c),"拒绝同接收器其他型号");
        Check(!BatteryProtocol.ParseKeyboard(new byte[0],out p,out c),"拒绝空回复");
        Check(!BatteryProtocol.ParseMouse(null,out p,out c),"拒绝缺失回复");
        Console.WriteLine("10 protocol checks passed.");
    }
}
