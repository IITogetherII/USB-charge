using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PeripheralBattery {
static class Program {
    [STAThread] static void Main(string[] args) {
        if(args.Contains("--diagnose")) { Diagnose();return; }
        bool created;
        using(var mutex=new Mutex(true,"Local\\PeripheralBatteryTray-USBCharge-v1",out created)) {
            if(!created) { MessageBox.Show("外设电量已经在系统托盘中运行。\n可在右下角的隐藏图标区域找到电池图标。","外设电量");return; }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var app=new TrayApp(args.Contains("--preview")))Application.Run(app);
        }
    }
    static void Diagnose() {
        var monitor=new BatteryMonitor();var readings=monitor.Poll();
        string report=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\r\n"+String.Join("\r\n",readings.Select(x=>x.Name+" "+x.ValueText+" "+x.Status))+"\r\n\r\n"+String.Join("\r\n",monitor.Diagnostics);
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"diagnostics.txt"),report,Encoding.UTF8);
    }
}
public sealed class AppSettings {
    public int RefreshSeconds=15;
    public bool LowBatteryAlerts=true;
    public int LowBatteryPercent=20;
    public bool SidebarVisible=true;
    public int? SidebarX;
    public int? SidebarY;
    public SidebarEdge SidebarDockEdge=SidebarEdge.None;
    public bool SidebarTopAligned;
    public bool SidebarTopBottomDocking=true;
}
sealed class TrayApp:ApplicationContext {
    readonly NotifyIcon tray;
    readonly Flyout flyout;
    readonly Sidebar sidebar;
    readonly System.Windows.Forms.Timer timer,trayPanelTimer;
    readonly BatteryMonitor monitor=new BatteryMonitor();
    readonly Dictionary<string,DateTime> lastAlert=new Dictionary<string,DateTime>();
    readonly string folder;
    readonly Control dispatcher=new Control();
    readonly Icon trayIcon;
    AppSettings settings;
    bool busy,disposed,preview;
    IntPtr trayPanel=IntPtr.Zero;
    Point hoverAnchor;
    List<BatteryReading> readings=new List<BatteryReading>();
    public TrayApp(bool previewMode,string settingsFolder=null) {
        preview=previewMode;
        folder=settingsFolder??AppDomain.CurrentDomain.BaseDirectory;
        settings=LoadSettings();IntPtr unused=dispatcher.Handle;
        flyout=new Flyout(previewMode);flyout.RefreshRequested+=delegate { Refresh(); };
        sidebar=new Sidebar(previewMode);
        sidebar.RestorePlacement(settings);
        if(!settings.SidebarTopAligned) {sidebar.StorePlacement(settings);SaveSettings();}
        sidebar.PositionCommitted+=delegate {RememberSidebarPosition();};
        sidebar.RefreshRequested+=delegate {Refresh();};
        sidebar.HideRequested+=delegate {SetSidebarVisible(false);};
        trayPanelTimer=new System.Windows.Forms.Timer {Interval=100};
        trayPanelTimer.Tick+=delegate {
            if(trayPanel!=IntPtr.Zero&&!PanelVisible(trayPanel))flyout.Hide();
        };
        flyout.VisibleChanged+=delegate {
            if(!flyout.Visible) {trayPanelTimer.Stop();trayPanel=IntPtr.Zero;}
        };
        trayIcon=MakeIcon();
        tray=new NotifyIcon { Icon=trayIcon,Text="",Visible=true };
        tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Left) {
                if(flyout.Visible)flyout.Hide();
                else {hoverAnchor=Cursor.Position;ShowFlyout();Refresh();}
            } else if(e.Button==MouseButtons.Right)flyout.Hide();
        };
        flyout.Deactivate+=delegate {if(!preview&&!IconBounds().Contains(Cursor.Position))flyout.Hide();};
        tray.ContextMenuStrip=MakeMenu();
        timer=new System.Windows.Forms.Timer { Interval=settings.RefreshSeconds*1000 };timer.Tick+=delegate {Refresh();};timer.Start();
        SystemEvents.PowerModeChanged+=PowerChanged;
        SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        if(settings.SidebarVisible)sidebar.Show();
        Refresh();
        if(preview) { hoverAnchor=new Point(Screen.PrimaryScreen.WorkingArea.Right-300,Screen.PrimaryScreen.WorkingArea.Bottom);ShowFlyout(); }
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e) { if(e.Mode==PowerModes.Resume&&!disposed)try{dispatcher.BeginInvoke(new Action(Refresh));}catch(InvalidOperationException){} }
    void DisplayChanged(object sender,EventArgs e) {
        if(disposed)return;
        try {dispatcher.BeginInvoke(new Action(delegate {
            if(disposed)return;
            sidebar.ConstrainToScreens();
            RememberSidebarPosition();
        }));}catch(InvalidOperationException){}
    }
    void RememberSidebarPosition() {
        sidebar.StorePlacement(settings);SaveSettings();
    }
    void SetSidebarVisible(bool visible) {
        settings.SidebarVisible=visible;
        if(visible) {
            sidebar.ConstrainToScreens();
            sidebar.SetReadings(readings);sidebar.Show();
        }else {sidebar.CollapseToTab();sidebar.Hide();}
        RememberSidebarPosition();
    }
    AppSettings LoadSettings() {
        try { var s=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(Path.Combine(folder,"settings.json")));if(s==null)return new AppSettings();if(!new[]{10,15,30,60}.Contains(s.RefreshSeconds))s.RefreshSeconds=15;if(s.LowBatteryPercent<1||s.LowBatteryPercent>50)s.LowBatteryPercent=20;return s; }
        catch {return new AppSettings();}
    }
    void SaveSettings() {try {File.WriteAllText(Path.Combine(folder,"settings.json"),new JavaScriptSerializer().Serialize(settings),Encoding.UTF8);}catch(Exception e){MessageBox.Show("设置保存失败："+e.Message,"外设电量");} }
    ContextMenuStrip MakeMenu() {
        var menu=new ContextMenuStrip();menu.Font=new Font("Microsoft YaHei UI",9);
        menu.Items.Add("外设电量",null,delegate { hoverAnchor=Cursor.Position;ShowFlyout(); });
        menu.Items.Add("立即刷新",null,delegate {Refresh();});menu.Items.Add(new ToolStripSeparator());
        var showSidebar=new ToolStripMenuItem("显示侧边栏"){Checked=settings.SidebarVisible};
        showSidebar.Click+=delegate {SetSidebarVisible(!settings.SidebarVisible);};
        menu.Opening+=delegate {showSidebar.Checked=settings.SidebarVisible;};
        menu.Items.Add(showSidebar);
        menu.Items.Add("重置侧边栏位置",null,delegate {
            sidebar.ResetPlacement();SetSidebarVisible(true);
        });
        var topBottomDocking=new ToolStripMenuItem("上下边界贴边"){Checked=settings.SidebarTopBottomDocking,CheckOnClick=true};
        topBottomDocking.CheckedChanged+=delegate {sidebar.SetTopBottomDocking(topBottomDocking.Checked);};
        menu.Items.Add(topBottomDocking);
        menu.Items.Add(new ToolStripSeparator());
        var interval=new ToolStripMenuItem("刷新间隔");
        foreach(int seconds in new[]{10,15,30,60}) {
            int value=seconds;var item=new ToolStripMenuItem(seconds+" 秒"){Checked=settings.RefreshSeconds==seconds};
            item.Click+=delegate {settings.RefreshSeconds=value;timer.Interval=value*1000;foreach(ToolStripMenuItem entry in interval.DropDownItems)entry.Checked=entry==item;SaveSettings();};interval.DropDownItems.Add(item);
        }
        menu.Items.Add(interval);
        var alerts=new ToolStripMenuItem("电量 ≤"+settings.LowBatteryPercent+"% 时提醒"){Checked=settings.LowBatteryAlerts,CheckOnClick=true};
        alerts.CheckedChanged+=delegate {settings.LowBatteryAlerts=alerts.Checked;SaveSettings();};menu.Items.Add(alerts);
        var startup=new ToolStripMenuItem("开机自启动"){Checked=IsStartup()};
        startup.Click+=delegate {try {using(var key=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) {if(startup.Checked)key.DeleteValue("PeripheralBatteryTray",false);else key.SetValue("PeripheralBatteryTray","\""+Application.ExecutablePath+"\"");}startup.Checked=!startup.Checked;}catch(Exception e){MessageBox.Show("设置开机启动失败："+e.Message,"外设电量");}};
        menu.Items.Add(startup);
        menu.Items.Add("关闭",null,delegate {ExitThread();});return menu;
    }
    bool IsStartup() {try {using(var key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))return key!=null&&String.Equals(key.GetValue("PeripheralBatteryTray") as string,"\""+Application.ExecutablePath+"\"",StringComparison.OrdinalIgnoreCase);}catch{return false;} }
    void ShowFlyout() {
        // Tie the popup to the particular overflow panel containing this icon.
        // A click on a taskbar-pinned icon must remain independent of that panel.
        trayPanel=preview?IntPtr.Zero:FindTrayPanel();
        flyout.OpenWithoutActivation=trayPanel!=IntPtr.Zero;
        flyout.SetReadings(readings);
        var area=Screen.FromPoint(hoverAnchor).WorkingArea;
        int x=Math.Max(area.Left+8,Math.Min(hoverAnchor.X-flyout.Width+24,area.Right-flyout.Width-8));
        int y=Math.Max(area.Top+8,Math.Min(hoverAnchor.Y-flyout.Height-18,area.Bottom-flyout.Height-8));
        flyout.Location=new Point(x,y);flyout.Show();
        // Taking focus would itself dismiss Windows' overflow panel.
        if(!flyout.OpenWithoutActivation)flyout.Activate();
        if(trayPanel!=IntPtr.Zero)trayPanelTimer.Start();
    }
    async void Refresh() {
        if(busy||disposed)return;
        busy=true;
        try {
            var result=await Task.Run(()=>monitor.Poll());if(disposed)return;
            readings=result;
            foreach(var r in result) {
                if(r.Fresh&&r.Percent.HasValue&&r.Percent.Value>settings.LowBatteryPercent)lastAlert.Remove(r.Key);
                DateTime alert;
                if(settings.LowBatteryAlerts&&r.Fresh&&!r.Charging&&r.Percent.HasValue&&r.Percent.Value<=settings.LowBatteryPercent&&(!lastAlert.TryGetValue(r.Key,out alert)||(DateTime.UtcNow-alert).TotalMinutes>=60)) {
                    tray.ShowBalloonTip(8000,"外设电量不足",r.Name+" 剩余 "+r.Percent.Value+"%，请及时充电。",ToolTipIcon.Warning);lastAlert[r.Key]=DateTime.UtcNow;
                }
            }
        } catch(Exception e) {try{File.WriteAllText(Path.Combine(folder,"last-error.txt"),e.ToString());}catch{}}
        finally {busy=false;if(!disposed){flyout.SetReadings(readings);sidebar.SetReadings(readings);}}
    }
    static Icon MakeIcon() {
        using(var bitmap=new Bitmap(32,32))using(var g=Graphics.FromImage(bitmap)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.Transparent);
            using(var blue=new SolidBrush(Color.FromArgb(76,151,255)))g.FillEllipse(blue,0,0,32,32);
            using(var pen=new Pen(Color.White,2.1f))g.DrawRectangle(pen,7,10,17,12);
            g.FillRectangle(Brushes.White,25,14,2,4);g.FillRectangle(Brushes.White,10,13,10,6);
            IntPtr h=bitmap.GetHicon();try {return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
        }
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [StructLayout(LayoutKind.Sequential)] struct NotifyIdentifier {public uint Size;public IntPtr Window;public uint Id;public Guid Guid;}
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NotifyIdentifier identifier,out NativeRect rect);
    IntPtr FindTrayPanel() {
        Rectangle icon=IconBounds();Point center=new Point(icon.Left+icon.Width/2,icon.Top+icon.Height/2);
        foreach(string name in new[]{"TopLevelWindowForOverflowXamlIsland","NotifyIconOverflowWindow"}) {
            IntPtr window=IntPtr.Zero;
            while((window=FindWindowEx(IntPtr.Zero,window,name,null))!=IntPtr.Zero) {
                NativeRect rect;
                if(PanelVisible(window)&&GetWindowRect(window,out rect)) {
                    Rectangle bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
                    if(bounds.Contains(center)||bounds.Contains(hoverAnchor))return window;
                }
            }
        }
        return IntPtr.Zero;
    }
    static bool PanelVisible(IntPtr window) {
        if(!IsWindowVisible(window))return false;
        int cloaked;return DwmGetWindowAttribute(window,14,out cloaked,sizeof(int))!=0||cloaked==0;
    }
    Rectangle IconBounds() {
        try {
            var type=typeof(NotifyIcon);var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var native=type.GetField("window",flags).GetValue(tray) as NativeWindow;
            var id=new NotifyIdentifier {Size=(uint)Marshal.SizeOf(typeof(NotifyIdentifier)),Window=native.Handle,Id=Convert.ToUInt32(type.GetField("id",flags).GetValue(tray))};
            NativeRect rect;if(Shell_NotifyIconGetRect(ref id,out rect)==0) {var bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);bounds.Inflate(3,3);return bounds;}
        }catch{}
        return new Rectangle(hoverAnchor.X-16,hoverAnchor.Y-16,32,32);
    }
    protected override void ExitThreadCore() {
        RememberSidebarPosition();
        disposed=true;SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.DisplaySettingsChanged-=DisplayChanged;
        timer.Stop();trayPanelTimer.Stop();flyout.Hide();sidebar.Hide();tray.Visible=false;
        base.ExitThreadCore();
    }
    protected override void Dispose(bool disposing) {if(disposing){disposed=true;SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.DisplaySettingsChanged-=DisplayChanged;timer.Dispose();trayPanelTimer.Dispose();tray.Dispose();trayIcon.Dispose();flyout.Dispose();sidebar.Dispose();dispatcher.Dispose();}base.Dispose(disposing);}
}
sealed class Flyout:Form {
    List<BatteryReading> readings=new List<BatteryReading>();float scale=1;readonly bool preview;
    public bool OpenWithoutActivation {get;set;}
    public event EventHandler RefreshRequested;
    public Flyout(bool previewMode) {
        preview=previewMode;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=preview;TopMost=true;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(21,25,34);Font=new Font("Microsoft YaHei UI",9);Text="外设电量";
        using(var g=CreateGraphics())scale=g.DpiX/96f;
        ClientSize=new Size((int)(440*scale),(int)(270*scale));
        MouseClick+=delegate(object sender,MouseEventArgs e) {if(e.Y/scale>=230&&e.X/scale>=330&&RefreshRequested!=null)RefreshRequested(this,EventArgs.Empty);};
        MouseMove+=delegate(object sender,MouseEventArgs e) {Cursor=e.Y/scale>=230&&e.X/scale>=330?Cursors.Hand:Cursors.Default;};
    }
    protected override CreateParams CreateParams {get{var p=base.CreateParams;if(!preview)p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
    protected override bool ShowWithoutActivation {get{return OpenWithoutActivation;}}
    protected override void WndProc(ref Message message) {
        // Refresh remains clickable without stealing focus from the tray panel.
        if(OpenWithoutActivation&&message.Msg==0x21) {message.Result=new IntPtr(3);return;}
        base.WndProc(ref message);
    }
    public void SetReadings(List<BatteryReading> data) {readings=data;Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        TextAt(g,"外设电量",22,17,20,Color.White,true);
        TextAt(g,"2.4G 接收器",23,49,11,Color.FromArgb(140,154,176),false);
        if(readings.Count==0) {TextAt(g,"正在向接收器查询电量…",24,130,14,Color.LightGray,false);}
        for(int i=0;i<readings.Count;i++)DrawReading(g,readings[i],78+i*72);
        using(var line=new Pen(Color.FromArgb(49,58,73)))g.DrawLine(line,22,229,418,229);
        TextAt(g,"立即刷新",352,242,11,Color.FromArgb(106,174,255),true);
        using(var border=new Pen(Color.FromArgb(61,73,94)))g.DrawRectangle(border,0,0,439,269);
    }
    void DrawReading(Graphics g,BatteryReading r,int y) {
        using(var brush=new SolidBrush(Color.FromArgb(31,37,49)))g.FillRectangle(brush,16,y,408,62);
        Color accent=r.Fresh?(r.Percent<=20?Color.FromArgb(255,177,92):Color.FromArgb(98,194,173)):Color.FromArgb(136,151,174);
        TextAt(g,r.Kind,28,y+11,10,Color.FromArgb(147,164,188),false);
        TextAt(g,r.Name,66,y+8,13,Color.FromArgb(236,241,249),true);
        TextAt(g,r.ValueText,340,y+7,21,r.Percent.HasValue?accent:Color.FromArgb(136,151,174),true);
        // Show exceptional states without the normal power-source or timestamp line.
        if(!r.Fresh||r.Charging) {
            string status=!r.Fresh&&r.Percent.HasValue?"上次读数 · "+r.Status:r.Status;
            TextAt(g,status,29,y+30,10,Color.FromArgb(160,175,196),false);
        }
        if(r.Percent.HasValue) {
            using(var brush=new SolidBrush(Color.FromArgb(54,64,81)))g.FillRectangle(brush,29,y+47,380,4);
            using(var brush=new SolidBrush(accent))g.FillRectangle(brush,29,y+47,380*r.Percent.Value/100f,4);
        }
    }
    static void TextAt(Graphics g,string text,float x,float y,float size,Color color,bool bold) {
        using(var font=new Font("Microsoft YaHei UI",size, bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,x,y);
    }
}
}
