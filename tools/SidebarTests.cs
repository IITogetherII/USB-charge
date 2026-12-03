using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using PeripheralBattery;

class SidebarTests {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Check(bool condition,string message) {if(!condition)throw new Exception(message);}
    static Sidebar GetSidebar(TrayApp app) {return (Sidebar)typeof(TrayApp).GetField("sidebar",Private).GetValue(app);}
    static ToolStripMenuItem MenuItem(TrayApp app,string text) {
        var tray=(NotifyIcon)typeof(TrayApp).GetField("tray",Private).GetValue(app);
        foreach(ToolStripItem item in tray.ContextMenuStrip.Items)if(item.Text==text)return (ToolStripMenuItem)item;
        throw new Exception("Missing menu item: "+text);
    }
    static void CommitMove(Sidebar sidebar) {
        Message moveFinished=Message.Create(sidebar.Handle,0x232,IntPtr.Zero,IntPtr.Zero);
        object[] parameters={moveFinished};typeof(Sidebar).GetMethod("WndProc",Private).Invoke(sidebar,parameters);
    }
    static void Mouse(Sidebar sidebar,string method,int x,int y) {
        typeof(Sidebar).GetMethod(method,Private).Invoke(sidebar,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});
    }
    [STAThread] static int Main() {
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        string folder=Path.Combine(Path.GetTempPath(),"PeripheralBattery-SidebarTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            var negativeScreen=new Rectangle(-1920,-200,1920,1080);var size=new Size(280,224);
            Check(SidebarPlacement.Clamp(new Point(-1800,50),size,negativeScreen)==new Point(-1800,50),"A valid position on a left-hand monitor must remain exact");
            Check(negativeScreen.Contains(new Rectangle(SidebarPlacement.Clamp(new Point(5000,5000),size,negativeScreen),size)),"Offscreen position must return fully inside the selected monitor");
            Check(SidebarPlacement.Clamp(new Point(100,100),size,new Rectangle(0,0,200,100))==Point.Empty,"A monitor smaller than the sidebar must keep its header accessible");
            var area=new Rectangle(0,0,1920,1080);
            var nearEdges=new[]{new Point(8,350),new Point(1632,350),new Point(700,8),new Point(700,848)};
            for(int i=0;i<nearEdges.Length;i++)
                Check(SidebarPlacement.NearEdge(nearEdges[i],size,area,16)==(SidebarEdge)(i+1)&&
                    SidebarPlacement.NearEdge(nearEdges[i],size,area,16,false)==(i<2?(SidebarEdge)(i+1):SidebarEdge.None),
                    "Disabling top/bottom docking must filter those edges while keeping left/right docking enabled");
            Check(SidebarPlacement.NearEdge(new Point(700,350),size,area,16)==SidebarEdge.None&&
                SidebarPlacement.NearEdge(new Point(1632,0),size,area,16,false)==SidebarEdge.Right,
                "Floating placement and left/right docking at corners must remain available");
            foreach(SidebarEdge edge in new[]{SidebarEdge.Left,SidebarEdge.Right,SidebarEdge.Top,SidebarEdge.Bottom}) {
                using(var sidebar=new Sidebar(false)) {
                    sidebar.RestorePlacement(new AppSettings {SidebarDockEdge=edge});
                    var work=Screen.FromRectangle(sidebar.Bounds).WorkingArea;
                    var tab=sidebar.Bounds;
                    bool flush=edge==SidebarEdge.Left?tab.Left==work.Left:edge==SidebarEdge.Right?tab.Right==work.Right:
                        edge==SidebarEdge.Top?tab.Top==work.Top:tab.Bottom==work.Bottom;
                    sidebar.ExpandFromTab();
                    bool topAligned=edge==SidebarEdge.Bottom||sidebar.Top==tab.Top;
                    Check(flush&&work.Contains(tab)&&work.Contains(sidebar.Bounds)&&!sidebar.IsCollapsed&&topAligned,
                        "Each edge must expand on screen, with left/right tabs aligned to the card's top");
                }
            }
            foreach(SidebarEdge edge in new[]{SidebarEdge.Left,SidebarEdge.Right}) {
                using(var sidebar=new Sidebar(false)) {
                    var work=Screen.PrimaryScreen.WorkingArea;int cardHeight=sidebar.Height;
                    var legacy=new AppSettings {SidebarDockEdge=edge,SidebarX=work.Left+40,SidebarY=work.Top+40};
                    sidebar.RestorePlacement(legacy);
                    int oldTabTop=legacy.SidebarY.Value+(cardHeight-sidebar.Height)/2;
                    Check(sidebar.Top==oldTabTop,"Upgrading must keep an existing left/right tab at its previous visible position");
                    var savedSettings=new AppSettings();sidebar.StorePlacement(savedSettings);
                    using(var restarted=new Sidebar(false)) {
                        restarted.RestorePlacement(savedSettings);
                        Check(savedSettings.SidebarTopAligned&&restarted.Top==oldTabTop,"Restoring an upgraded position must not apply the migration twice");
                    }
                }
            }
            string file=Path.Combine(folder,"settings.json");
            File.WriteAllText(file,"{\"RefreshSeconds\":30,\"LowBatteryAlerts\":false,\"LowBatteryPercent\":20}");
            Point saved;
            using(var app=new TrayApp(true,folder)) {
                var sidebar=GetSidebar(app);
                Check(sidebar.Visible,"Existing settings must enable the new sidebar by default");
                sidebar.ExpandFromTab();
                saved=SidebarPlacement.KeepVisible(new Point(Screen.PrimaryScreen.WorkingArea.Left+40,Screen.PrimaryScreen.WorkingArea.Top+80),sidebar.Size);
                sidebar.Location=saved;
                CommitMove(sidebar);
                var written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                Check(written.SidebarX==saved.X&&written.SidebarY==saved.Y,"Completed drag must persist immediately, before application exit");
                Check(written.RefreshSeconds==30&&!written.LowBatteryAlerts,"Saving a position must preserve existing preferences");
                typeof(TrayApp).GetMethod("SetSidebarVisible",Private).Invoke(app,new object[]{false});
            }
            using(var restarted=new TrayApp(false,folder)) {
                var sidebar=GetSidebar(restarted);
                Check(sidebar.Location==saved,"A new application instance must restore the saved position");
                Check(!sidebar.Visible,"A new application instance must preserve the hidden state");
                typeof(TrayApp).GetMethod("SetSidebarVisible",Private).Invoke(restarted,new object[]{true});
                Check(sidebar.Visible&&sidebar.Location==saved,"Showing the sidebar again must preserve its position");
            }
            Rectangle tabBounds;Point dockedHome;
            using(var app=new TrayApp(false,folder)) {
                var sidebar=GetSidebar(app);var work=Screen.PrimaryScreen.WorkingArea;
                size=sidebar.Size;
                sidebar.Location=new Point(work.Right-size.Width-4,work.Top+(work.Height-size.Height)/2);
                CommitMove(sidebar);tabBounds=sidebar.Bounds;
                Check(sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.Right,"Dragging near an edge must collapse immediately");
                Check(tabBounds.Right==work.Right&&tabBounds.Width<size.Width,"The compact tab must sit flush against the screen edge");
                var written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                dockedHome=new Point(written.SidebarX.Value,written.SidebarY.Value);
                sidebar.ExpandFromTab();
                Check(!sidebar.IsCollapsed&&sidebar.Size==size&&sidebar.Location==dockedHome&&sidebar.Top==tabBounds.Top,"Clicking a docked tab must restore the card with its top aligned to the tab");
                typeof(TrayApp).GetMethod("RememberSidebarPosition",Private).Invoke(app,null);
                written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                Check(written.SidebarDockEdge==SidebarEdge.Right&&written.SidebarX==dockedHome.X&&written.SidebarY==dockedHome.Y,"Saving while expanded must preserve the dock anchor rather than the tab coordinates");
                sidebar.CollapseToTab();
                Check(sidebar.Bounds==tabBounds,"Retracting must return to the exact original tab position");
            }
            using(var restarted=new TrayApp(false,folder)) {
                var sidebar=GetSidebar(restarted);var work=Screen.PrimaryScreen.WorkingArea;
                Check(sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.Right&&sidebar.Bounds==tabBounds,"Restarting must restore the compact docked tab in the same position");
                Mouse(sidebar,"OnMouseDown",12,32);Mouse(sidebar,"OnMouseMove",12,72);Mouse(sidebar,"OnMouseUp",12,32);
                Check(sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.Right&&sidebar.Top==tabBounds.Top+40,"Dragging the tab along its edge must preserve docking and update its position");
                Mouse(sidebar,"OnMouseDown",12,32);Mouse(sidebar,"OnMouseUp",12,32);
                Check(!sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.Right,"A click without dragging must expand the docked tab");
                sidebar.CollapseToTab();
                Mouse(sidebar,"OnMouseDown",12,32);Mouse(sidebar,"OnMouseMove",-300,32);Mouse(sidebar,"OnMouseUp",12,32);
                Check(!sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.None&&sidebar.Size==size,"Dragging the tab away from an edge must restore a floating card");
                var written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                Check(written.SidebarDockEdge==SidebarEdge.None&&written.SidebarX==sidebar.Left&&written.SidebarY==sidebar.Top,"Undocking must also persist for the next restart");
            }
            foreach(SidebarEdge edge in new[]{SidebarEdge.Top,SidebarEdge.Bottom}) {
                var work=Screen.PrimaryScreen.WorkingArea;
                Point location=new Point(work.Left+(work.Width-size.Width)/2,edge==SidebarEdge.Top?work.Top:work.Bottom-size.Height);
                var initial=new AppSettings {RefreshSeconds=30,SidebarDockEdge=edge,SidebarTopAligned=true,SidebarX=location.X,SidebarY=location.Y};
                File.WriteAllText(file,new JavaScriptSerializer().Serialize(initial));
                using(var app=new TrayApp(false,folder)) {
                    var sidebar=GetSidebar(app);var toggle=MenuItem(app,"上下边界贴边");
                    Check(toggle.Checked&&sidebar.IsCollapsed&&sidebar.DockEdge==edge,"Top/bottom docking must remain enabled by default");
                    toggle.PerformClick();
                    Check(!toggle.Checked&&!sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.None,"The menu toggle must immediately detach an existing top/bottom tab");
                    var written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                    Check(!written.SidebarTopBottomDocking&&written.SidebarDockEdge==SidebarEdge.None&&written.RefreshSeconds==30,"The toggle must persist immediately without changing refresh preferences");
                    CommitMove(sidebar);
                    Check(!sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.None,"Dragging to a disabled top/bottom edge must keep the full card visible");
                }
                using(var restarted=new TrayApp(false,folder)) {
                    var sidebar=GetSidebar(restarted);var toggle=MenuItem(restarted,"上下边界贴边");
                    Check(!toggle.Checked&&!sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.None,"Restarting must preserve disabled top/bottom docking");
                    MenuItem(restarted,"重置侧边栏位置").PerformClick();var tab=sidebar.Bounds;
                    var written=new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file));
                    Check(!written.SidebarTopBottomDocking&&sidebar.IsCollapsed&&sidebar.DockEdge==SidebarEdge.Right,"Resetting position must preserve the toggle and keep right-edge docking available");
                    toggle.PerformClick();
                    Check(toggle.Checked&&sidebar.IsCollapsed&&sidebar.Bounds==tab,"Re-enabling top/bottom docking must not disturb a left/right tab");
                    sidebar.ExpandFromTab();sidebar.Location=location;CommitMove(sidebar);
                    Check(sidebar.IsCollapsed&&sidebar.DockEdge==edge,"Re-enabling the setting must allow top/bottom docking again");
                }
            }
            Console.WriteLine("48 sidebar persistence, docking and placement checks passed.");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {Directory.Delete(folder,true);}
    }
}
