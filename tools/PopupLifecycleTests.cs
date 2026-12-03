using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using PeripheralBattery;

// Native-window integration checks run against windows owned by this test process.
class PopupLifecycleTests {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Check(bool condition,string message) {if(!condition)throw new Exception(message);}
    static void Pump(int milliseconds) {
        var watch=Stopwatch.StartNew();
        while(watch.ElapsedMilliseconds<milliseconds) {Application.DoEvents();Thread.Sleep(10);}
    }
    static void Attach(TrayApp app,Form host,Flyout popup,System.Windows.Forms.Timer timer) {
        typeof(TrayApp).GetField("trayPanel",Private).SetValue(app,host.Handle);
        popup.OpenWithoutActivation=true;popup.Show();timer.Start();
    }
    [STAThread] static int Main() {
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        try {
            using(var app=new TrayApp(true)) {
                var popup=(Flyout)typeof(TrayApp).GetField("flyout",Private).GetValue(app);
                var timer=(System.Windows.Forms.Timer)typeof(TrayApp).GetField("trayPanelTimer",Private).GetValue(app);
                using(var host=new Form()) {
                    host.Show();Attach(app,host,popup,timer);Pump(200);
                    Check(popup.Visible,"Panel visible must keep popup visible");
                    host.Hide();Pump(250);
                    Check(!popup.Visible,"Hiding panel must close popup");
                    Check(!timer.Enabled,"Hidden popup must stop watching");
                    Check((IntPtr)typeof(TrayApp).GetField("trayPanel",Private).GetValue(app)==IntPtr.Zero,"Hidden popup must clear old panel handle");
                    host.Show();Attach(app,host,popup,timer);host.Dispose();Pump(250);
                    Check(!popup.Visible,"Destroyed panel must close popup");
                }
                popup.OpenWithoutActivation=false;popup.Show();Pump(150);
                Check(popup.Visible&&!timer.Enabled,"Independent taskbar popup must not follow an unrelated panel");
                popup.Hide();
            }
            Console.WriteLine("6 popup lifecycle checks passed.");return 0;
        }catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
}
