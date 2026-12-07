using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery {
sealed class TaskbarBatteryDisplay:Form {
    const int CompactItemStride=66,ItemGap=8,DefaultLogicalWidth=174,LogicalHeight=46;
    const int WS_CHILD=0x40000000;
    const int WS_EX_TRANSPARENT=0x20,WS_EX_TOOLWINDOW=0x80,WS_EX_LAYERED=0x80000,WS_EX_NOACTIVATE=0x08000000;
    const int WM_MOUSEACTIVATE=0x21,MA_NOACTIVATE=3,ULW_ALPHA=2,AC_SRC_OVER=0,AC_SRC_ALPHA=1;
    readonly bool preview;
    readonly System.Windows.Forms.Timer layoutTimer=new System.Windows.Forms.Timer {Interval=250};
    List<BatteryReading> readings=new List<BatteryReading>();
    bool enabled,positioned;
    IntPtr parentTaskbar=IntPtr.Zero;
    Rectangle screenBounds=Rectangle.Empty;
    float scale=1;
    int itemStride=CompactItemStride,logicalWidth=DefaultLogicalWidth;
    bool layoutDirty=true;
    bool attachedLogged,renderSucceededLogged,renderFailedLogged;
    bool renderSnapshotSaved;
    string lastReadingSignature;

    public TaskbarBatteryDisplay(bool previewMode) {
        preview=previewMode;Text="外设电量";AccessibleName=Text;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=previewMode;TopMost=false;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        layoutTimer.Tick+=delegate {RefreshPosition();};layoutTimer.Start();
    }
    protected override CreateParams CreateParams {get {
        var p=base.CreateParams;p.ExStyle|=WS_EX_LAYERED|WS_EX_NOACTIVATE|WS_EX_TRANSPARENT;
        if(!preview)p.ExStyle|=WS_EX_TOOLWINDOW;
        if(!preview&&parentTaskbar!=IntPtr.Zero)p.Parent=parentTaskbar;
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
    public void SetReadings(List<BatteryReading> data) {
        readings=data??new List<BatteryReading>();
        layoutDirty=true;
        var state=new List<string>();foreach(var r in readings)state.Add(r.Key+"="+r.ValueText+"/"+r.Fresh+"/"+r.Charging);
        string signature=String.Join(";",state.ToArray());
        if(!String.Equals(signature,lastReadingSignature,StringComparison.Ordinal)) {
            lastReadingSignature=signature;WriteDisplayLog("Readings count="+readings.Count+" state="+signature+" visible="+(IsHandleCreated?IsWindowVisible(Handle):false));
        }
        if(Visible){RefreshPosition();RenderLayeredSurface();}
    }
    public void RefreshPosition() {
        if(IsDisposed||!enabled)return;
        Rectangle bounds;IntPtr taskbar;float detectedScale;
        if(!TaskbarPlacement.TryGet(out bounds,out detectedScale,out taskbar,logicalWidth)) {
            // Keep the last valid position if Explorer briefly changes its taskbar
            // window during a click, animation, or restart.
            if(positioned) {
                if(!Visible)Show();
            }
            return;
        }
        bool layoutChanged=layoutDirty||Math.Abs(scale-detectedScale)>.001f;
        if(layoutChanged) {
            scale=detectedScale;
            using(var measureBitmap=new Bitmap(1,1))
            using(var g=Graphics.FromImage(measureBitmap)) {
                itemStride=GetItemStride(g);
                logicalWidth=GetLogicalWidth(g,itemStride);
            }
            layoutDirty=false;
            if(!TaskbarPlacement.TryGet(out bounds,out detectedScale,out taskbar,logicalWidth))return;
            scale=detectedScale;
        }
        bool redraw=layoutChanged||!positioned||screenBounds!=bounds||(!preview&&parentTaskbar!=taskbar);
        if(redraw) {
            if(preview)Bounds=bounds;
            else AttachToTaskbar(taskbar,bounds);
            screenBounds=bounds;positioned=true;
        }
        if(!Visible){Show();redraw=true;}
        if(Visible&&redraw)RenderLayeredSurface();
    }
    protected override void OnShown(EventArgs e) {base.OnShown(e);RenderLayeredSurface();}
    protected override void Dispose(bool disposing) {if(disposing)layoutTimer.Dispose();base.Dispose(disposing);}

    void RenderLayeredSurface() {
        if(!IsHandleCreated||Width<=0||Height<=0)return;
        using(var bitmap=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(bitmap)) {
                g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
                // ClearType assumes an opaque background. This surface is per-pixel
                // transparent, so grayscale antialiasing keeps the glyph edges clean.
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int i=0;i<readings.Count;i++)DrawDevice(g,readings[i],i,itemStride);
            }
            int visiblePixels=CountNonTransparentPixels(bitmap);
            if(visiblePixels>0&&!renderSnapshotSaved) {
                renderSnapshotSaved=true;
                try {bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"taskbar-render.png"),ImageFormat.Png);}catch{}
                WriteDisplayLog("Rendered bitmap has "+visiblePixels+" nontransparent pixels; readings="+readings.Count);
            }
            PushBitmap(bitmap);
        }
    }
    int GetItemStride(Graphics g) {
        int stride=CompactItemStride;
        if(readings.Count<2||!String.Equals(readings[0].Key,"mouse",StringComparison.OrdinalIgnoreCase)||
            !readings[0].Fresh||!readings[0].Charging||!readings[0].Percent.HasValue)return stride;
        float s=scale,valueX=(ItemGap+20f+6f)*s;
        string value=readings[0].ValueText;
        using(var font=new Font("Segoe UI Light",16*s,FontStyle.Regular,GraphicsUnit.Pixel)) {
            float width=g.MeasureString(value,font,PointF.Empty,StringFormat.GenericTypographic).Width;
            float boltRight=valueX+width+2*s+10.5f*s+.75f*s;
            stride=Math.Max(stride,(int)Math.Ceiling((boltRight+2*s)/s-ItemGap));
        }
        return stride;
    }
    int GetLogicalWidth(Graphics g,int stride) {
        if(readings.Count==0)return DefaultLogicalWidth;
        int mouseIndex=-1,keyboardIndex=-1;
        float contentRight=0;
        for(int i=0;i<readings.Count;i++) {
            var reading=readings[i];
            if(String.Equals(reading.Key,"mouse",StringComparison.OrdinalIgnoreCase))mouseIndex=i;
            if(String.Equals(reading.Key,"keyboard",StringComparison.OrdinalIgnoreCase))keyboardIndex=i;
            contentRight=Math.Max(contentRight,GetDeviceContentRight(g,reading,i,stride));
        }
        float matchingGap=8f;
        if(mouseIndex>=0&&keyboardIndex>=0) {
            float mouseRight=GetDeviceContentRight(g,readings[mouseIndex],mouseIndex,stride);
            float keyboardIconLeft=ItemGap+keyboardIndex*stride+2f;
            matchingGap=Math.Max(0,keyboardIconLeft-mouseRight);
        }
        // The child window ends five logical pixels before the taskbar tray.
        // Match the remaining transparent space to the gap between the two devices.
        return Math.Max(1,(int)Math.Ceiling(contentRight+matchingGap-5f));
    }
    float GetDeviceContentRight(Graphics g,BatteryReading reading,int index,int stride) {
        float s=scale,x=(ItemGap+index*stride)*s;
        bool mouse=String.Equals(reading.Key,"mouse",StringComparison.OrdinalIgnoreCase);
        float iconRight=x+(mouse?20f:26f)*s;
        float valueX=x+(mouse?26f:32f)*s;
        string value=reading.Percent.HasValue?reading.ValueText:"—";
        float valueWidth,labelWidth;
        using(var font=new Font("Segoe UI Light",16*s,FontStyle.Regular,GraphicsUnit.Pixel))
            valueWidth=g.MeasureString(value,font,PointF.Empty,StringFormat.GenericTypographic).Width;
        using(var font=new Font("Segoe UI",9.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
            labelWidth=g.MeasureString(DeviceLabel(reading),font,PointF.Empty,StringFormat.GenericTypographic).Width;
        float right=Math.Max(iconRight,valueX+valueWidth);
        right=Math.Max(right,valueX+valueWidth/2f+labelWidth/2f);
        if(reading.Fresh&&reading.Charging)
            right=Math.Max(right,valueX+valueWidth+2*s+10.5f*s+.75f*s);
        return right/s;
    }
    void DrawDevice(Graphics g,BatteryReading reading,int index,int itemStride) {
        float s=scale,x=(ItemGap+index*itemStride)*s;
        float centerY=Height/2f;
        bool mouse=String.Equals(reading.Key,"mouse",StringComparison.OrdinalIgnoreCase);
        DrawDeviceIcon(g,reading.Key,x+2*s,centerY,s);
        bool hasValue=reading.Percent.HasValue;
        string value=hasValue?reading.ValueText:"—";
        bool current=reading.Fresh&&hasValue;
        Color ink=!current?Color.FromArgb(112,119,130):reading.Percent.Value<20?Color.FromArgb(210,47,57):Color.FromArgb(48,55,66);
        // Both devices use the same icon-to-value gap. The keyboard shell is
        // wider than the mouse shell, so its number starts correspondingly right.
        float iconRight=x+(mouse?20f:26f)*s;
        float valueX=iconRight+6*s,valueY=3*s;
        float valueCenter;
        using(var font=new Font("Segoe UI Light",16*s,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(ink)) {
            var measured=g.MeasureString(value,font,PointF.Empty,StringFormat.GenericTypographic);
            valueCenter=valueX+measured.Width/2f;
            g.DrawString(value,font,brush,valueX,valueY,StringFormat.GenericTypographic);
            if(reading.Fresh&&reading.Charging) {
                float boltHeight=14*s;
                RectangleF glyphBounds=MeasureGlyphBounds(g,value,font,valueX,valueY,measured);
                float boltY=glyphBounds.Top+(glyphBounds.Height-boltHeight)/2f;
                DrawChargingBolt(g,valueX+measured.Width+2*s,boltY,10.5f*s,boltHeight);
            }
        }
        using(var font=new Font("Segoe UI",9.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(current?Color.FromArgb(86,95,108):Color.FromArgb(132,139,149)))
        {
            string label=DeviceLabel(reading);
            var measured=g.MeasureString(label,font,PointF.Empty,StringFormat.GenericTypographic);
            g.DrawString(label,font,brush,new PointF(valueCenter-measured.Width/2f,26*s),StringFormat.GenericTypographic);
        }
    }
    static RectangleF MeasureGlyphBounds(Graphics g,string text,Font font,float x,float y,SizeF measured) {
        try {
            using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()) {
                format.SetMeasurableCharacterRanges(new[]{new CharacterRange(0,text.Length)});
                var layout=new RectangleF(x,y,Math.Max(measured.Width+4,font.Size),font.GetHeight(g)*2f);
                Region[] regions=g.MeasureCharacterRanges(text,font,layout,format);
                try {
                    RectangleF bounds=regions[0].GetBounds(g);
                    if(bounds.Width>0&&bounds.Height>0)return bounds;
                }finally{foreach(var region in regions)if(region!=null)region.Dispose();}
            }
        }catch{}
        return new RectangleF(x,y,measured.Width,measured.Height);
    }
    static string DeviceLabel(BatteryReading reading) {
        if(String.Equals(reading.Key,"mouse",StringComparison.OrdinalIgnoreCase))return "ML6";
        if(String.Equals(reading.Key,"keyboard",StringComparison.OrdinalIgnoreCase))return "X87";
        return reading.Name??reading.Key;
    }
    void DrawDeviceIcon(Graphics g,string key,float x,float centerY,float s) {
        Color color=Color.FromArgb(49,59,72);
        using(var pen=new Pen(color,1.45f*s)) {
            pen.LineJoin=LineJoin.Round;
            if(String.Equals(key,"mouse",StringComparison.OrdinalIgnoreCase)) {
                var mouse=new RectangleF(x+2*s,centerY-12*s,16*s,24*s);
                g.DrawRoundedRectangle(pen,mouse,8*s);
                float middle=x+10*s;
                g.DrawLine(pen,middle,centerY-11*s,middle,centerY-3*s);
                g.DrawRoundedRectangle(pen,new RectangleF(middle-.8f*s,centerY-8*s,1.6f*s,3.5f*s),.8f*s);
            }else {
                var keyboard=new RectangleF(x,centerY-8.5f*s,24*s,17*s);g.DrawRoundedRectangle(pen,keyboard,2.5f*s);
                using(var keyBrush=new SolidBrush(color)) {
                    foreach(float keyX in new[]{4f,8f,12f,16f,20f}) {
                        g.FillRectangle(keyBrush,x+(keyX-1.1f)*s,centerY-5.2f*s,2.2f*s,1.5f*s);
                        g.FillRectangle(keyBrush,x+(keyX-1.1f)*s,centerY-.75f*s,2.2f*s,1.5f*s);
                    }
                    g.FillRectangle(keyBrush,x+6.5f*s,centerY+3*s,11*s,2.4f*s);
                }
            }
        }
    }
    static void DrawChargingBolt(Graphics g,float x,float y,float width,float height) {
        var points=new[]{new PointF(x+width*.62f,y),new PointF(x+width*.08f,y+height*.57f),
            new PointF(x+width*.43f,y+height*.57f),new PointF(x+width*.30f,y+height),
            new PointF(x+width*.95f,y+height*.37f),new PointF(x+width*.59f,y+height*.37f)};
        using(var pen=new Pen(Color.FromArgb(55,158,213),1.5f*(height/14f))) {
            pen.LineJoin=LineJoin.Round;g.DrawPolygon(pen,points);
        }
    }
    void AttachToTaskbar(IntPtr taskbar,Rectangle bounds) {
        NativePoint origin=new NativePoint {X=bounds.Left,Y=bounds.Top};
        bool converted=ScreenToClient(taskbar,ref origin);
        bool reparented=true;
        if(!IsHandleCreated) {
            parentTaskbar=taskbar;
            // Let WinForms create this as a real child Form. Creating a top-level
            // Form first and changing its native style later leaves managed/native
            // visibility and positioning state inconsistent.
            TopLevel=false;Location=new Point(origin.X,origin.Y);Size=bounds.Size;
            IntPtr unused=Handle;
            reparented=GetParent(Handle)==taskbar;
        }else if(parentTaskbar!=taskbar) {
            SetParent(Handle,taskbar);reparented=GetParent(Handle)==taskbar;parentTaskbar=taskbar;
        }
        int finalStyle=GetWindowLong(Handle,GWL_STYLE);
        bool positioned=SetWindowPos(Handle,IntPtr.Zero,origin.X,origin.Y,bounds.Width,bounds.Height,
            SWP_NOACTIVATE|SWP_NOOWNERZORDER|SWP_FRAMECHANGED|SWP_SHOWWINDOW);
        NativeRect actualRect;bool gotRect=GetWindowRect(Handle,out actualRect);
        if(!attachedLogged||!reparented||!positioned) {
            attachedLogged=true;
            WriteDisplayLog("Attach hwnd="+Handle+" taskbar="+taskbar+" parent="+GetParent(Handle)+
                " child="+((finalStyle&WS_CHILD)!=0)+" screenToClient="+converted+" local="+origin.X+","+origin.Y+
                " bounds="+bounds+" reparented="+reparented+" positioned="+positioned+
                " visible="+IsWindowVisible(Handle)+" rect="+(gotRect?(actualRect.Left+","+actualRect.Top+","+actualRect.Right+","+actualRect.Bottom):"unavailable")+
                " win32="+Marshal.GetLastWin32Error());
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
            // Positioning is already done in the taskbar's client coordinates by
            // SetWindowPos. Passing screenBounds to UpdateLayeredWindow here can
            // move a child window outside the taskbar's clipped client area.
            var source=new NativePoint();
            var blend=new BlendFunction {Operation=AC_SRC_OVER,SourceConstantAlpha=255,AlphaFormat=AC_SRC_ALPHA};
            var size=new NativeSize {Width=Width,Height=Height};
            bool updated=UpdateLayeredWindow(Handle,screen,IntPtr.Zero,ref size,memory,ref source,0,ref blend,ULW_ALPHA);
            if(!updated&&!renderFailedLogged) {
                renderFailedLogged=true;
                WriteDisplayLog("UpdateLayeredWindow failed hwnd="+Handle+" parent="+GetParent(Handle)+
                    " screen="+screenBounds+" size="+Width+"x"+Height+" visible="+IsWindowVisible(Handle)+" win32="+Marshal.GetLastWin32Error());
            }else if(updated&&!renderSucceededLogged) {
                renderSucceededLogged=true;
                WriteDisplayLog("UpdateLayeredWindow succeeded hwnd="+Handle+" parent="+GetParent(Handle)+
                    " screen="+screenBounds+" size="+Width+"x"+Height+" visible="+IsWindowVisible(Handle));
            }
        }finally {
            if(old!=IntPtr.Zero)SelectObject(memory,old);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(memory!=IntPtr.Zero)DeleteDC(memory);
            if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
        }
    }
    static void WriteDisplayLog(string message) {
        try {File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"taskbar-display.log"),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+message+Environment.NewLine);}
        catch {}
    }
    static int CountNonTransparentPixels(Bitmap bitmap) {
        var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            int rowBytes=bitmap.Width*4,count=0;var row=new byte[rowBytes];
            for(int y=0;y<bitmap.Height;y++) {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,rowBytes);
                for(int x=3;x<rowBytes;x+=4)if(row[x]!=0)count++;
            }
            return count;
        }finally{bitmap.UnlockBits(data);}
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
    const int GWL_STYLE=-16;
    const uint SWP_NOACTIVATE=0x0010,SWP_FRAMECHANGED=0x0020,SWP_SHOWWINDOW=0x0040,SWP_NOOWNERZORDER=0x0200;
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr window,IntPtr insertAfter,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW",SetLastError=true)] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)] static extern int SetWindowLong(IntPtr window,int index,int value);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref NativePoint point);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
    static class TaskbarPlacement {
        delegate bool EnumChildProc(IntPtr window,IntPtr parameter);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string className,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,EnumChildProc callback,IntPtr parameter);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int maxCount);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        public static bool TryGet(out Rectangle bounds,out float scale,out IntPtr taskbar,int logicalWidth) {
            bounds=Rectangle.Empty;scale=1;taskbar=FindWindow("Shell_TrayWnd",null);NativeRect taskbarRect;
            if(taskbar==IntPtr.Zero||!IsWindowVisible(taskbar)||!GetWindowRect(taskbar,out taskbarRect))return false;
            var rect=Rectangle.FromLTRB(taskbarRect.Left,taskbarRect.Top,taskbarRect.Right,taskbarRect.Bottom);
            if(rect.Width<=0||rect.Height<=0||!Screen.FromHandle(taskbar).Bounds.Contains(rect))return false;
            try {uint dpi=GetDpiForWindow(taskbar);if(dpi>=96)scale=dpi/96f;}catch(EntryPointNotFoundException){}
            int width=(int)Math.Round(logicalWidth*scale);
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
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr dc,IntPtr destination,ref NativeSize size,IntPtr sourceDc,ref NativePoint source,uint colorKey,ref BlendFunction blend,uint flags);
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
