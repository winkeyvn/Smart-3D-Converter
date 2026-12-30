using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;

internal sealed class SmartSPP:Form{
    readonly Panel top=new Panel(),footer=new Panel(),tabs=new Panel();
    readonly ProButton sppTab=new ProButton("Substance Painter  ·  SPP","pt"),ztlTab=new ProButton("ZBrush  ·  ZTL","zb");
    readonly Label supportNote=LabelOf("",10,false,Theme.Dim),tabNote=LabelOf("",10,false,Theme.Dim);
    readonly System.Windows.Forms.Timer tabTimer=new System.Windows.Forms.Timer{Interval=16};
    float tabLineX=16;
    readonly CardPanel queue=new CardPanel(),settings=new CardPanel(),logCard=new CardPanel(),actions=new CardPanel();
    readonly Label title=LabelOf("Smart 3D Converter",18,true),version=LabelOf("v0.10.1 Beta",12,false,Theme.Dim);
    readonly IconLabel brand=new IconLabel("logo"),queueIcon=new IconLabel("layers"),settingsIcon=new IconLabel("swap"),down=new IconLabel("down");
    readonly Label queueTitle=LabelOf("",16,true),settingsTitle=LabelOf("",16,true),sourceLabel=LabelOf("",11,true),sourceValue=LabelOf("",10),targetLabel=LabelOf("",11,true),folderLabel=LabelOf("",10),folderValue=LabelOf("",10),status=LabelOf("",11,true),foot=LabelOf("",10,false,Theme.Dim);
    readonly ProButton vi=new ProButton("VN"),en=new ProButton("EN"),info=new ProButton("","info"),min=new ProButton("","minus"),max=new ProButton("","max"),close=new ProButton("","x");
    readonly ProButton add=new ProButton("","plus"),clear=new ProButton("","trash"),target=new ProButton("8.1","chev"),browse=new ProButton("","folder"),logToggle=new ProButton("","chev"),run=new ProButton("CONVERT SPP","right"),stop=new ProButton("","stop"),openFolder=new ProButton("","open");
    readonly ToggleSwitch recover=new ToggleSwitch();
    readonly ProButton learn=new ProButton("Smart Learning","layers");
    readonly ToggleSwitch autoFolder=new ToggleSwitch(),reports=new ToggleSwitch();
    readonly DropZone drop=new DropZone();
    readonly DataGridView grid=new DataGridView();
    readonly RichTextBox log=new RichTextBox();
    readonly SweepProgress progress=new SweepProgress();
    readonly ToolTip tip=new ToolTip{InitialDelay=350,AutoPopDelay=5000,ReshowDelay=150,ShowAlways=true};
    readonly string engine=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine","uspp_tool.exe");
    readonly string pref=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SmartSPPConverter","language.txt");
    readonly object processLock=new object();
    readonly string[] versions={"8.1","9","10","11","12","12.1"};
    readonly string[] ztlVersions={"2020","2021","2022","2023","2024 (ZTL 2023)","2025 (ZTL 2023)","2026 (ZTL 2023)"};
    ContextMenuStrip versionMenu,ztlMenu;
    bool isZtl;
    string Format {get{return isZtl?"ZTL":"SPP";}}
    string AppName {get{return isZtl?"ZBrush":"Substance Painter";}}
    sealed class TabState{public List<Project> Projects=new List<Project>();public string Target,Dir="",Log="",Status="queue";public bool Beside=true,Report=true,Expanded=true;public int Ok,Failed,Skipped,Done;public float Fraction;}
    readonly TabState sppState=new TabState{Target="8.1"},ztlState=new TabState{Target="2020"};
    Process active; volatile bool cancelled;bool busy,english,logExpanded=true,layoutReady,closingWhenDone;
    string outDir="",languageStatus="queue"; int ok,failed,skipped,done;
    int hoverDelete=-1; string currentName="";
    sealed class Project{public string Path,Source="",State="ready",Output="";public long Bytes;}
    sealed class Result{public int Code;public string Out,Err;}

