using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery {
sealed class TaskbarBatteryDisplay:Form {
    const int ItemWidth=76,ItemGap=7,LogicalHeight=40;
    const int WS_EX_TRANSPARENT=0x20,WS_EX_TOOLWINDOW=0x80,WS_EX_LAYERED=0x80000,WS_EX_NOACTIVATE=0x08000000;
    const int WM_MOUSEACTIVATE=0x21,MA_NOACTIVATE=3,ULW_ALPHA=2,AC_SRC_OVER=0,AC_SRC_ALPHA=1;
    readonly bool preview;
    readonly System.Windows.Forms.Timer layoutTimer=new System.Windows.Forms.Timer {Interval=1000};
    List<BatteryReading> readings=new List<BatteryReading>();
    bool enabled,positioned;
    float scale=1;

    public TaskbarBatteryDisplay(bool previewMode) {
        preview=previewMode;Text="外设电量";AccessibleName=Text;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=previewMode;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        layoutTimer.Tick+=delegate {RefreshPosition();};layoutTimer.Start();
    }
    protected override CreateParams CreateParams {get {
        var p=base.CreateParams;p.ExStyle|=WS_EX_LAYERED|WS_EX_NOACTIVATE|WS_EX_TRANSPARENT;
        if(!preview)p.ExStyle|=WS_EX_TOOLWINDOW;
        return p;
    }}
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void WndProc(ref Message message) {
        if(message.Msg==WM_MOUSEACTIVATE){message.Result=new IntPtr(MA_NOACTIVATE);return;}
        base.WndProc(ref message);
    }
    public void SetEnabled(bool value) {
        enabled=value;
        if(!enabled){layoutTimer.Stop();if(Visible)Hide();return;}
        layoutTimer.Start();RefreshPosition();
    }
    public void SetReadings(List<BatteryReading> data) {readings=data??new List<BatteryReading>();if(Visible)RenderLayeredSurface();}
    public void RefreshPosition() {
        if(IsDisposed||!enabled)return;
        Rectangle bounds;
        if(!TaskbarPlacement.TryGet(out bounds,out scale)) {if(Visible)Hide();positioned=false;return;}
        if(!positioned||Bounds!=bounds){Bounds=bounds;positioned=true;}
        if(!Visible)Show();
        if(Visible)RenderLayeredSurface();
    }
    protected override void OnShown(EventArgs e) {base.OnShown(e);RenderLayeredSurface();}
    protected override void Dispose(bool disposing) {if(disposing)layoutTimer.Dispose();base.Dispose(disposing);}

    void RenderLayeredSurface() {
        if(!IsHandleCreated||Width<=0||Height<=0)return;
        using(var bitmap=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(bitmap)) {
                g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                for(int i=0;i<readings.Count;i++)DrawDevice(g,readings[i],i);
            }
            PushBitmap(bitmap);
        }
    }
    void DrawDevice(Graphics g,BatteryReading reading,int index) {
        float s=scale,x=(ItemGap+index*(ItemWidth+ItemGap))*s;
        float centerY=Height/2f;
        DrawDeviceIcon(g,reading.Key,x+3*s,centerY,s);
        bool hasValue=reading.Percent.HasValue;
        string value=hasValue?reading.ValueText:"—";
        bool current=reading.Fresh&&hasValue;
        Color ink=!current?Color.FromArgb(112,119,130):reading.Percent.Value<20?Color.FromArgb(210,47,57):Color.FromArgb(48,55,66);
        using(var font=new Font("Segoe UI",14*s,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(ink)) {
            float textX=x+24*s,textY=3*s;
            g.DrawString(value,font,brush,textX,textY,StringFormat.GenericTypographic);
            if(reading.Fresh&&reading.Charging) {
                var measured=g.MeasureString(value,font,PointF.Empty,StringFormat.GenericTypographic);
                DrawChargingBolt(g,textX+measured.Width+1.5f*s,textY+1.5f*s,11*s,14*s);
            }
        }
        using(var font=new Font("Segoe UI",7.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(current?Color.FromArgb(100,108,119):Color.FromArgb(142,148,157)))
            g.DrawString(DeviceLabel(reading),font,brush,new PointF(x+24*s,23*s),StringFormat.GenericTypographic);
    }
    static string DeviceLabel(BatteryReading reading) {
        if(String.Equals(reading.Key,"mouse",StringComparison.OrdinalIgnoreCase))return "ML6";
        if(String.Equals(reading.Key,"keyboard",StringComparison.OrdinalIgnoreCase))return "X87";
        return reading.Name??reading.Key;
    }
    void DrawDeviceIcon(Graphics g,string key,float x,float centerY,float s) {
        Color color=Color.FromArgb(58,67,79);
        using(var pen=new Pen(color,1.35f*s)) {
            pen.LineJoin=LineJoin.Round;
            if(String.Equals(key,"mouse",StringComparison.OrdinalIgnoreCase)) {
                var mouse=new RectangleF(x+2*s,centerY-10*s,12*s,21*s);
                g.DrawRoundedRectangle(pen,mouse,6*s);
                g.DrawLine(pen,x+8*s,centerY-7*s,x+8*s,centerY-2*s);
            }else {
                var keyboard=new RectangleF(x,centerY-7*s,20*s,14*s);g.DrawRoundedRectangle(pen,keyboard,2*s);
                using(var keyBrush=new SolidBrush(color)) {
                    for(int row=0;row<2;row++)foreach(int keyX in new[]{4,8,12,16})
                        g.FillRectangle(keyBrush,x+(keyX-1)*s,centerY+(-4+row*6.5f)*s,2*s,1.5f*s);
                }
                g.DrawRoundedRectangle(pen,new RectangleF(x+6*s,centerY+2.5f*s,8*s,1.2f*s),.6f*s);
            }
        }
    }
    static void DrawChargingBolt(Graphics g,float x,float y,float width,float height) {
        var points=new[]{new PointF(x+width*.62f,y),new PointF(x+width*.08f,y+height*.57f),
            new PointF(x+width*.43f,y+height*.57f),new PointF(x+width*.30f,y+height),
            new PointF(x+width*.95f,y+height*.37f),new PointF(x+width*.59f,y+height*.37f)};
        using(var pen=new Pen(Color.FromArgb(55,158,213),1.25f*(height/14f))) {
            pen.LineJoin=LineJoin.Round;g.DrawPolygon(pen,points);
        }
    }
    void PushBitmap(Bitmap bitmap) {
        var info=new BitmapInfo {Header=new BitmapInfoHeader {Size=(uint)Marshal.SizeOf(typeof(BitmapInfoHeader)),
            Width=bitmap.Width,Height=-bitmap.Height,Planes=1,BitCount=32,Compression=0,SizeImage=(uint)(bitmap.Width*bitmap.Height*4)}};
        IntPtr screen=GetDC(IntPtr.Zero),memory=IntPtr.Zero,dib=IntPtr.Zero,old=IntPtr.Zero,bits=IntPtr.Zero;
        try {
            memory=CreateCompatibleDC(screen);if(memory==IntPtr.Zero)return;
            dib=CreateDIBSection(screen,ref info,0,out bits,IntPtr.Zero,0);if(dib==IntPtr.Zero||bits==IntPtr.Zero)return;
            CopyPremultipliedPixels(bitmap,bits);old=SelectObject(memory,dib);
            var destination=new NativePoint {X=Left,Y=Top};var source=new NativePoint();
            var size=new NativeSize {Width=Width,Height=Height};
            var blend=new BlendFunction {Operation=AC_SRC_OVER,SourceConstantAlpha=255,AlphaFormat=AC_SRC_ALPHA};
            UpdateLayeredWindow(Handle,screen,ref destination,ref size,memory,ref source,0,ref blend,ULW_ALPHA);
        }finally {
            if(old!=IntPtr.Zero)SelectObject(memory,old);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(memory!=IntPtr.Zero)DeleteDC(memory);
            if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
        }
    }
    static void CopyPremultipliedPixels(Bitmap bitmap,IntPtr destination) {
        var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            int rowBytes=bitmap.Width*4;var row=new byte[rowBytes];
            for(int y=0;y<bitmap.Height;y++) {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,rowBytes);
                Marshal.Copy(row,0,IntPtr.Add(destination,y*rowBytes),rowBytes);
            }
        }finally{bitmap.UnlockBits(data);}
    }
    [StructLayout(LayoutKind.Sequential)] struct NativePoint {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct NativeSize {public int Width,Height;}
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct BlendFunction {public byte Operation,Flags,SourceConstantAlpha,AlphaFormat;}
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfoHeader {
        public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,SizeImage;
        public int XPelsPerMeter,YPelsPerMeter;public uint ColorsUsed,ColorsImportant;
    }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo {public BitmapInfoHeader Header;public uint Colors;}
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
    static class TaskbarPlacement {
        delegate bool EnumChildProc(IntPtr window,IntPtr parameter);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string className,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,EnumChildProc callback,IntPtr parameter);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int maxCount);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        public static bool TryGet(out Rectangle bounds,out float scale) {
            bounds=Rectangle.Empty;scale=1;
            IntPtr taskbar=FindWindow("Shell_TrayWnd",null);NativeRect taskbarRect;
            if(taskbar==IntPtr.Zero||!IsWindowVisible(taskbar)||!GetWindowRect(taskbar,out taskbarRect))return false;
            var rect=Rectangle.FromLTRB(taskbarRect.Left,taskbarRect.Top,taskbarRect.Right,taskbarRect.Bottom);
            if(rect.Width<=0||rect.Height<=0||!Screen.FromHandle(taskbar).Bounds.Contains(rect))return false;
            try {uint dpi=GetDpiForWindow(taskbar);if(dpi>=96)scale=dpi/96f;}catch(EntryPointNotFoundException){}
            int width=(int)Math.Round((2*ItemWidth+3*ItemGap)*scale);
            int height=(int)Math.Round(LogicalHeight*scale);
            IntPtr notify=FindTaskbarChild(taskbar,"TrayNotifyWnd");NativeRect notifyRect;
            int left=rect.Right-(int)Math.Round((width+255)*scale);
            if(notify!=IntPtr.Zero&&GetWindowRect(notify,out notifyRect)&&notifyRect.Left>=rect.Left&&notifyRect.Left<rect.Right)
                left=notifyRect.Left-width-(int)Math.Round(5*scale);
            int top=rect.Top+(rect.Height-height)/2;
            if(left<rect.Left+2)left=rect.Left+2;
            bounds=new Rectangle(left,top,width,height);return true;
        }
        static IntPtr FindTaskbarChild(IntPtr parent,string className) {
            IntPtr match=IntPtr.Zero;
            EnumChildProc callback=delegate(IntPtr child,IntPtr ignored) {
                var name=new System.Text.StringBuilder(128);GetClassName(child,name,name.Capacity);
                if(String.Equals(name.ToString(),className,StringComparison.Ordinal)){match=child;return false;}
                return true;
            };
            EnumChildWindows(parent,callback,IntPtr.Zero);GC.KeepAlive(callback);return match;
        }
    }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dc,ref NativePoint destination,ref NativeSize size,IntPtr sourceDc,ref NativePoint source,uint colorKey,ref BlendFunction blend,uint flags);
}
static class TaskbarGraphicsExtensions {
    public static void DrawRoundedRectangle(this Graphics g,Pen pen,RectangleF rect,float radius) {
        using(var path=new GraphicsPath()) {
            float d=Math.Min(radius*2,Math.Min(rect.Width,rect.Height));
            path.AddArc(rect.Left,rect.Top,d,d,180,90);path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
            path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
            path.CloseFigure();g.DrawPath(pen,path);
        }
    }
}
}
