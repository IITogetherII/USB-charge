using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PeripheralBattery {
public enum SidebarEdge {None,Left,Right,Top,Bottom}
static class SidebarPlacement {
    public static Point Default(Size size) {
        var area=Screen.PrimaryScreen.WorkingArea;
        return Clamp(new Point(area.Right-size.Width-8,area.Top+(area.Height-size.Height)/2),size,area);
    }
    public static Point Restore(AppSettings settings,Size size) {
        return settings.SidebarX.HasValue&&settings.SidebarY.HasValue
            ?KeepVisible(new Point(settings.SidebarX.Value,settings.SidebarY.Value),size):Default(size);
    }
    public static Point KeepVisible(Point location,Size size) {
        return Clamp(location,size,Screen.FromRectangle(new Rectangle(location,size)).WorkingArea);
    }
    public static Point Clamp(Point location,Size size,Rectangle area) {
        return new Point(Math.Max(area.Left,Math.Min(location.X,area.Right-size.Width)),
            Math.Max(area.Top,Math.Min(location.Y,area.Bottom-size.Height)));
    }
    public static SidebarEdge NearEdge(Point location,Size size,Rectangle area,int threshold,bool topBottomDocking=true) {
        int[] distances={Math.Abs(location.X-area.Left),Math.Abs(area.Right-location.X-size.Width),
            Math.Abs(location.Y-area.Top),Math.Abs(area.Bottom-location.Y-size.Height)};
        int nearest=0;for(int i=1;i<(topBottomDocking?distances.Length:2);i++)if(distances[i]<distances[nearest])nearest=i;
        return distances[nearest]<=threshold?(SidebarEdge)(nearest+1):SidebarEdge.None;
    }
    public static Point Attach(Point location,Size size,Rectangle area,SidebarEdge edge) {
        var point=Clamp(location,size,area);
        if(edge==SidebarEdge.Left)point.X=area.Left;
        if(edge==SidebarEdge.Right)point.X=Math.Max(area.Left,area.Right-size.Width);
        if(edge==SidebarEdge.Top)point.Y=area.Top;
        if(edge==SidebarEdge.Bottom)point.Y=Math.Max(area.Top,area.Bottom-size.Height);
        return point;
    }
}

sealed class Sidebar:Form {
    readonly float scale;
    readonly bool preview;
    readonly ToolTip tooltips=new ToolTip();
    readonly Timer retractTimer=new Timer {Interval=500};
    readonly Size expandedSize;
    Point homeLocation,pressPoint,pressLocation;
    bool collapsed,pressed,moved,topBottomDocking=true;
    SidebarEdge dockEdge;
    List<BatteryReading> readings=new List<BatteryReading>();
    public bool IsCollapsed {get{return collapsed;}}
    public SidebarEdge DockEdge {get{return dockEdge;}}
    public event EventHandler PositionCommitted;
    public event EventHandler RefreshRequested;
    public event EventHandler HideRequested;
    public Sidebar(bool previewMode) {
        preview=previewMode;
        Text="外设电量 · 侧边栏";AccessibleName=Text;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=preview;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        BackColor=Color.FromArgb(21,25,34);
        using(var g=CreateGraphics())scale=g.DpiX/96f;
        expandedSize=new Size((int)(280*scale),(int)(224*scale));ClientSize=expandedSize;
        AddButton("↻","立即刷新",206,delegate {if(RefreshRequested!=null)RefreshRequested(this,EventArgs.Empty);});
        AddButton("×","隐藏侧边栏",240,delegate {if(HideRequested!=null)HideRequested(this,EventArgs.Empty);});
        Cursor=Cursors.SizeAll;
        retractTimer.Tick+=delegate {
            if(!pressed&&Visible&&!Bounds.Contains(System.Windows.Forms.Cursor.Position))CollapseToTab();
        };
    }
    public void RestorePlacement(AppSettings settings) {
        topBottomDocking=settings.SidebarTopBottomDocking;
        homeLocation=SidebarPlacement.Restore(settings,expandedSize);
        var area=Screen.FromRectangle(new Rectangle(homeLocation,expandedSize)).WorkingArea;
        dockEdge=Enum.IsDefined(typeof(SidebarEdge),settings.SidebarDockEdge)?settings.SidebarDockEdge:SidebarEdge.None;
        if(!topBottomDocking&&(dockEdge==SidebarEdge.Top||dockEdge==SidebarEdge.Bottom))dockEdge=SidebarEdge.None;
        if(dockEdge==SidebarEdge.None)dockEdge=SidebarPlacement.NearEdge(homeLocation,expandedSize,area,(int)(16*scale),topBottomDocking);
        // Earlier versions stored the card's top with its tab vertically centered.
        // Keep that tab in place while switching its anchor to the shared top edge.
        if(!settings.SidebarTopAligned&&settings.SidebarY.HasValue&&(dockEdge==SidebarEdge.Left||dockEdge==SidebarEdge.Right))
            homeLocation.Y+=(expandedSize.Height-TabSize.Height)/2;
        homeLocation=SidebarPlacement.Attach(homeLocation,expandedSize,area,dockEdge);
        SetCollapsed(dockEdge!=SidebarEdge.None);
    }
    public void StorePlacement(AppSettings settings) {
        if(dockEdge==SidebarEdge.None)homeLocation=Location;
        settings.SidebarX=homeLocation.X;settings.SidebarY=homeLocation.Y;settings.SidebarDockEdge=dockEdge;settings.SidebarTopAligned=true;
        settings.SidebarTopBottomDocking=topBottomDocking;
    }
    public void ConstrainToScreens() {
        if(dockEdge==SidebarEdge.None)homeLocation=Location;
        var area=Screen.FromRectangle(new Rectangle(homeLocation,expandedSize)).WorkingArea;
        homeLocation=SidebarPlacement.Attach(homeLocation,expandedSize,area,dockEdge);
        SetCollapsed(collapsed);
    }
    public void ResetPlacement() {
        var settings=new AppSettings {SidebarTopBottomDocking=topBottomDocking};RestorePlacement(settings);
    }
    public void SetTopBottomDocking(bool enabled) {
        if(topBottomDocking==enabled)return;
        topBottomDocking=enabled;
        if(!enabled&&(dockEdge==SidebarEdge.Top||dockEdge==SidebarEdge.Bottom)) {
            dockEdge=SidebarEdge.None;SetCollapsed(false);
        }else if(enabled&&dockEdge==SidebarEdge.None) {
            homeLocation=Location;
            var area=Screen.FromRectangle(new Rectangle(homeLocation,expandedSize)).WorkingArea;
            dockEdge=SidebarPlacement.NearEdge(homeLocation,expandedSize,area,(int)(16*scale),true);
            homeLocation=SidebarPlacement.Attach(homeLocation,expandedSize,area,dockEdge);
            SetCollapsed(dockEdge!=SidebarEdge.None);
        }
        if(PositionCommitted!=null)PositionCommitted(this,EventArgs.Empty);
    }
    Size TabSize {
        get {bool vertical=dockEdge==SidebarEdge.Left||dockEdge==SidebarEdge.Right;
            return new Size((int)((vertical?20:64)*scale),(int)((vertical?64:20)*scale));}
    }
    Point TabOffset {
        get {
            Size tab=TabSize;
            if(dockEdge==SidebarEdge.Left)return Point.Empty;
            if(dockEdge==SidebarEdge.Right)return new Point(expandedSize.Width-tab.Width,0);
            if(dockEdge==SidebarEdge.Top)return new Point((expandedSize.Width-tab.Width)/2,0);
            return new Point((expandedSize.Width-tab.Width)/2,expandedSize.Height-tab.Height);
        }
    }
    void SetCollapsed(bool value) {
        collapsed=value&&dockEdge!=SidebarEdge.None;retractTimer.Stop();
        foreach(Control control in Controls)control.Visible=!collapsed;
        Point location=homeLocation;
        if(collapsed) {var offset=TabOffset;location.Offset(offset);}
        Bounds=new Rectangle(location,collapsed?TabSize:expandedSize);
        var previous=Region;
        if(collapsed) {using(var path=TabPath(ClientSize.Width,ClientSize.Height,8*scale))Region=new Region(path);}
        else Region=null;
        if(previous!=null)previous.Dispose();
        BackColor=collapsed?Color.White:Color.FromArgb(21,25,34);
        Opacity=collapsed?0.60:1.0;
        Cursor=collapsed?Cursors.Hand:Cursors.SizeAll;
        AccessibleName=collapsed?"外设电量贴边标签，点击展开":Text;
        if(!collapsed&&dockEdge!=SidebarEdge.None&&Visible)retractTimer.Start();
        Invalidate();
    }
    public void ExpandFromTab() {
        if(!collapsed)return;
        SetCollapsed(false);
        if(RefreshRequested!=null)RefreshRequested(this,EventArgs.Empty);
    }
    public void CollapseToTab() {if(dockEdge!=SidebarEdge.None&&!collapsed)SetCollapsed(true);}
    void CommitMove() {
        Point location=Location;
        if(collapsed) {var offset=TabOffset;location.Offset(-offset.X,-offset.Y);}
        var area=Screen.FromRectangle(Bounds).WorkingArea;
        location=SidebarPlacement.Clamp(location,expandedSize,area);
        dockEdge=SidebarPlacement.NearEdge(location,expandedSize,area,(int)(16*scale),topBottomDocking);
        homeLocation=SidebarPlacement.Attach(location,expandedSize,area,dockEdge);
        SetCollapsed(dockEdge!=SidebarEdge.None);
        if(PositionCommitted!=null)PositionCommitted(this,EventArgs.Empty);
    }
    void AddButton(string text,string label,int x,EventHandler click) {
        var button=new Button {Text=text,AccessibleName=label,TabStop=false,FlatStyle=FlatStyle.Flat,
            ForeColor=Color.FromArgb(160,184,213),BackColor=BackColor,Cursor=Cursors.Hand,
            Font=new Font("Segoe UI",16*scale,FontStyle.Regular,GraphicsUnit.Pixel),
            Bounds=new Rectangle((int)(x*scale),(int)(9*scale),(int)(28*scale),(int)(30*scale))};
        button.FlatAppearance.BorderSize=0;button.FlatAppearance.MouseOverBackColor=Color.FromArgb(42,52,68);
        button.Click+=click;Controls.Add(button);tooltips.SetToolTip(button,label);
    }
    protected override CreateParams CreateParams {get{var p=base.CreateParams;if(!preview)p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        pressed=true;moved=false;pressPoint=PointToScreen(e.Location);pressLocation=Location;
        retractTimer.Stop();Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);if(!pressed)return;
        Point current=PointToScreen(e.Location);
        int dx=current.X-pressPoint.X,dy=current.Y-pressPoint.Y;
        if(!moved&&Math.Abs(dx)<SystemInformation.DragSize.Width/2&&Math.Abs(dy)<SystemInformation.DragSize.Height/2)return;
        moved=true;Location=new Point(pressLocation.X+dx,pressLocation.Y+dy);
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);if(!pressed||e.Button!=MouseButtons.Left)return;
        pressed=false;Capture=false;
        if(moved)CommitMove();else if(collapsed)ExpandFromTab();
        else if(dockEdge!=SidebarEdge.None)retractTimer.Start();
    }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if(pressed&&!Capture) {pressed=false;if(moved)CommitMove();else if(dockEdge!=SidebarEdge.None&&!collapsed)retractTimer.Start();}
    }
    protected override void OnVisibleChanged(EventArgs e) {
        base.OnVisibleChanged(e);
        if(Visible&&!collapsed&&dockEdge!=SidebarEdge.None)retractTimer.Start();else retractTimer.Stop();
    }
    protected override void WndProc(ref Message message) {
        base.WndProc(ref message);
        if(message.Msg==0x232) {
            CommitMove();
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if(e.CloseReason==CloseReason.UserClosing) {
            e.Cancel=true;if(HideRequested!=null)HideRequested(this,EventArgs.Empty);
        }
        base.OnFormClosing(e);
    }
    public void SetReadings(List<BatteryReading> data) {readings=data;Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if(collapsed) {DrawTab(g);return;}
        TextAt(g,"外设电量",16,14,17,Color.FromArgb(236,241,249),true);
        if(readings.Count==0)TextAt(g,"正在查询电量…",24,98,13,Color.FromArgb(147,164,188),false);
        for(int i=0;i<readings.Count;i++)DrawReading(g,readings[i],52+i*82);
        using(var border=new Pen(Color.FromArgb(61,73,94)))g.DrawRectangle(border,0,0,279,223);
    }
    static GraphicsPath TabPath(float width,float height,float radius) {
        float diameter=radius*2;var path=new GraphicsPath();
        path.AddArc(0,0,diameter,diameter,180,90);path.AddArc(width-diameter-1,0,diameter,diameter,270,90);
        path.AddArc(width-diameter-1,height-diameter-1,diameter,diameter,0,90);path.AddArc(0,height-diameter-1,diameter,diameter,90,90);
        path.CloseFigure();return path;
    }
    void DrawTab(Graphics g) {
        float width=ClientSize.Width/scale,height=ClientSize.Height/scale;
        bool vertical=dockEdge==SidebarEdge.Left||dockEdge==SidebarEdge.Right;
        Color accent=Color.FromArgb(66,82,102);
        foreach(var reading in readings)if(reading.Fresh&&reading.Percent.HasValue&&reading.Percent.Value<=20)accent=Color.FromArgb(177,98,24);
        using(var path=TabPath(width,height,8))
        using(var fill=new SolidBrush(Color.White))
        using(var border=new Pen(Color.FromArgb(238,241,246),0.7f)) {g.FillPath(fill,path);g.DrawPath(border,path);}
        float x=vertical?(width-14)/2:16,y=vertical?18:(height-7)/2;
        using(var pen=new Pen(accent,1.2f))g.DrawRectangle(pen,x,y,11,7);
        using(var brush=new SolidBrush(accent)) {g.FillRectangle(brush,x+12,y+2,2,3);g.FillRectangle(brush,x+2.5f,y+2,5.5f,3);}
        PointF[] arrow;
        if(dockEdge==SidebarEdge.Right)arrow=new[]{new PointF(width/2+2,41),new PointF(width/2-2,45),new PointF(width/2+2,49)};
        else if(dockEdge==SidebarEdge.Left)arrow=new[]{new PointF(width/2-2,41),new PointF(width/2+2,45),new PointF(width/2-2,49)};
        else if(dockEdge==SidebarEdge.Top)arrow=new[]{new PointF(43,height/2-2),new PointF(47,height/2+2),new PointF(51,height/2-2)};
        else arrow=new[]{new PointF(43,height/2+2),new PointF(47,height/2-2),new PointF(51,height/2+2)};
        using(var pen=new Pen(accent,1.2f))g.DrawLines(pen,arrow);
    }
    void DrawReading(Graphics g,BatteryReading reading,int y) {
        using(var brush=new SolidBrush(Color.FromArgb(31,37,49)))g.FillRectangle(brush,12,y,256,76);
        Color accent=reading.Fresh?(reading.Percent<=20?Color.FromArgb(255,177,92):Color.FromArgb(98,194,173)):Color.FromArgb(136,151,174);
        TextAt(g,reading.Kind,24,y+9,10,Color.FromArgb(147,164,188),false);
        TextAt(g,reading.Name,24,y+25,13,Color.FromArgb(236,241,249),true);
        using(var format=new StringFormat {Alignment=StringAlignment.Far})
        using(var font=new Font("Microsoft YaHei UI",23,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(accent))g.DrawString(reading.ValueText,font,brush,new RectangleF(190,y+16,66,34),format);
        if(!reading.Fresh||reading.Charging) {
            string status=!reading.Fresh&&reading.Percent.HasValue?"上次读数 · "+reading.Status:reading.Status;
            TextAt(g,status,24,y+45,10,Color.FromArgb(160,175,196),false);
        }
        if(reading.Percent.HasValue) {
            using(var brush=new SolidBrush(Color.FromArgb(54,64,81)))g.FillRectangle(brush,24,y+64,232,4);
            using(var brush=new SolidBrush(accent))g.FillRectangle(brush,24,y+64,232*reading.Percent.Value/100f,4);
        }
    }
    static void TextAt(Graphics g,string text,float x,float y,float size,Color color,bool bold) {
        using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,x,y);
    }
    protected override void Dispose(bool disposing) {if(disposing){retractTimer.Dispose();tooltips.Dispose();}base.Dispose(disposing);}
}
}