    [DllImport("uxtheme.dll", CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd,string app,string id);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd,int msg,IntPtr wp,IntPtr lp);
    [STAThread] static void Main(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new SmartSPP());}
    static Label LabelOf(string text,float size=10,bool bold=false,Color? ink=null){return new Label{Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=ink??Theme.Text,AutoSize=false,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};}
    string T(string vn,string enText){return english?enText:vn;}
    static void At(Control c,int x,int y,int w,int h){c.SetBounds(x,y,Math.Max(0,w),Math.Max(0,h));}
    void CaptionDrag(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}}
    void ToggleMax(){if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;else{MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=FormWindowState.Maximized;}max.Glyph=WindowState==FormWindowState.Maximized?"restore":"max";max.Invalidate();}

    public SmartSPP(){
        Text="Smart 3D Converter  •  v0.10.1 Beta";BackColor=Theme.Bg;ForeColor=Theme.Text;Font=new Font("Segoe UI",10);FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1280,800);MinimumSize=new Size(1080,720);AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        try{var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SmartSPP.ico");if(File.Exists(path))Icon=new Icon(path);}catch{}
        try{english=File.Exists(pref)&&File.ReadAllText(pref).Trim()=="EN";}catch{}
        top.BackColor=Theme.Top;footer.BackColor=Theme.Top;
        Controls.AddRange(new Control[]{top,tabs,queue,settings,logCard,actions,footer});
        tabs.BackColor=Theme.Bg;tabs.Controls.AddRange(new Control[]{sppTab,ztlTab,tabNote});
        sppTab.Selected=true;sppTab.Font=ztlTab.Font=new Font("Segoe UI",11,FontStyle.Bold);
        sppTab.Click+=(s,e)=>SwitchTab(false);ztlTab.Click+=(s,e)=>SwitchTab(true);
        tabs.Paint+=(s,e)=>{using(var p=new Pen(Theme.Line))e.Graphics.DrawLine(p,16,tabs.Height-1,tabs.Width-16,tabs.Height-1);Theme.Fill(e.Graphics,new RectangleF(tabLineX,tabs.Height-4,206,3),1.5f,Theme.Mint);};
        tabTimer.Tick+=(s,e)=>{float goal=isZtl?240:16;tabLineX+=(goal-tabLineX)*.28f;if(Math.Abs(goal-tabLineX)<.6f){tabLineX=goal;tabTimer.Stop();}tabs.Invalidate();};
        tabs.Controls.Add(recover);tabs.Controls.Add(learn);learn.Outline=true;learn.Click+=async(s,e)=>await LearnPair();
        top.Controls.AddRange(new Control[]{brand,title,version,vi,en,info,min,max,close});
        foreach(Control c in new Control[]{top,brand,title,version}){c.MouseDown+=CaptionDrag;c.DoubleClick+=(s,e)=>ToggleMax();}
        foreach(var b in new[]{vi,en,info,min,max,close})b.TitleBar=true;
        close.Danger=true;vi.Outline=true;vi.Selected=true;add.Outline=true;target.RightGlyph=true;target.Font=new Font("Segoe UI",11);run.Primary=true;run.Font=new Font("Segoe UI",14,FontStyle.Bold);stop.Danger=true;stop.Font=new Font("Segoe UI",11,FontStyle.Bold);
        queueIcon.Ink=Theme.Text;settingsIcon.Ink=Theme.Text;
        queue.Controls.AddRange(new Control[]{queueIcon,queueTitle,add,clear,drop,grid});
        settings.Controls.AddRange(new Control[]{settingsIcon,settingsTitle,sourceLabel,sourceValue,down,targetLabel,target,autoFolder,reports,folderLabel,folderValue,browse,openFolder,supportNote});
        sourceValue.BackColor=Theme.Field;sourceValue.Padding=new Padding(12,0,8,0);folderValue.BackColor=Theme.Field;folderValue.Padding=new Padding(8,0,5,0);
        sourceValue.Paint+=(s,e)=>Theme.Border(e.Graphics,new RectangleF(.5f,.5f,sourceValue.Width-1,sourceValue.Height-1),5,Theme.Line);
        folderValue.Paint+=(s,e)=>Theme.Border(e.Graphics,new RectangleF(.5f,.5f,folderValue.Width-1,folderValue.Height-1),5,Theme.Line);
        logCard.Controls.AddRange(new Control[]{logToggle,log});logToggle.Font=new Font("Segoe UI",12,FontStyle.Bold);logToggle.TitleBar=false;
        log.Multiline=true;log.ReadOnly=true;log.BorderStyle=BorderStyle.None;log.BackColor=Theme.Inner;log.ForeColor=Theme.Text;log.Font=new Font("Consolas",9);log.DetectUrls=false;log.ScrollBars=RichTextBoxScrollBars.Vertical;log.WordWrap=true;
        actions.Controls.AddRange(new Control[]{status,progress,run,stop});footer.Controls.Add(foot);
        InitGrid();BindDrop(drop);BindDrop(grid);BindDrop(queue);
        top.Paint+=(s,e)=>{using(var p=new Pen(Theme.Line))e.Graphics.DrawLine(p,0,top.Height-1,top.Width,top.Height-1);};
        footer.Paint+=(s,e)=>{using(var p=new Pen(Theme.Line))e.Graphics.DrawLine(p,0,0,footer.Width,0);};
        queue.Paint+=(s,e)=>{using(var p=new Pen(Theme.Line))e.Graphics.DrawLine(p,1,55,queue.Width-2,55);};
        settings.Paint+=(s,e)=>{using(var p=new Pen(Theme.Line))e.Graphics.DrawLine(p,1,55,settings.Width-2,55);};
        add.Click+=(s,e)=>PickFiles();drop.Click+=(s,e)=>PickFiles();
        clear.Click+=(s,e)=>{if(busy)return;grid.Rows.Clear();languageStatus="queue";progress.Fraction=0;progress.Invalidate();UpdateStatus();Write(T("Đã xóa danh sách chờ.","Queue cleared."));};
        vi.Click+=(s,e)=>SetLanguage(false);en.Click+=(s,e)=>SetLanguage(true);
        min.Click+=(s,e)=>WindowState=FormWindowState.Minimized;max.Click+=(s,e)=>ToggleMax();close.Click+=(s,e)=>Close();
        info.Click+=(s,e)=>ShowInfo();
        versionMenu=BuildVersionMenu(versions);ztlMenu=BuildVersionMenu(ztlVersions);target.Click+=(s,e)=>ShowVersions();
        FormClosed+=(s,e)=>{versionMenu.Dispose();ztlMenu.Dispose();tabTimer.Dispose();tip.Dispose();};
        autoFolder.CheckedChanged+=(s,e)=>UpdateFolder();
        browse.Click+=(s,e)=>ChooseFolder();
        openFolder.Click+=(s,e)=>OpenOutputFolder();
        logToggle.Click+=(s,e)=>{logExpanded=!logExpanded;logToggle.Glyph=logExpanded?"chev":"chevr";logToggle.Invalidate();LayoutUI();};
        run.Click+=async(s,e)=>{if(isZtl)await RunZtlBatch();else await RunBatch();};stop.Click+=(s,e)=>Stop();
        FormClosing+=(s,e)=>{if(busy){e.Cancel=true;closingWhenDone=true;Stop();}};
        Resize+=(s,e)=>{if(layoutReady){max.Glyph=WindowState==FormWindowState.Maximized?"restore":"max";max.Invalidate();LayoutUI();}};
        layoutReady=true;ApplyLanguage();LayoutUI();SetBusy(false);
        Shown+=(s,e)=>{try{SetWindowTheme(grid.Handle,"DarkMode_Explorer",null);SetWindowTheme(log.Handle,"DarkMode_Explorer",null);}catch{}};
        Write(T("Sẵn sàng. Thêm project .SPP để bắt đầu.","Ready. Add .SPP projects to begin."));
        if(!File.Exists(engine))Write(T("Không tìm thấy engine. Giải nén toàn bộ ZIP.","Engine missing. Extract the full ZIP."));
    }
    protected override void WndProc(ref Message m){
        const int WM_NCHITTEST=0x0084;
        base.WndProc(ref m);
        if(m.Msg==WM_NCHITTEST && WindowState==FormWindowState.Normal && (int)m.Result==1){
            int packed=unchecked((int)m.LParam.ToInt64());var point=PointToClient(new Point((short)(packed&0xffff),(short)((packed>>16)&0xffff)));
            int edge=7;bool l=point.X<edge,r=point.X>=ClientSize.Width-edge,t=point.Y<edge,b=point.Y>=ClientSize.Height-edge;
            m.Result=(IntPtr)(t&&l?13:t&&r?14:b&&l?16:b&&r?17:l?10:r?11:t?12:b?15:1);
        }
    }
    void LayoutUI(){if(!layoutReady||ClientSize.Width<100||ClientSize.Height<150)return;int W=ClientSize.Width,H=ClientSize.Height,m=16,gap=14,topH=56,footH=34,actionH=74,logH=logExpanded?Math.Max(90,Math.Min(140,H-660)):43;
        At(top,0,0,W,topH);At(footer,0,H-footH,W,footH);At(foot,24,0,W-48,footH);
        At(brand,30,7,48,42);At(title,98,0,275,topH);At(version,382,0,140,topH);
        At(tabs,0,topH+4,W,48);At(sppTab,16,2,218,39);At(ztlTab,240,2,206,39);At(tabNote,465,0,Math.Max(0,W-485-(isZtl?400:0)),44);At(recover,W-396,5,208,34);recover.Visible=isZtl;At(learn,W-184,2,168,39);learn.Visible=isZtl;tabNote.TextAlign=ContentAlignment.MiddleRight;
        int x=W-46;At(close,x,8,38,40);x-=44;At(max,x,8,38,40);x-=44;At(min,x,8,38,40);x-=61;At(info,x,8,42,40);x-=50;At(en,x,10,45,36);x-=48;At(vi,x,10,45,36);
        int actionY=H-footH-gap-actionH;At(actions,m,actionY,W-m*2,actionH);int logY=actionY-gap-logH;At(logCard,m,logY,W-m*2,logH);
        int cardY=tabs.Bottom+10,cardH=Math.Max(300,logY-gap-cardY);int rightW=Math.Max(350,(int)((W-2*m-gap)*.345));int leftW=W-2*m-gap-rightW;
        At(queue,m,cardY,leftW,cardH);At(settings,m+leftW+gap,cardY,rightW,cardH);
        At(queueIcon,22,18,27,27);
        // Reserve independent, non-overlapping rectangles; header can ellipsize before the buttons.
        int clearW=151,addW=142,clearX=leftW-clearW-14,addX=clearX-12-addW;
        At(clear,clearX,10,clearW,37);At(add,addX,10,addW,37);
        At(queueTitle,58,4,Math.Max(0,addX-58-12),50);
        add.BringToFront();clear.BringToFront();
        At(drop,16,70,leftW-32,Math.Min(82,Math.Max(58,(int)(cardH*.19))));At(grid,16,drop.Bottom+16,leftW-32,cardH-drop.Bottom-28);
        At(settingsIcon,20,17,26,26);At(settingsTitle,54,4,rightW-70,50);
        int lx=20,fieldX=Math.Max(118,(int)(rightW*.36)),fw=rightW-fieldX-18;
        int contentH=Math.Max(262,cardH-64),step=Math.Max(32,Math.Min(40,(contentH-25)/7));
        int y=65;At(sourceLabel,lx,y,fieldX-lx-5,35);At(sourceValue,fieldX,y,fw,35);
        y+=step;At(down,fieldX+(fw-25)/2,y+1,25,25);y+=step-5;
        At(targetLabel,lx,y,fieldX-lx-5,35);At(target,fieldX,y,fw,35);y+=step;
        At(autoFolder,lx,y,rightW-40,32);y+=step;At(reports,lx,y,rightW-40,32);y+=step+3;
        At(folderLabel,lx,y,rightW-40,23);y+=25;At(folderValue,lx,y,rightW-128,34);At(browse,rightW-102,y,38,34);At(openFolder,rightW-57,y,38,34);
        At(supportNote,lx,y+39,rightW-40,Math.Max(0,Math.Min(42,cardH-y-46)));supportNote.Visible=isZtl&&supportNote.Height>=22;
        At(logToggle,12,7,Math.Min(190,logCard.Width-24),34);At(log,23,48,logCard.Width-46,logCard.Height-58);log.Visible=logExpanded;
        int stopW=126,runW=222;At(stop,actions.Width-stopW-12,11,stopW,52);At(run,stop.Left-runW-13,11,runW,52);
        int statusW=Math.Min(220,Math.Max(158,actions.Width/6));At(status,20,0,statusW,actionH);At(progress,status.Right+12,0,Math.Max(30,run.Left-status.Right-30),actionH);
        ResizeGrid();
    }
    void InitGrid(){
        grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;grid.AllowUserToResizeColumns=false;grid.ReadOnly=true;grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.AutoGenerateColumns=false;grid.BackgroundColor=Theme.Inner;grid.BorderStyle=BorderStyle.FixedSingle;grid.GridColor=Theme.Line;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.Single;grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersHeight=37;grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.RowTemplate.Height=41;
        grid.Font=new Font("Segoe UI",10);grid.DefaultCellStyle.BackColor=Theme.Inner;grid.DefaultCellStyle.ForeColor=Theme.Text;grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(39,57,57);grid.DefaultCellStyle.SelectionForeColor=Theme.Text;grid.DefaultCellStyle.Padding=new Padding(8,0,3,0);
        grid.ColumnHeadersDefaultCellStyle.BackColor=Theme.Field;grid.ColumnHeadersDefaultCellStyle.ForeColor=Theme.Text;grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Theme.Field;grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=Theme.Text;grid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",10,FontStyle.Bold);grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(8,0,2,0);
        foreach(string key in new[]{"file","size","source","state","delete"})grid.Columns.Add(new DataGridViewTextBoxColumn{Name=key,HeaderText="",SortMode=DataGridViewColumnSortMode.NotSortable,ReadOnly=true});
        grid.CellPainting+=PaintCell;grid.CellMouseEnter+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex==4){hoverDelete=e.RowIndex;grid.Cursor=busy?Cursors.Default:Cursors.Hand;grid.InvalidateCell(4,e.RowIndex);}};
        grid.CellMouseLeave+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex==4){hoverDelete=-1;grid.Cursor=Cursors.Default;grid.InvalidateCell(4,e.RowIndex);}};
        grid.CellClick+=(s,e)=>{if(!busy&&e.RowIndex>=0&&e.ColumnIndex==4){var p=(Project)grid.Rows[e.RowIndex].Tag;grid.Rows.RemoveAt(e.RowIndex);hoverDelete=-1;languageStatus="queue";UpdateStatus();Write(T("Đã bỏ khỏi danh sách: ","Removed from queue: ")+Path.GetFileName(p.Path));}};
        grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex!=4){var p=(Project)grid.Rows[e.RowIndex].Tag;if(!String.IsNullOrEmpty(p.Output)&&File.Exists(p.Output))OpenExplorer(Path.GetDirectoryName(p.Output));}};
        grid.KeyDown+=(s,e)=>{if(!busy&&e.KeyCode==Keys.Delete&&grid.CurrentCell!=null){int i=grid.CurrentCell.RowIndex;if(i>=0){grid.Rows.RemoveAt(i);languageStatus="queue";UpdateStatus();e.Handled=true;}}};
    }
    void ResizeGrid(){if(grid.Columns.Count!=5||grid.Width<250)return;int w=grid.ClientSize.Width-2-SystemInformation.VerticalScrollBarWidth;grid.Columns[4].Width=52;int rest=w-52;grid.Columns[0].Width=Math.Max(120,(int)(rest*.39));grid.Columns[1].Width=Math.Max(80,(int)(rest*.19));grid.Columns[2].Width=Math.Max(70,(int)(rest*.17));grid.Columns[3].Width=Math.Max(90,rest-grid.Columns[0].Width-grid.Columns[1].Width-grid.Columns[2].Width);}
    void PaintCell(object sender,DataGridViewCellPaintingEventArgs e){
        if(e.RowIndex<0||e.ColumnIndex<0)return;if(e.ColumnIndex!=0&&e.ColumnIndex!=3&&e.ColumnIndex!=4)return;
        e.PaintBackground(e.ClipBounds,true);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var r=e.CellBounds;var p=grid.Rows[e.RowIndex].Tag as Project;if(p==null)return;
        if(e.ColumnIndex==0){Theme.Icon(g,isZtl?"zb":"pt",new RectangleF(r.X+13,r.Y+(r.Height-25)/2f,25,25),Theme.Mint);TextRenderer.DrawText(g,Convert.ToString(e.FormattedValue),grid.Font,new Rectangle(r.X+46,r.Y,Math.Max(0,r.Width-49),r.Height),Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);}
        if(e.ColumnIndex==3){string icon=p.State=="failed"||p.State=="stopped"?"x":p.State=="packing"||p.State=="building"||(p.State=="experimental"||p.State=="recovery"||p.State=="forced")?"clock":p.State=="skipped"?"minus":"check";Color ink=p.State=="failed"||p.State=="stopped"?Theme.Red:p.State=="skipped"?Theme.Dim:(p.State=="experimental"||p.State=="recovery"||p.State=="forced")?Color.FromArgb(245,185,90):Theme.Mint;Theme.Icon(g,icon,new RectangleF(r.X+8,r.Y+(r.Height-20)/2f,20,20),ink);TextRenderer.DrawText(g,StatusText(p.State),grid.Font,new Rectangle(r.X+34,r.Y,Math.Max(0,r.Width-36),r.Height),p.State=="failed"?Theme.Red:Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);}
        if(e.ColumnIndex==4){var box=new RectangleF(r.X+(r.Width-28)/2f,r.Y+(r.Height-28)/2f,28,28);Color c=busy?Theme.Dim:Theme.Red;Theme.Fill(g,box,5,hoverDelete==e.RowIndex&&!busy?Color.FromArgb(75,40,43):Theme.Field);Theme.Border(g,box,5,c,1.5f);Theme.Icon(g,"x",new RectangleF(box.X+6,box.Y+6,16,16),c);}
        e.Paint(e.ClipBounds,DataGridViewPaintParts.Border);e.Handled=true;
    }
    string StatusText(string s){switch(s){case "packing":return T("Phân tích","Analysing");case "building":return T("Đang chuyển","Converting");case "done":return T("Đã xuất","Exported");case "forced":return T("Cần kiểm tra","Unverified");case "recovery":return T("Phục hồi","Recovery");case "experimental":return T("Cần test","Verify");case "failed":return T("Lỗi","Failed");case "skipped":return T("Bỏ qua","Skipped");case "stopped":return T("Đã dừng","Stopped");default:return T("Sẵn sàng","Ready");}}
    void RefreshRow(DataGridViewRow row){var p=(Project)row.Tag;row.Cells[0].Value=Path.GetFileName(p.Path);row.Cells[1].Value=(p.Bytes/1048576.0).ToString("N1")+" MB";row.Cells[2].Value=String.IsNullOrEmpty(p.Source)?"—":p.Source;row.Cells[3].Value=StatusText(p.State);row.Cells[0].ToolTipText=p.Path;row.Cells[3].ToolTipText=(p.State=="done"||(p.State=="experimental"||p.State=="recovery"||p.State=="forced"))?T("Đã xuất. Hãy mở bằng "+AppName+" đích để kiểm tra. Nhấp đúp để mở thư mục.","Exported. Verify in target "+AppName+". Double-click to open folder.")+"\n"+p.Output:StatusText(p.State);row.Cells[4].ToolTipText=T("Bỏ file khỏi danh sách, không xóa bản gốc","Remove from queue, keep original");grid.InvalidateRow(row.Index);}
    void PickFiles(){if(busy)return;string ext="."+Format.ToLowerInvariant();using(var d=new OpenFileDialog{Filter=AppName+" (*"+ext+")|*"+ext,Multiselect=true,Title=T("Chọn file "+AppName,"Select "+AppName+" files")})if(d.ShowDialog(this)==DialogResult.OK)AddFiles(d.FileNames);}
    void BindDrop(Control c){c.AllowDrop=true;c.DragEnter+=(s,e)=>{bool valid=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop);e.Effect=valid?DragDropEffects.Copy:DragDropEffects.None;drop.Hot=valid;drop.Invalidate();};c.DragLeave+=(s,e)=>{drop.Hot=false;drop.Invalidate();};c.DragDrop+=(s,e)=>{drop.Hot=false;drop.Invalidate();if(!busy&&e.Data.GetDataPresent(DataFormats.FileDrop))AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));};}
    void AddFiles(string[] paths){if(busy)return;int count=0;foreach(string p in paths){try{var path=Path.GetFullPath(p);if(!File.Exists(path)||!String.Equals(Path.GetExtension(path),"."+Format,StringComparison.OrdinalIgnoreCase))continue;bool exists=false;foreach(DataGridViewRow row in grid.Rows)if(String.Equals(((Project)row.Tag).Path,path,StringComparison.OrdinalIgnoreCase)){exists=true;break;}if(exists)continue;var proj=new Project{Path=path,Bytes=new FileInfo(path).Length};if(isZtl){try{int y=ZtlEngine.Detect(path);proj.Source=y==0?"?":y.ToString();}catch{proj.Source="?";}}int i=grid.Rows.Add();grid.Rows[i].Tag=proj;RefreshRow(grid.Rows[i]);count++;}catch(Exception ex){Write(ex.Message);}}grid.ClearSelection();languageStatus="queue";progress.Fraction=0;progress.Invalidate();UpdateStatus();if(count>0)Write(T("Đã tải "+count+" file vào danh sách.","Added "+count+" file(s) to the queue."));}
    ContextMenuStrip BuildVersionMenu(string[] items){
        // Keep the popup alive for the lifetime of the form; WinForms may raise item Click
        // after Closed. Disposing in Closed can interrupt native menu teardown and selection.
        var menu=new ContextMenuStrip{BackColor=Theme.Field,ForeColor=Theme.Text,ShowImageMargin=false,ShowCheckMargin=true,Renderer=new ToolStripProfessionalRenderer(new DarkColorTable()),Font=new Font("Segoe UI",11)};
        foreach(string v in items){
            var item=new ToolStripMenuItem(v){Tag=v,ForeColor=Theme.Text,AutoSize=false,Size=new Size(184,34)};
            item.Click+=(s,e)=>{if(!busy){target.Text=(string)((ToolStripMenuItem)s).Tag;target.Invalidate();}};
            menu.Items.Add(item);
        }
        menu.Opening+=(s,e)=>{if(busy){e.Cancel=true;return;}foreach(ToolStripMenuItem item in menu.Items){bool selected=(string)item.Tag==target.Text;item.Checked=selected;item.ForeColor=selected?Theme.Mint:Theme.Text;item.Size=new Size(Math.Max(165,target.Width-6),34);}};
        return menu;
    }
    void ShowVersions(){
        var menu=isZtl?ztlMenu:versionMenu;if(busy||menu==null||menu.IsDisposed)return;
        if(menu.Visible){menu.Close();return;}
        menu.Show(target,new Point(0,target.Height+3));
    }
    sealed class DarkColorTable:ProfessionalColorTable{public override Color MenuBorder{get{return Theme.Line;}}public override Color ToolStripDropDownBackground{get{return Theme.Field;}}public override Color MenuItemSelected{get{return Color.FromArgb(48,72,65);}}public override Color MenuItemBorder{get{return Theme.Mint;}}public override Color MenuItemSelectedGradientBegin{get{return Color.FromArgb(48,72,65);}}public override Color MenuItemSelectedGradientEnd{get{return Color.FromArgb(48,72,65);}}}
    void ChooseFolder(){if(busy||autoFolder.Checked)return;using(var d=new FolderBrowserDialog{Description=T("Chọn thư mục xuất","Select output folder"),SelectedPath=Directory.Exists(outDir)?outDir:""})if(d.ShowDialog(this)==DialogResult.OK){outDir=d.SelectedPath;UpdateFolder();}}
    void OpenExplorer(string p){try{if(Directory.Exists(p))Process.Start("explorer.exe",Quote(p));else Message(T("Chưa có thư mục để mở.","No folder to open."));}catch(Exception ex){Message(ex.Message);}}
    void OpenOutputFolder(){string p=outDir;if(autoFolder.Checked){DataGridViewRow row=grid.CurrentRow??(grid.Rows.Count>0?grid.Rows[0]:null);if(row!=null){var pr=(Project)row.Tag;p=Path.GetDirectoryName(String.IsNullOrEmpty(pr.Output)?pr.Path:pr.Output);}}OpenExplorer(p);}
    void UpdateFolder(){browse.Enabled=!busy&&!autoFolder.Checked;folderValue.Text=autoFolder.Checked?T("Cùng thư mục với file nguồn","Same folder as source"):String.IsNullOrEmpty(outDir)?T("Chọn thư mục xuất…","Select output folder…"):outDir;tip.SetToolTip(folderValue,folderValue.Text);}
    void SetLanguage(bool value){if(english==value)return;english=value;try{Directory.CreateDirectory(Path.GetDirectoryName(pref));File.WriteAllText(pref,english?"EN":"VN");}catch{}ApplyLanguage();}
    void ApplyLanguage(){
        vi.Selected=!english;en.Selected=english;vi.Outline=!english;en.Outline=english;vi.Invalidate();en.Invalidate();
        sppTab.Selected=!isZtl;ztlTab.Selected=isZtl;sppTab.Invalidate();ztlTab.Invalidate();
        queueTitle.Text=isZtl?T("Danh sách ZTL","ZTL queue"):T("Danh sách project","Project queue");
        recover.Text=T("Ưu tiên xuất","Best effort");tip.SetToolTip(recover,T("2021–2027 → 2020. Tự thử phục hồi để giữ Mesh chính. Có thể mất chi tiết, layer, map hoặc tên SubTool.","2021–2027 → 2020. Try to recover primary meshes. May lose details, layers, maps or names."));learn.Text=T("Học cấu trúc","Smart Learning");tip.SetToolTip(learn,T("Học từ cặp ZTL native 2020 và bản mới cùng model","Learn from matching native 2020 and newer ZTL files"));run.Text="CONVERT "+Format;tabNote.Text=isZtl?T("ZTL  ·  v0.10.1 Beta","ZTL  ·  v0.10.1 Beta"):T("SPP  ·  Substance 3D Painter","SPP  ·  Substance 3D Painter");
        supportNote.Text=T("2021–2027 → 2020 · 2024–26 thử nghiệm","2021–2027 → 2020 · 2024–26 experimental");settingsTitle.Text=T("Chuyển đổi","Conversion");add.Text=T("Thêm file","Add files");clear.Text=T("Xóa tất cả","Clear all");
        drop.Prompt=T("Kéo thả file ."+Format+" vào đây","Drag and drop ."+Format+" files here");drop.Invalidate();
        sourceLabel.Text=T("Bản gốc","Source");sourceValue.Text=T("Tự động nhận diện","Auto detect");targetLabel.Text=T("Phiên bản đích","Target version");
        autoFolder.Text=T("Lưu cạnh file gốc","Save beside original");reports.Text=T("Báo cáo tương thích","Compatibility report");folderLabel.Text=T("Thư mục xuất","Output folder");logToggle.Text=T("Nhật ký xử lý","Processing log");stop.Text=T("Dừng","Stop");foot.Text=T("●   Offline  ·  Không ghi đè file gốc","●   Offline  ·  Originals are never overwritten");
        grid.Columns[0].HeaderText=isZtl?T("Tên file","File name"):T("Tên project","Project name");grid.Columns[1].HeaderText=T("Dung lượng","Size");grid.Columns[2].HeaderText=T("Bản gốc","Source");grid.Columns[3].HeaderText=T("Trạng thái","Status");
        foreach(DataGridViewRow r in grid.Rows)RefreshRow(r);
        foreach(var pair in new[]{Tuple.Create((Control)add,T("Thêm file ."+Format,"Add ."+Format+" files")),Tuple.Create((Control)clear,T("Bỏ tất cả khỏi danh sách","Remove all from queue")),Tuple.Create((Control)browse,T("Chọn thư mục xuất","Choose output folder")),Tuple.Create((Control)openFolder,T("Mở thư mục xuất","Open output folder")),Tuple.Create((Control)target,(isZtl?T("Đích 2024–2026 dùng file định dạng 2023 (chưa xác minh).","Targets 2024–2026 use a 2023 file (unverified)."):T("Chọn phiên bản "+AppName+" đích","Select target "+AppName+" version"))),Tuple.Create((Control)info,T("Hướng dẫn và phiên bản","Help and version")),Tuple.Create((Control)vi,"Tiếng Việt"),Tuple.Create((Control)en,"English"),Tuple.Create((Control)min,T("Thu nhỏ","Minimize")),Tuple.Create((Control)max,T("Phóng to / khôi phục","Maximize / restore")),Tuple.Create((Control)close,T("Đóng","Close")),Tuple.Create((Control)run,T("Bắt đầu chuyển đổi an toàn","Start conversion")),Tuple.Create((Control)stop,T("Dừng xử lý","Stop processing"))}){tip.SetToolTip(pair.Item1,pair.Item2);pair.Item1.AccessibleName=pair.Item2;}
        UpdateFolder();UpdateStatus();LayoutUI();
    }
    void UpdateStatus(){string s;if(languageStatus=="working")s=T("Đang xử lý ","Processing ")+(Math.Min(done+1,grid.Rows.Count))+"/"+grid.Rows.Count;else if(languageStatus=="stopping")s=T("Đang dừng…","Stopping…");else if(languageStatus=="finished")s=T("Xuất ","Exported ")+ok+" · "+T("Lỗi ","Failed ")+failed+" · "+T("Bỏ ","Skipped ")+skipped;else s=grid.Rows.Count+" "+(isZtl?T("file đang chờ","file(s) queued"):T("project đang chờ","project(s) queued"));status.Text=s;tip.SetToolTip(status,s+(String.IsNullOrEmpty(currentName)?"":"\n"+currentName));}
    void Write(string s){WriteLog(s,Theme.Text);}
    void WriteLog(string s,Color ink){
        if(String.IsNullOrWhiteSpace(s))return;
        // Trim old entries in place so the surviving warnings retain their color.
        if(log.TextLength>180000){
            int cut=log.TextLength-100000;
            int end=log.Text.IndexOf('\n',cut);
            log.Select(0,end<0?cut:end+1);
            log.SelectedText=String.Empty;
        }
        log.Select(log.TextLength,0);
        log.SelectionColor=ink;
        log.SelectedText=DateTime.Now.ToString("HH:mm:ss")+"  •  "+s.TrimEnd()+Environment.NewLine;
        log.Select(log.TextLength,0);
        log.SelectionColor=Theme.Text;
        log.ScrollToCaret();
    }
    void SetBusy(bool b){busy=b;recover.Enabled=learn.Enabled=!b;add.Enabled=clear.Enabled=target.Enabled=autoFolder.Enabled=reports.Enabled=run.Enabled=sppTab.Enabled=ztlTab.Enabled=!b;drop.Busy=b;drop.Invalidate();stop.Enabled=b;grid.Invalidate();progress.SetRunning(b);UpdateFolder();}
    void Stop(){if(!busy)return;cancelled=true;stop.Enabled=false;languageStatus="stopping";UpdateStatus();lock(processLock){try{if(active!=null&&!active.HasExited)active.Kill();}catch{}}}
    async Task LearnPair(){
        if(busy||!isZtl)return;
        if(!Prompt(T("Chọn hai file ZTL cùng model, được lưu trực tiếp trong ZBrush. Bản cũ 2020 phải là bản native, không phải file do converter xuất. Tool chỉ học quy tắc metadata nếu dữ liệu con khớp byte và không thay đổi geometry. Tiếp tục?","Select two ZTL files of the same model saved directly in ZBrush. The 2020 file must be native, not converter output. Only matching child data and zero-only metadata changes are learned. Continue?"),T("Học cấu trúc","Smart Learning"),true))return;
        string newer,older;
        using(var d=new OpenFileDialog{Filter="ZBrush Tool (*.ztl)|*.ztl",Title=T("Chọn ZTL native bản mới","Select newer native ZTL")}){if(d.ShowDialog(this)!=DialogResult.OK)return;newer=d.FileName;}
        using(var d=new OpenFileDialog{Filter="ZBrush Tool (*.ztl)|*.ztl",Title=T("Chọn ZTL native 2020 cùng model","Select matching native 2020 ZTL")}){if(d.ShowDialog(this)!=DialogResult.OK)return;older=d.FileName;}
        cancelled=false;closingWhenDone=false;SetBusy(true);Write(T("Đang đối chiếu cặp native…","Comparing native pair…"));
        try{string result=await Task.Run(()=>ZtlEngine.LearnNativePair(newer,older,()=>cancelled));Write(result);Message(result+"\n"+T("Quy tắc đã lưu offline; vẫn cần kiểm tra file xuất trong ZBrush.","Rules saved offline; verify converted files in ZBrush."),T("Học cấu trúc","Smart Learning"));}
        catch(OperationCanceledException){Write(T("Đã dừng học.","Learning cancelled."));}
        catch(Exception ex){Write(ex.Message);Message(ex.Message);}
        finally{SetBusy(false);if(closingWhenDone)BeginInvoke((Action)(()=>Close()));}
    }
    void ShowInfo(){Message(isZtl?
        T("Smart 3D Converter v0.10.1 Beta — ZTL\n\n1. Thêm file ZTL, chọn bản đích 2020–2026.\n2. Chọn thư mục xuất và bấm CONVERT ZTL.\n3. Mở bản sao trong ZBrush đích, kiểm tra model, SubTool và các tính năng.\n\nƯu tiên xuất (2021–2027 → 2020) tự thử phục hồi để giữ Mesh chính. Bản _UNVERIFIED có thể thiếu chi tiết hình học, layer hoặc tên. File _RECOVERY có thể thiếu map, mesh lồng và phần mở rộng chưa nhận diện. Xem nhật ký. Không cần học trước.\n\nNút Học cấu trúc: chọn cặp ZTL native cùng model (bản mới và 2020). Quy tắc metadata được lưu offline, không tự sửa mesh chưa rõ.\n\nNguồn 2024–2026 chỉ hỗ trợ đích 2020, đang thử nghiệm trên dữ liệu mô phỏng. Đích 2024–2026 dùng file định dạng 2023, không phải native; cần test. Không hỗ trợ ZPR. Bật báo cáo nếu muốn xem chi tiết. Không ghi đè file gốc. Hạ cấp có thể mất tính năng mới. Không liên kết Maxon.",
        "Smart 3D Converter v0.10.1 Beta — ZTL\n\n1. Add ZTL files; select target 2020–2026.\n2. Choose output folder and click CONVERT ZTL.\n3. Open copies in target ZBrush and check model, SubTools and features.\n\nBest effort (2021–2027 → 2020) tries to preserve the primary meshes. Check each _UNVERIFIED copy. It may lose mesh detail, layers, names, secondary maps, nested meshes or unknown extensions. Check the log. No training required.\n\nSmart Learning: select a matching newer native ZTL and native 2020 ZTL. Proven metadata rules are stored offline; unknown mesh roles are never guessed.\n\nSources 2024–2026 only support target 2020. Tested on simulations only. Targets 2024–2026 export 2023-format files, not native; verify in ZBrush. ZPR is unsupported. Enable Compatibility report for details. Originals are never overwritten. Downgrades may lose newer features. Not affiliated with Maxon."):
        T("Smart 3D Converter v0.10.1 Beta — SPP\n\n1. Kéo thả file SPP vào danh sách.\n2. Chọn phiên bản đích và thư mục xuất.\n3. Bấm CONVERT SPP. Cảnh báo tương thích hiện màu đỏ trong nhật ký, tool tự tiếp tục.\n4. Kiểm tra bản sao trong Painter đích.\n\nFile nguồn không bị ghi đè. Hạ cấp có thể mất tính năng mới.\nEngine Universal SPP v0.1.17 (MIT). Không liên kết với Adobe.",
        "Smart 3D Converter v0.10.1 Beta — SPP\n\n1. Drag .SPP projects into queue.\n2. Select target version and output folder.\n3. Click CONVERT SPP. Compatibility warnings appear in red in the log and conversion continues automatically.\n4. Verify copies in target Painter.\n\nOriginals are never overwritten. Downgrades may lose newer features.\nUniversal SPP engine v0.1.17 (MIT). Not affiliated with Adobe."),T("Hướng dẫn","Help"));}
    void SwitchTab(bool ztl){
        if(busy||ztl==isZtl)return;
        versionMenu.Close();ztlMenu.Close();
        TabState old=isZtl?ztlState:sppState,next=ztl?ztlState:sppState;
        old.Projects.Clear();foreach(DataGridViewRow row in grid.Rows)old.Projects.Add((Project)row.Tag);
        old.Target=target.Text;old.Dir=outDir;old.Log=log.Rtf;old.Status=languageStatus;
        old.Beside=autoFolder.Checked;old.Report=reports.Checked;old.Expanded=logExpanded;
        old.Ok=ok;old.Failed=failed;old.Skipped=skipped;old.Done=done;old.Fraction=progress.Fraction;
        SuspendLayout();
        try{
            grid.Rows.Clear();isZtl=ztl;hoverDelete=-1;drop.Hot=false;target.Text=next.Target;
            outDir=next.Dir;autoFolder.Checked=next.Beside;reports.Checked=next.Report;logExpanded=next.Expanded;
            logToggle.Glyph=logExpanded?"chev":"chevr";
            if(String.IsNullOrEmpty(next.Log))log.Clear();else log.Rtf=next.Log;languageStatus=next.Status;ok=next.Ok;failed=next.Failed;skipped=next.Skipped;done=next.Done;progress.Fraction=next.Fraction;
            currentName="";foreach(var p in next.Projects){int i=grid.Rows.Add();grid.Rows[i].Tag=p;RefreshRow(grid.Rows[i]);}
            grid.ClearSelection();ApplyLanguage();SetBusy(false);
            if(log.TextLength==0)Write(T("Sẵn sàng. Thêm file ."+Format+" để bắt đầu.","Ready. Add ."+Format+" files to begin."));
            log.SelectionStart=log.TextLength;log.ScrollToCaret();progress.Invalidate();tabTimer.Start();
        }finally{ResumeLayout(true);}
    }
    void Message(string text,string heading=null){Prompt(text,heading??"Smart 3D Converter",false);}
    bool Prompt(string text,string heading,bool confirm){
        using(var d=new Form{Text=heading,BackColor=Theme.Bg,ForeColor=Theme.Text,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(580,confirm?265:315),Font=new Font("Segoe UI",10)}){
            var label=LabelOf(heading,15,true,confirm?Theme.Red:Theme.Mint);At(label,20,10,540,38);d.Controls.Add(label);
            var body=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Theme.Inner,ForeColor=Theme.Text,Font=new Font("Segoe UI",10),ScrollBars=ScrollBars.Vertical,Text=text};At(body,20,55,540,d.ClientSize.Height-118);d.Controls.Add(body);
            bool yes=false;var accept=new ProButton(confirm?T("Tiếp tục","Continue"):"OK"){Primary=true};At(accept,confirm?278:424,d.ClientSize.Height-49,136,36);accept.Click+=(s,e)=>{yes=true;d.Close();};d.Controls.Add(accept);
            if(confirm){var cancel=new ProButton(T("Bỏ qua","Skip")){Danger=true};At(cancel,424,d.ClientSize.Height-49,136,36);cancel.Click+=(s,e)=>d.Close();d.Controls.Add(cancel);}
            d.ShowDialog(this);return yes;
        }
    }
    static string Quote(string arg){
        var b=new StringBuilder();b.Append('"');int slashes=0;
        foreach(char c in arg){if(c=='\\'){slashes++;continue;}if(c=='"'){b.Append('\\',slashes*2+1);b.Append('"');slashes=0;}else{b.Append('\\',slashes);slashes=0;b.Append(c);}}
        b.Append('\\',slashes*2);b.Append('"');return b.ToString();
    }
    Result Exec(string args){if(cancelled)throw new OperationCanceledException();var stdout=new StringBuilder();var stderr=new StringBuilder();using(var p=new Process()){
        p.StartInfo=new ProcessStartInfo(engine,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(engine),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};p.StartInfo.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
        p.OutputDataReceived+=(s,e)=>{if(e.Data!=null)stdout.AppendLine(e.Data);};p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)stderr.AppendLine(e.Data);};
        lock(processLock){if(cancelled)throw new OperationCanceledException();p.Start();active=p;}try{p.BeginOutputReadLine();p.BeginErrorReadLine();p.WaitForExit();if(cancelled)throw new OperationCanceledException();return new Result{Code=p.ExitCode,Out=stdout.ToString(),Err=stderr.ToString()};}finally{lock(processLock){active=null;}}
    }}
    async Task<Result> InvokeEngine(string a){var r=await Task.Run(()=>Exec(a));if(r.Code!=0){Write(r.Out);Write(r.Err);throw new Exception(T("Engine báo lỗi","Engine error")+" (exit "+r.Code+").");}if(!String.IsNullOrWhiteSpace(r.Err))Write(r.Err);return r;}
    string FreshPath(string dir,string name,string ext){string p=Path.Combine(dir,name+ext);int i=2;while(File.Exists(p)||Directory.Exists(p)||File.Exists(p+".report.json"))p=Path.Combine(dir,name+"_"+(i++)+ext);return p;}
    static string Val(Dictionary<string,object>d,string k){object v;return d.TryGetValue(k,out v)?Convert.ToString(v):"";}
    static bool Yes(Dictionary<string,object>d,string k){object v;return d.TryGetValue(k,out v)&&v is bool&&(bool)v;}
    static bool HasHdfSignature(string path){byte[] sig={137,72,68,70,13,10,26,10};using(var fs=File.OpenRead(path)){for(long offset=0;offset+8<=fs.Length&&offset<=16*1024*1024;offset=offset==0?512:offset*2){fs.Position=offset;var buf=new byte[8];if(fs.Read(buf,0,8)!=8)break;bool same=true;for(int i=0;i<8;i++)if(buf[i]!=sig[i])same=false;if(same)return true;}}return false;}
    static void DeleteTemp(string p){if(!String.IsNullOrEmpty(p))try{File.Delete(p);}catch{}}
    void SaveZtlDiagnostic(Project p,int requested,string dir,InvalidDataException error){
        try{
            var data=new Dictionary<string,object>{
                {"tool_version","0.10.1 Beta"},{"source_file",Path.GetFileName(p.Path)},{"detected_source",p.Source},
                {"requested_target",requested},{"error",error.Message},{"conversion_completed",false},
                {"diagnostic",error.Data["ZTL_DIAGNOSTIC"]}
            };
            string result=FreshPath(dir,Path.GetFileNameWithoutExtension(p.Path)+"_ZTL_DIAGNOSTIC",".json");
            var json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue}.Serialize(data);
            using(var fs=new FileStream(result,FileMode.CreateNew)){var bytes=Encoding.UTF8.GetBytes(json);fs.Write(bytes,0,bytes.Length);}
            Write(T("Báo cáo chẩn đoán: ","Diagnostic report: ")+result);
        }catch(Exception ex){Write(T("Không lưu được chẩn đoán: ","Could not save diagnostic: ")+ex.Message);}
    }
    async Task RunZtlBatch(){
        if(busy)return;
        if(grid.Rows.Count==0){Message(T("Hãy thêm file .ZTL trước.","Add .ZTL files first."));return;}
        string dest=outDir;int ver=int.Parse(target.Text.Substring(0,4));bool beside=autoFolder.Checked,saveReport=reports.Checked;
        if(!beside&&!Directory.Exists(dest)){Message(T("Chọn thư mục xuất hợp lệ.","Select a valid output folder."));return;}
        cancelled=false;closingWhenDone=false;ok=failed=skipped=done=0;languageStatus="working";progress.Fraction=0;SetBusy(true);UpdateStatus();
        foreach(DataGridViewRow row in grid.Rows){var p=(Project)row.Tag;p.State="ready";p.Output="";RefreshRow(row);}
        try{
            foreach(DataGridViewRow row in grid.Rows){
                if(cancelled)break;var p=(Project)row.Tag;string stage=null;currentName=Path.GetFileName(p.Path);
                p.State="packing";RefreshRow(row);UpdateStatus();Write(T("Đang phân tích: ","Analysing: ")+currentName);
                try{
                    int year=await Task.Run(()=>ZtlEngine.Detect(p.Path));if(cancelled)throw new OperationCanceledException();
                    p.Source=year==0?"?":year.ToString();RefreshRow(row);
                    bool midYear=year>=2024&&year<=2026;
                    if(midYear&&ver!=2020){p.State="skipped";skipped++;Write(T("Nguồn "+year+" chỉ hỗ trợ đích 2020. Hãy chọn 2020.","For "+year+" input, select target 2020."));continue;}
                    if(midYear)Write(T("Thử nghiệm "+year+" → 2020. Cần kiểm tra bản sao trong ZBrush 2020.","Experimental "+year+" → 2020. Verify the copy in ZBrush 2020."));
                    if(!ZtlEngine.CanConvert(year,ver)){p.State="skipped";skipped++;Write(T("Bỏ qua: profile ZTL chưa hỗ trợ hoặc không mới hơn bản đích.","Skipped: unsupported ZTL profile or source not newer than target."));continue;}
                    string dir=beside?Path.GetDirectoryName(p.Path):dest;
                    stage=Path.Combine(dir,".SmartZTL_"+Guid.NewGuid().ToString("N")+".ztl");
                    if(year==2027){
                        Write(T("THỬ NGHIỆM: nguồn 2027. Kiểm tra bản xuất trong ZBrush; chưa xác nhận tương thích.","EXPERIMENTAL: 2027 input. Verify output in ZBrush; runtime compatibility unconfirmed."));
                        if(ver>2023)Write(T("Đích "+ver+" dùng ZTL 2023, không phải định dạng native "+ver+".","Target "+ver+" uses ZTL 2023, not native "+ver+" format."));
                    }
                    p.State="building";RefreshRow(row);Write(T("Đang chuyển đổi: ","Converting: ")+year+" → "+ZtlEngine.ActualTarget(ver));
                    var stageProgress=new Progress<string>(step=>Write(T("Bước chuyển đổi: ","Conversion stage: ")+step));
                    bool tryRecovery=recover.Checked;var report=await Task.Run(()=>ZtlEngine.ConvertFile(p.Path,stage,ver,()=>cancelled,step=>((IProgress<string>)stageProgress).Report(step),tryRecovery));
                    if(cancelled)throw new OperationCanceledException();
                    bool recovered=report.recovery_omissions!=null;bool unverified=report.forced||midYear;string suffix="_v"+report.target+(report.compatibility_bridge?"_for"+report.requested_target:"")+(unverified?"_UNVERIFIED":recovered?"_RECOVERY":report.experimental?"_EXPERIMENTAL":"");
                    string result=FreshPath(dir,Path.GetFileNameWithoutExtension(p.Path)+suffix,".ztl");
                    File.Move(stage,result);stage=null;p.State=unverified?"forced":recovered?"recovery":report.experimental?"experimental":"done";p.Output=result;ok++;
                    var json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue}.Serialize(report);
                    if(unverified){
                        Write(T("CẦN KIỂM TRA • Có thể mất chi tiết hoặc không mở được. Hãy mở riêng bản sao.","UNVERIFIED • Details may be lost or the file may fail to load. Test separately."));
                    }
                    if(recovered){
                        Write(T("PHỤC HỒI • Các phần đã lược bỏ theo thứ tự khối trong file nguồn","RECOVERY • Omissions by source record order"));
                        foreach(string item in report.recovery_omissions)Write(item);
                        Write(T("Đã đối chiếu 5 khối cơ bản của từng Mesh với nguồn. Kiểm tra lại map và hình dáng.","Five base records per mesh matched the source. Check maps and geometry."));
                    }else Write(T("Đã kiểm tra cấu trúc bản xuất.","Output structure checked."));if(report.experimental)Write(T("Cần mở file để xác nhận model và SubTool.","Open the file to confirm model and SubTools."));Write("OUTPUT: "+result);Write(T("Số nhóm mesh theo từng bước: ","Mesh groups by stage: ")+String.Join(" · ",report.stages.ConvertAll(st=>st.source+"→"+st.target+": "+st.mesh_groups)));
                    if(saveReport){try{using(var fs=new FileStream(result+".report.json",FileMode.CreateNew)){byte[] bytes=Encoding.UTF8.GetBytes(json);fs.Write(bytes,0,bytes.Length);}Write(T("Báo cáo: ","Report: ")+result+".report.json");}catch(Exception ex){Write(T("Không lưu được báo cáo: ","Report save failed: ")+ex.Message);}}
                }catch(OperationCanceledException){p.State="stopped";break;}
                catch(InvalidDataException ex){p.State="failed";failed++;Write(T("Định dạng hoặc cấu trúc chưa hỗ trợ: ","Unsupported format or structure: ")+ex.Message);var diag=ex.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;if(diag!=null&&diag.ContainsKey("adaptive_unknown_profile_count"))Write(T("Số profile Mesh chưa hỗ trợ: ","Unsupported mesh profiles: ")+diag["adaptive_unknown_profile_count"]);if(saveReport)SaveZtlDiagnostic(p,ver,beside?Path.GetDirectoryName(p.Path):dest,ex);}
                catch(Exception ex){p.State="failed";failed++;Write("ERROR: "+ex.Message);}
                finally{DeleteTemp(stage);RefreshRow(row);if(p.State!="stopped")done++;progress.Fraction=(float)done/Math.Max(1,grid.Rows.Count);progress.Invalidate();}
            }
        }finally{
            SetBusy(false);languageStatus="finished";currentName="";UpdateStatus();
            Write((cancelled?T("Đã dừng","Stopped"):T("Hoàn tất","Finished"))+" · "+status.Text+" — "+T("Kiểm tra bản sao trong ZBrush đích.","Verify exported copies in target ZBrush."));
            if(closingWhenDone)BeginInvoke((Action)(()=>Close()));
        }
    }
    async Task RunBatch(){
        if(busy)return;if(grid.Rows.Count==0){Message(T("Hãy thêm file .SPP trước.","Add .SPP files first."));return;}if(!File.Exists(engine)){Message(T("Thiếu engine/uspp_tool.exe.","Missing engine/uspp_tool.exe."));return;}
        string dest=outDir,ver=target.Text;bool beside=autoFolder.Checked,saveReport=reports.Checked;if(!beside&&!Directory.Exists(dest)){Message(T("Chọn thư mục xuất hợp lệ.","Select a valid output folder."));return;}
        cancelled=false;closingWhenDone=false;ok=failed=skipped=done=0;languageStatus="working";progress.Fraction=0;SetBusy(true);UpdateStatus();
        foreach(DataGridViewRow r in grid.Rows){var p=(Project)r.Tag;p.State="ready";p.Output="";RefreshRow(r);}
        try{foreach(DataGridViewRow row in grid.Rows){
            if(cancelled)break;var p=(Project)row.Tag;string src=p.Path,tmp=Path.Combine(Path.GetTempPath(),"SmartSPP_"+Guid.NewGuid().ToString("N")+".uspp"),stage=null;currentName=Path.GetFileName(src);p.State="packing";RefreshRow(row);UpdateStatus();Write(T("Đang phân tích: ","Analysing: ")+currentName);
            try{
                var packed=await InvokeEngine("pack "+Quote(src)+" -o "+Quote(tmp));Write(packed.Out);
                var plan=await InvokeEngine("plan --uspp "+Quote(tmp)+" --target "+Quote(ver));
                var data=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue}.Deserialize<Dictionary<string,object>>(plan.Out);
                p.Source=Val(data,"source_revision");if(p.Source=="")p.Source=Val(data,"source_version");RefreshRow(row);Write(T("Phát hiện bản gốc: ","Source detected: ")+p.Source);Write(plan.Out);
                if(!Yes(data,"supported")||Val(data,"direction")!="downgrade"){p.State="skipped";skipped++;Write(T("Không có đường hạ cấp phù hợp.","No supported downgrade path."));continue;}
                if(Yes(data,"lossy")||Yes(data,"raster_required")){
                    WriteLog(T("Cảnh báo tương thích","Compatibility warning")+" • "+currentName+" ("+p.Source+" → "+ver+") • "+
                        T("Có thể mất dữ liệu chỉnh sửa hoặc thiếu raster dự phòng.","Editable data or raster fallbacks may be missing."),Theme.Red);
                }
                if(cancelled)throw new OperationCanceledException();string dir=beside?Path.GetDirectoryName(src):dest;stage=Path.Combine(dir,".SmartSPP_"+Guid.NewGuid().ToString("N")+".spp");
                p.State="building";RefreshRow(row);Write(T("Đang chuyển đổi sang ","Converting to ")+ver+"…");
                var built=await InvokeEngine("build --uspp "+Quote(tmp)+" --target "+Quote(ver)+" -o "+Quote(stage));Write(built.Out);
                if(cancelled)throw new OperationCanceledException();if(!File.Exists(stage)||!HasHdfSignature(stage))throw new Exception(T("Engine không tạo file hợp lệ.","Engine produced an invalid output file."));
                string result=FreshPath(dir,Path.GetFileNameWithoutExtension(src)+"_v"+ver,".spp");File.Move(stage,result);stage=null;ok++;p.Output=result;p.State="done";Write("OUTPUT: "+result);
                if(saveReport){try{using(var fs=new FileStream(result+".report.json",FileMode.CreateNew)){var bytes=Encoding.UTF8.GetBytes(plan.Out);fs.Write(bytes,0,bytes.Length);}Write(T("Báo cáo: ","Report: ")+result+".report.json");}catch(Exception ex){Write(T("Không lưu được báo cáo: ","Report save failed: ")+ex.Message);}}
            }catch(OperationCanceledException){p.State="stopped";break;}catch(Exception ex){failed++;p.State="failed";Write("ERROR: "+ex.Message);}finally{DeleteTemp(tmp);DeleteTemp(stage);RefreshRow(row);if(p.State!="stopped")done++;progress.Fraction=(float)done/Math.Max(1,grid.Rows.Count);progress.Invalidate();}
        }}finally{SetBusy(false);languageStatus="finished";currentName="";UpdateStatus();Write((cancelled?T("Đã dừng","Stopped"):T("Hoàn tất","Finished"))+" · "+status.Text+" — "+T("Kiểm tra bản sao bằng Painter đích.","Verify exported copies in target Painter."));if(closingWhenDone)BeginInvoke((Action)(()=>Close()));}
    }
}
