using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Diagnostics;
using System.Linq;

class CanvasView:Panel {
 public CanvasView(){DoubleBuffered=true;ResizeRedraw=true;}
}
class NightBox:ComboBox {
 public NightBox(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=22;}
 protected override void OnDrawItem(DrawItemEventArgs e){
 int i=e.Index<0?SelectedIndex:e.Index;
 bool hot=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;
 using(var b=new SolidBrush(hot?Color.FromArgb(38,88,98):BackColor))e.Graphics.FillRectangle(b,e.Bounds);
 if(i>=0&&i<Items.Count)TextRenderer.DrawText(e.Graphics,Items[i].ToString(),Font,e.Bounds,ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
 }
 protected override void WndProc(ref Message m){
 base.WndProc(ref m);
 if((m.Msg==15||m.Msg==792)&&IsHandleCreated){
 using(var g=m.Msg==792&&m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle)){
 using(var b=new SolidBrush(BackColor))g.FillRectangle(b,ClientRectangle);
 if(SelectedIndex>=0)TextRenderer.DrawText(g,Text,Font,new Rectangle(5,1,Width-28,Height-2),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
 int x=Width-14,y=Height/2;g.FillPolygon(Brushes.Aquamarine,new[]{new Point(x-4,y-2),new Point(x+4,y-2),new Point(x,y+3)});
 using(var p=new Pen(Focused?Color.Aquamarine:Color.SlateGray))g.DrawRectangle(p,0,0,Width-1,Height-1);
 }}}
}
class Studio:Form {
 static CultureInfo ci=CultureInfo.InvariantCulture;
 static Color ink=Color.FromArgb(14,24,34), navy=Color.FromArgb(26,43,58), mint=Color.FromArgb(100,231,196), white=Color.WhiteSmoke;

 ComboBox operation=new NightBox(),tools=new NightBox(),shape=new NightBox(),offset=new NightBox();
 NumericUpDown rpm,teeth,chip,step,high;
 
 Label hint;
 List<string[]> records=new List<string[]>();
 string library=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyMiniCNC","tools-v1.tsv");
 static bool testing;
 void Dark(Control c){c.BackColor=ink;c.ForeColor=white;c.Width=272;
 var cb=c as ComboBox;if(cb!=null){cb.FlatStyle=FlatStyle.Flat;cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.DropDownWidth=310;}
 var tb=c as TextBox;if(tb!=null)tb.BorderStyle=BorderStyle.FixedSingle;}
 void SelectBox(ComboBox c,params string[] items){Dark(c);c.Items.AddRange(items);if(items.Length>0)c.SelectedIndex=0;side.Controls.Add(c);}
 void InitTools(){
 Title(L("01   OPÉRAZIONE","01   OPERATION").Replace("É","E"));
 SelectBox(operation,L("Incisione lettere","Text engraving"),L("Incisione immagini","Image engraving"),"PCB · Gerber",L("Fresatura contorni","Contour milling"));
 Title(L("02   LIBRERIA UTENSILI","02   TOOL LIBRARY"));SelectBox(tools);
 var bar=new FlowLayoutPanel{Height=44,Width=278};
 bar.Controls.Add(Btn(L("Gestisci utensili","Manage tools"),Manage,false));side.Controls.Add(bar);
 hint=Title("");hint.Height=40;hint.Font=new Font("Segoe UI",9);
 diam=Field(L("Ø effettivo mm","Effective Ø mm"),1,.1M,25,3);
 rpm=Field("RPM",0,0,100000,0);teeth=Field(L("Taglienti","Flutes"),1,1,20,0);chip=Field(L("mm / dente","mm / tooth"),0,0,2,4);chip.Increment=.0001M;
 foreach(var v in new[]{rpm,teeth,chip})v.ValueChanged+=(o,e)=>UpdateRate();
 records.Add(new[]{"V-bit 30°","PCB","0.2","1","0","0","60","0.1","0.1","0.12","5"});
 records.Add(new[]{L("Cilindrica 1 mm","Flat 1 mm"),"—","1","2","0","0","60","0.1","0.1","0.25","5"});
 records.Add(new[]{L("Monotagliente 3.175","Single flute 3.175"),"—","3.175","1","0","0","60","0.1","0.1","1","5"});
 if(!testing&&File.Exists(library))foreach(string line in File.ReadAllLines(library)){
 var a=line.Split('\t');decimal n;if(a.Length==11&&a.Skip(2).All(x=>decimal.TryParse(x,NumberStyles.Number,ci,out n)))records.Add(a);}
 }
 NumericUpDown[] Params(){return new[]{diam,teeth,rpm,chip,plunge,depth,step,spacing,safe};}
 void RefreshTools(int index){tools.Items.Clear();foreach(var r in records)tools.Items.Add(r[0]+"  /  "+r[1]);tools.SelectedIndex=index;}
 void ApplyTool(){if(tools.SelectedIndex<0)return;cut.Checked=false;ResetPath();var a=records[tools.SelectedIndex];var controls=Params();
 for(int i=0;i<controls.Length;i++){var n=controls[i];decimal v=decimal.Parse(a[i+2],ci);n.Value=Math.Min(n.Maximum,Math.Max(n.Minimum,v));}UpdateRate();}
 void UpdateRate(){if(feed==null)return;decimal rate=decimal.Round(rpm.Value*teeth.Value*chip.Value,0);
 bool ok=rate>=1&&rate<=feed.Maximum;
 feed.Value=ok?rate:300;feed.ReadOnly=true;feed.Increment=0;feed.Controls[0].Enabled=false;
 hint.Text=ok?L("XY calcolato: ","Calculated XY: ")+rate+" mm/min":L("Imposta RPM e mm/dente. XY 300 solo per simulazione.","Set RPM and chip load. XY 300 for preview only.");}
 void StoreRecords(){Directory.CreateDirectory(Path.GetDirectoryName(library));string tmp=library+".tmp";File.WriteAllLines(tmp,records.Skip(3).Select(a=>string.Join("\t",a)).ToArray());if(File.Exists(library))File.Replace(tmp,library,null);else File.Move(tmp,library);}
 void Manage(){
 using(var f=new Form{Text=L("Libreria utensili","Tool library"),Size=new Size(500,530),StartPosition=FormStartPosition.CenterParent,BackColor=navy,ForeColor=white,Font=Font}){
 int idx=tools.SelectedIndex;var r=records[idx];
 var p=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false};
 f.Controls.Add(p);
 var name=new TextBox{Text=r[0],MaxLength=50};var mat=new TextBox{Text=r[1]=="—"?"":r[1],MaxLength=48};Dark(name);Dark(mat);
 p.Controls.Add(new Label{Text=L("Nome utensile","Tool name"),Width=420});p.Controls.Add(name);
 p.Controls.Add(new Label{Text=L("Materiale","Material"),Width=420});p.Controls.Add(mat);
 p.Controls.Add(new Label{Width=420,Height=180,Text=L("Salva i parametri attuali del pannello principale. Prima impostali per l’utensile e il materiale scelti.\n","Save the current main panel settings. First set them for your tool and material.\n")+
 "Ø "+diam.Value+" mm  ·  "+teeth.Value+" Z  ·  "+rpm.Value+" RPM\n"+chip.Value+" mm/Z  ·  XY "+feed.Value+"  ·  Z "+plunge.Value+" mm/min\n"+L("Profondità / passata / passo / Z libera","Depth / step / pitch / clearance")+"\n"+depth.Value+" / "+step.Value+" / "+spacing.Value+" / "+safe.Value+" mm"});
 Action<bool> store=overwrite=>{
 string a=name.Text.Trim(),b=mat.Text.Trim();Need(a.Length>0&&b.Length>0&&!a.Contains("\t")&&!b.Contains("\t"),L("Inserisci nome e materiale","Enter name and material"));
 var data=new[]{a,b}.Concat(Params().Select(n=>n.Value.ToString(ci))).ToArray();
 if(overwrite)records[idx]=data;else records.Add(data);StoreRecords();RefreshTools(overwrite?idx:records.Count-1);f.Close();};
 p.Controls.Add(Btn(L("Salva come nuovo","Save as new"),()=>store(false),true));
 if(idx>=3){p.Controls.Add(Btn(L("Aggiorna profilo","Update profile"),()=>store(true),false));
 p.Controls.Add(Btn(L("Elimina profilo","Delete profile"),()=>{if(MessageBox.Show(r[0]+" / "+r[1]+"?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){records.RemoveAt(idx);StoreRecords();RefreshTools(1);f.Close();}},false));}
 f.ShowDialog(this);}}
 void Contour(){ResetPath();float a=(float)width.Value,b=shape.SelectedIndex==0?(float)high.Value:a;
 float d=(float)diam.Value/2*(offset.SelectedIndex==1?-1:offset.SelectedIndex==2?1:0);
 Need(a+2*d>0&&b+2*d>0,L("Fresa troppo grande","Tool too large"));
 var path=new List<PointF>();
 if(shape.SelectedIndex==0)path.AddRange(new[]{new PointF(-d,-d),new PointF(a+d,-d),new PointF(a+d,b+d),new PointF(-d,b+d),new PointF(-d,-d)});
 else{int segments=Math.Max(120,(int)Math.Ceiling(Math.PI*Math.Sqrt((a/2+d)/.01)));for(int i=0;i<segments;i++){double t=i*Math.PI*2/segments;path.Add(new PointF(a/2+(a/2+d)*(float)Math.Cos(t),a/2+(a/2+d)*(float)Math.Sin(t)));}path.Add(path[0]);}
 Generate(new List<List<PointF>>{path});}


 ComboBox strategy=new NightBox(),loops=new NightBox();
 CheckBox footprint=new CheckBox(),rapids=new CheckBox();
 Timer animate=new Timer{Interval=45};
 Label report=new Label();
 Button play;
 string summary="";
 int lastLoops;
 void SetupVector(Panel mid){
 SelectBox(strategy,L("Profilo · sulla linea","Profile · on the line"),L("Profilo · fresa interna","Profile · inside stroke"),L("Profilo · fresa esterna","Profile · outside stroke"),L("Riempimento a righe","Raster fill"));
 SelectBox(loops,L("Tutti i bordi","All boundaries"),L("Solo sagome esterne","Outer shapes only"),L("Solo fori interni","Holes only"));
 side.Controls.SetChildIndex(strategy,2);side.Controls.SetChildIndex(loops,3);
 side.Controls.SetChildIndex(words,4);side.Controls.SetChildIndex(fonts,5);
 strategy.SelectedIndexChanged+=(o,e)=>{loops.Visible=strategy.SelectedIndex!=3;spacing.Parent.Visible=threshold.Parent.Visible=strategy.SelectedIndex==3;ResetPath();};
 loops.SelectedIndexChanged+=(o,e)=>ResetPath();
 var bar=new FlowLayoutPanel{Height=48,Dock=DockStyle.Bottom,AutoScroll=true,WrapContents=false};
 play=Btn("▶ Play",()=>{if(animate.Enabled){StopPlay();return;}if(pts.Count<2)return;if(seek.Value==seek.Maximum)seek.Value=0;animate.Start();play.Text="Ⅱ Stop";},false);
 animate.Tick+=(o,e)=>{seek.Value=Math.Min(seek.Maximum,seek.Value+Math.Max(1,seek.Maximum/180));if(seek.Value>=seek.Maximum)StopPlay();};
 bar.Controls.Add(play);footprint.Text=L("Impronta fresa","Tool width");rapids.Text=L("Rapidi","Rapids");rapids.Checked=true;
 foreach(var c in new[]{footprint,rapids}){c.AutoSize=true;c.Margin=new Padding(8,10,6,0);c.CheckedChanged+=(o,e)=>canvas.Invalidate();bar.Controls.Add(c);}
 bar.Controls.Add(Btn(L("Riepilogo","Summary"),()=>{if(pts.Count<2)return;MessageBox.Show(summary+"\n\n"+L("Limiti del centro utensile, inclusi i rapidi. Origine iniziale presunta a zero. La stima XY esclude accelerazioni, rapidi e Z. Verifica quote, fissaggio e origine prima dell’esportazione.","Tool center bounds including rapids. Assumes zero start. XY estimate excludes acceleration, rapids and Z. Check clearance, clamps and origin before export."),Text);},false));
 report.Dock=DockStyle.Bottom;report.Height=44;report.ForeColor=mint;report.TextAlign=ContentAlignment.MiddleLeft;
 mid.Controls.Add(report);mid.Controls.Add(bar);
 }
 void StopPlay(){animate.Stop();if(play!=null)play.Text="▶ Play";}
 void ReportPath(){
 double len=0;int starts=0;bool running=false;
 for(int i=1;i<pts.Count;i++){Pt a=pts[i-1],b=pts[i];if(b.rapid){running=false;continue;}
 double d=Math.Sqrt(Math.Pow(b.x-a.x,2)+Math.Pow(b.y-a.y,2));if(d==0)continue;
 if(!running)starts++;running=true;len+=d;}
 string bounds="X ["+F(x0)+", "+F(x1)+"]    Y ["+F(y0)+", "+F(y1)+"]    Z ["+F(pts.Min(p=>p.z))+", "+F(pts.Max(p=>p.z))+"] mm";
 string metric=starts+L(" percorsi"," paths")+"   ·   "+len.ToString("0.0")+" mm XY";
 if(output!=""&&rpm.Value>0&&chip.Value>0)metric+="   ·   ~"+Math.Ceiling(60*len/(double)feed.Value)+L(" s solo XY"," s XY only");
 string warning=(x0<0||y0<0)?L("  ·  XY negativo","  ·  negative XY"):"";
 report.Text=metric+warning;summary=metric+"\n"+bounds+warning;
 footprint.Enabled=output!="";if(output=="")footprint.Checked=false;
 }
 static bool ContainsPoint(List<PointF> path,PointF p){
 bool inside=false;
 for(int i=1;i<path.Count;i++){var a=path[i-1];var b=path[i];if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;}
 return inside;}
 static List<List<PointF>> Rings(System.Windows.Media.Geometry geo){
 var paths=new List<List<PointF>>();
 var flat=geo.GetFlattenedPathGeometry(.006,System.Windows.Media.ToleranceType.Absolute);
 foreach(var fig in flat.Figures){
 var path=new List<PointF>();
 Action<System.Windows.Point> add=p=>{PointF point=new PointF((float)Math.Round(p.X,3),(float)Math.Round(p.Y,3));if(path.Count==0||path.Last()!=point)path.Add(point);};
 add(fig.StartPoint);
 foreach(var seg in fig.Segments){
 var line=seg as System.Windows.Media.LineSegment;
 if(line!=null)add(line.Point);else foreach(var pt in ((System.Windows.Media.PolyLineSegment)seg).Points)add(pt);}
 if(path.Count<3)continue;
 if(path.Last()!=path[0])path.Add(path[0]);
 if(path.Count>=4)paths.Add(path);
 }return paths;}
 void VectorText(){
 using(var family=new FontFamily(fonts.Text))using(var gp=new GraphicsPath(FillMode.Winding)){
 gp.AddString(words.Text,family,(int)FontStyle.Regular,1024,PointF.Empty,StringFormat.GenericTypographic);
 var box=gp.GetBounds();Need(box.Width>0&&box.Height>0,"Font?");
 float k=(float)width.Value/box.Width;
 using(var tr=new Matrix(k,0,0,-k,-box.Left*k,box.Bottom*k))gp.Flatten(tr,.008f);
 var geometry=new System.Windows.Media.StreamGeometry{FillRule=System.Windows.Media.FillRule.Nonzero};
 var coords=gp.PathPoints;var types=gp.PathTypes;
 using(var c=geometry.Open()){
 for(int i=0;i<coords.Length;i++){
 var p=new System.Windows.Point(coords[i].X,coords[i].Y);
 if((types[i]&7)==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}}
 var geom=geometry.GetOutlinedPathGeometry(.005,System.Windows.Media.ToleranceType.Absolute);
 var paths=Rings(geom);
 if(strategy.SelectedIndex==1||strategy.SelectedIndex==2){
 var pen=new System.Windows.Media.Pen(System.Windows.Media.Brushes.Black,(double)diam.Value){LineJoin=System.Windows.Media.PenLineJoin.Round};
 var border=geom.GetWidenedPathGeometry(pen,.005,System.Windows.Media.ToleranceType.Absolute);
 var changed=System.Windows.Media.Geometry.Combine(geom,border,strategy.SelectedIndex==1?System.Windows.Media.GeometryCombineMode.Exclude:System.Windows.Media.GeometryCombineMode.Union,null,.005,System.Windows.Media.ToleranceType.Absolute);
 var result=Rings(changed);
 Need(result.Count==paths.Count&&result.Count>0,L("La compensazione cambia il numero di bordi. Riduci il diametro effettivo o ingrandisci la scritta.","Offset changes the number of contours. Try a smaller effective diameter or larger lettering."));
 paths=result;}
 Need(paths.Count<=500 && paths.Sum(r=>r.Count)<100000,L("Troppi dettagli.","Too many details."));var ordered=paths.Select(p=>new{path=p,depth=paths.Count(q=>q!=p&&ContainsPoint(q,p[0]))}).OrderByDescending(a=>a.depth).ToList();
 var selected=ordered.Where(a=>loops.SelectedIndex==0||a.depth%2==loops.SelectedIndex-1).Select(a=>a.path).ToList();
 Need(selected.Count>0,L("Nessun bordo di questo tipo nella scritta.","No matching text boundaries."));
 
 // Visit nested boundaries first, then choose the nearest available start vertex.
 PointF at=PointF.Empty;
 var resultPaths=new List<List<PointF>>();
 foreach(var group in ordered.Where(a=>selected.Contains(a.path)).GroupBy(a=>a.depth)){
 var remaining=group.Select(a=>a.path).ToList();
 while(remaining.Count>0){
 double best=double.MaxValue;int choice=0,first=0;
 for(int i=0;i<remaining.Count;i++)for(int j=0;j<remaining[i].Count-1;j++){
 PointF v=remaining[i][j];double dx=v.X-at.X,dy=v.Y-at.Y,d=dx*dx+dy*dy;
 if(d<best){best=d;choice=i;first=j;}}
 var ring=remaining[choice];remaining.RemoveAt(choice);at=ring[first];
 var route=ring.Skip(first).Take(ring.Count-first-1).Concat(ring.Take(first)).ToList();route.Add(at);resultPaths.Add(route);
 }}
 lastLoops=resultPaths.Count;Generate(resultPaths);}}

 bool en;
 string L(string a,string b){return en?b:a;}
 FlowLayoutPanel side=new FlowLayoutPanel();
 CanvasView canvas=new CanvasView();
 Label stat=new Label();
 TrackBar seek=new TrackBar();
 TextBox words=new TextBox();
 ComboBox fonts=new NightBox();
 NumericUpDown width,spacing,depth,safe,feed,plunge,diam,threshold;
 CheckBox cut=new CheckBox();
 Button save;
 string output="";
 struct Pt{
 public double x,y,z;
 public bool rapid;
 public Pt(double a,double b,double c,bool d){x=a;y=b;z=c;rapid=d;}
 }
 List<Pt> pts=new List<Pt>();
 double x0,x1,y0,y1;
 static string F(double n){return n.ToString("0.###",ci);}
 static double N(string s){double n=double.Parse(s,ci);if(Math.Abs(n)>1000000||double.IsNaN(n))throw new Exception("Range");return n;}
 static void Need(bool b,string msg){if(!b)throw new Exception(msg);}
 static Button Btn(string s,Action action,bool bright){
 var b=new Button{Text=s,AutoSize=true,Height=36,MinimumSize=new Size(0,36),Padding=new Padding(8,3,8,3),BackColor=bright?mint:Color.FromArgb(41,63,80),ForeColor=bright?ink:white,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>{try{action();}catch(Exception ex){MessageBox.Show(ex.Message,"MyMiniCNC Studio");}};return b;}
 Label Title(string s){var a=new Label{Text=s,Width=270,Height=26,ForeColor=mint,TextAlign=ContentAlignment.MiddleLeft};side.Controls.Add(a);return a;}
 NumericUpDown Field(string s,decimal value,decimal lo,decimal hi,int digits){
 var p=new Panel{Width=273,Height=28,Margin=new Padding(3,1,3,1)};
 var n=new NumericUpDown{Minimum=lo,Maximum=hi,DecimalPlaces=digits,Increment=digits==0?1M:0.01M,Value=value,Width=102,Dock=DockStyle.Right,BackColor=ink,ForeColor=white};
 p.Controls.Add(new Label{Text=s,Width=169,Height=26,TextAlign=ContentAlignment.MiddleLeft});n.Controls[0].Paint+=(o,e)=>{var c=(Control)o;e.Graphics.Clear(navy);int x=c.Width/2;foreach(int k in new[]{-1,1}){int y=c.Height/2+k*c.Height/4;e.Graphics.FillPolygon(Brushes.Aquamarine,new[]{new Point(x-3,y-k),new Point(x+3,y-k),new Point(x,y+2*k)});}};p.Controls.Add(n);side.Controls.Add(p);n.ValueChanged+=(o,e)=>ResetPath();return n;}
 void ResetPath(){StopPlay();report.Text="";output="";pts.Clear();save.Enabled=false;stat.Text=L("Genera o apri un percorso","Generate or open a path");seek.Maximum=0;canvas.Invalidate();}
 public Studio(bool english){
 en=english;Text="MyMiniCNC Studio   /   0.4.0   •   Windows";Font=new Font("Segoe UI",10);MinimumSize=new Size(880,600);Size=new Size(1200,820);StartPosition=FormStartPosition.CenterScreen;BackColor=ink;ForeColor=white;
 var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=61,BackColor=navy,Padding=new Padding(9,8,0,0),AutoScroll=true,WrapContents=false};
 top.Controls.Add(new Label{Text="◈  MyMiniCNC",Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=mint,Width=209,Height=39,TextAlign=ContentAlignment.MiddleLeft});
 top.Controls.Add(Btn(L("Apri G-code","Open G-code"),OpenCode,false));top.Controls.Add(Btn(L("Calcolatore","Calculator"),Calc,false));top.Controls.Add(Btn(L("Aiuto e progetto","Help & project"),HelpDesk,false));
 top.Controls.Add(Btn(en?"IT":"EN",()=>{if(MessageBox.Show(L("Riavviare in inglese? Salva prima i percorsi.","Restart in Italian? Save your paths first."),Text,MessageBoxButtons.YesNo)==DialogResult.Yes){Process.Start(Application.ExecutablePath,en?"it":"en");Close();}},false));
 save=Btn(L("Esporta .nc","Export .nc"),Export,true);top.Controls.Add(save);
 side.Dock=DockStyle.Left;side.Width=318;side.Padding=new Padding(12,5,0,12);side.BackColor=navy;side.FlowDirection=FlowDirection.TopDown;side.WrapContents=false;side.AutoScroll=true;
 InitTools();Dark(words);Dark(fonts);words.Width=272;words.Text="MyMiniCNC";words.MaxLength=50;side.Controls.Add(words);
 fonts.Width=272;fonts.DropDownStyle=ComboBoxStyle.DropDownList;foreach(var f in FontFamily.Families)if(f.IsStyleAvailable(FontStyle.Regular))fonts.Items.Add(f.Name);fonts.SelectedItem="Arial";if(fonts.SelectedIndex<0)fonts.SelectedIndex=0;side.Controls.Add(fonts);
 width=Field(L("Larghezza mm","Width mm"),80,1,1000,1);spacing=Field(L("Passo righe mm","Line pitch mm"),0.25M,0.02M,5,2);threshold=Field(L("Soglia","Threshold"),150,1,254,0);
 
 SelectBox(shape,L("Rettangolo","Rectangle"),L("Cerchio · larghezza = Ø","Circle · width = Ø"));SelectBox(offset,L("Centro linea","Centerline"),L("Interno","Inside"),L("Esterno","Outside"));high=Field(L("Altezza mm","Height mm"),40,1,1000,1);
 var pcb=new FlowLayoutPanel{Width=280,Height=46};pcb.Controls.Add(Btn("Gerber…",Gerber,false));pcb.Controls.Add(Btn(L("Esempio","Example"),()=>{ResetPath();Board(Example);},false));side.Controls.Add(pcb);
 Title(L("03   LAVORAZIONE","03   MACHINING"));step=Field(L("Max per passata","Max per pass"),.1M,.01M,5,2);safe=Field(L("Z libera mm","Clearance mm"),5,0.5M,100,2);depth=Field(L("Profondità mm","Depth mm"),0.1M,0.01M,5,2);feed=Field("XY mm/min",300,1,10000,0);plunge=Field("Z mm/min",60,1,2000,0);
 cut.Text=L("Abilita taglio reale","Enable real cutting");cut.AutoSize=true;cut.ForeColor=Color.Orange;side.Controls.Add(cut);
 side.Controls.Add(new Label{Width=270,Height=90,Text=L("Predefinito: prova a vuoto a Z libera. Valori di esempio. Mandrino manuale. Rigenera dopo ogni modifica.","Default: dry run at clearance. Sample values. Manual spindle. Regenerate after each change.")});
 cut.CheckedChanged+=(o,e)=>ResetPath();words.TextChanged+=(o,e)=>ResetPath();fonts.SelectedIndexChanged+=(o,e)=>ResetPath();
 var mid=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16)};
 stat.Dock=DockStyle.Bottom;stat.Height=58;stat.TextAlign=ContentAlignment.MiddleLeft;seek.Dock=DockStyle.Bottom;seek.TickStyle=TickStyle.None;seek.ValueChanged+=(o,e)=>canvas.Invalidate();
 var cap=new Label{Dock=DockStyle.Top,Height=38,Text=L("VISTA XY    /    Verde  ·  avanzamento      Arancio  ·  rapido      Bianco  ·  posizione","XY VIEW    /    Green  ·  feed      Orange  ·  rapid      White  ·  position"),ForeColor=mint};
 canvas.Dock=DockStyle.Fill;canvas.Paint+=(o,e)=>Draw(e.Graphics);mid.Controls.Add(canvas);mid.Controls.Add(cap);mid.Controls.Add(seek);mid.Controls.Add(stat);
 
 var go=Btn("",()=>{if(operation.SelectedIndex==0)TextPath();else if(operation.SelectedIndex==1)ImagePath();else Contour();},true);
 side.Controls.Add(go);side.Controls.SetChildIndex(go,2);side.Controls.SetChildIndex(pcb,3);
 SetupVector(mid); Action show=()=>{int i=operation.SelectedIndex;side.SuspendLayout();words.Visible=fonts.Visible=i==0;width.Parent.Visible=i!=2;strategy.Visible=i==0;loops.Visible=i==0&&strategy.SelectedIndex!=3;spacing.Parent.Visible=threshold.Parent.Visible=i==1||(i==0&&strategy.SelectedIndex==3);
 pcb.Visible=i==2;go.Visible=i!=2;go.Text=i==0?L("Genera testo","Generate text"):i==1?L("Carica immagine","Load image"):L("Genera contorno","Generate contour");
 shape.Visible=offset.Visible=i==3;high.Parent.Visible=i==3&&shape.SelectedIndex==0;
 cut.Checked=false;ResetPath();side.ResumeLayout();};
 operation.SelectedIndexChanged+=(o,e)=>{show();if(operation.SelectedIndex==2)tools.SelectedIndex=0;else if(tools.SelectedIndex==0)tools.SelectedIndex=1;};
 shape.SelectedIndexChanged+=(o,e)=>show();offset.SelectedIndexChanged+=(o,e)=>ResetPath();
 tools.SelectedIndexChanged+=(o,e)=>ApplyTool();RefreshTools(1);show();
 Controls.Add(mid);Controls.Add(side);Controls.Add(top);ResetPath();TextPath();}
 void Draw(Graphics g){
 int w=canvas.Width,h=canvas.Height;g.Clear(ink);
 using(var grid=new Pen(navy)){for(int i=0;i<w;i+=28)g.DrawLine(grid,i,0,i,h);for(int j=0;j<h;j+=28)g.DrawLine(grid,0,j,w,j);}
 if(pts.Count<2||w<60||h<60)return;
 double k=Math.Min((w-48)/Math.Max(0.001,x1-x0),(h-48)/Math.Max(0.001,y1-y0));
 Func<Pt,PointF> to=p=>new PointF((float)(w/2+(p.x-(x1+x0)/2)*k),(float)(h/2-(p.y-(y1+y0)/2)*k));
 g.SmoothingMode=SmoothingMode.AntiAlias;
 if(footprint.Checked&&output!=""){using(var pen=new Pen(Color.FromArgb(36,100,231,196),(float)Math.Min(2000,k*(double)diam.Value))){pen.StartCap=pen.EndCap=LineCap.Round;for(int j=1;j<=seek.Value;j++)if(!pts[j].rapid)g.DrawLine(pen,to(pts[j-1]),to(pts[j]));}} using(var a=new Pen(mint,1.5f))using(var b=new Pen(Color.FromArgb(58,255,162,69),1)){
 b.DashStyle=DashStyle.Dash;for(int i=1;i<=seek.Value;i++)if(!pts[i].rapid||rapids.Checked)g.DrawLine(pts[i].rapid?b:a,to(pts[i-1]),to(pts[i]));}
 Pt last=pts[seek.Value];PointF m=to(last);g.FillEllipse(Brushes.White,m.X-4,m.Y-4,8,8);
 stat.Text="XY   "+F(x1-x0)+" × "+F(y1-y0)+" mm      |      "+seek.Value+" / "+(pts.Count-1)+"     X "+F(last.x)+"   Y "+F(last.y)+"   Z "+F(last.z)+"\n"+(output==""?L("Anteprima del file · origine iniziale presunta a zero","File preview · assumes zero start"):cut.Checked?L("INCISIONE · G54 · mandrino manuale","CUT · G54 · manual spindle"):L("PROVA A VUOTO · G54","DRY RUN · G54"));}
 void Parse(string text){
 var list=new List<Pt>{new Pt(0,0,0,true)};bool mm=false,abs=false;int mode=-1,line=0;
 var rx=new Regex(@"^([A-Z])([-+]?(?:\d+(?:\.\d*)?|\.\d+))");
 foreach(string raw in text.Split('\n')){
 line++;string err=L("Riga non supportata ","Unsupported line ")+line;
 string s=Regex.Replace(raw,@"\([^()]*\)","").Split(';')[0].Trim().ToUpperInvariant();Need(s.Length<1024,err);
 Pt p=list.Last();bool move=false,dwell=false;
 while(s.Length>0){Match m=rx.Match(s);Need(m.Success,err);string a=m.Groups[1].Value;double n=N(m.Groups[2].Value);s=s.Substring(m.Length).TrimStart();
 if(a=="G"){if(n==21)mm=true;else if(n==90)abs=true;else if(n==0||n==1)mode=(int)n;else if(n==4)dwell=true;else Need(n==17||n==54||n==94,err);}
 else if(a=="X"){p.x=n;move=true;}else if(a=="Y"){p.y=n;move=true;}else if(a=="Z"){p.z=n;move=true;}
 else Need("FNS".Contains(a)||(a=="P"&&dwell)||(a=="M"&&new double[]{2,3,4,5,30}.Contains(n)),err);}
 if(move){Need(mm&&abs&&mode>=0&&!dwell,err+" · G21 G90 G0/G1");p.rapid=mode==0;list.Add(p);Need(list.Count<=120000,"120000");}}
 Need(list.Count>1,"G0/G1?");pts=list;x0=pts.Min(p=>p.x);x1=pts.Max(p=>p.x);y0=pts.Min(p=>p.y);y1=pts.Max(p=>p.y);seek.Maximum=pts.Count-1;seek.Value=seek.Maximum;canvas.Invalidate();}
 string Pick(string filter){using(var d=new OpenFileDialog{Filter=filter}){if(d.ShowDialog()!=DialogResult.OK)return null;Need(new FileInfo(d.FileName).Length<16000000,"Max 16 MB");return d.FileName;}}
 void OpenCode(){string f=Pick("G-code|*.nc;*.tap;*.gcode;*.txt");if(f==null)return;ResetPath();Parse(File.ReadAllText(f));ReportPath();}
 void Generate(List<List<PointF>> paths){
 Need(paths.Count>0,L("Nessun percorso","No path"));string z=F((double)safe.Value);
 StringBuilder b=new StringBuilder("G21 G90 G17 G94 G54\nM5\nG0 Z"+z+"\n");
 decimal rate=decimal.Round(rpm.Value*teeth.Value*chip.Value,0);
 if(cut.Checked){Need(feed.Value==rate&&rate>=1&&rate<=10000,L("Completa RPM e mm/dente. XY valido da 1 a 10000 mm/min.","Set RPM and chip load. XY must be 1 to 10000 mm/min."));
 Need(operation.SelectedIndex!=2||depth.Value<=step.Value,L("PCB: una sola passata, verifica diametro effettivo.","PCB: single pass, verify effective width."));}
 int count=cut.Checked?(int)decimal.Ceiling(depth.Value/step.Value):1;
 Need(paths.Sum(v=>(long)v.Count+2)*count<119990,"Max 120000");
 for(int pass=1;pass<=count;pass++)foreach(var path in paths){
 for(int i=0;i<path.Count;i++){
 b.AppendLine((i==0?"G0":"G1")+" X"+F(path[i].X)+" Y"+F(path[i].Y)+(i==0?"":" F"+feed.Value));
 if(i==0&&cut.Checked)b.AppendLine("G1 Z-"+F((double)Math.Min(depth.Value,step.Value*pass))+" F"+plunge.Value);}
 b.AppendLine("G0 Z"+z);Need(b.Length<3000000,L("Troppi segmenti","Too many segments"));}
 b.AppendLine("M5\nM30");string code=b.ToString();Parse(code);output=code;save.Enabled=true;ReportPath();}
 void Export(){if(output=="")return;
 if(MessageBox.Show(summary+"\nØ "+diam.Value+" mm · "+rpm.Value+" RPM · XY "+feed.Value+" mm/min\n"+L("G54, Z0 sulla superficie. M5 iniziale e finale, nessun M3. Verifica mandrino, utensile, quote, staffe e limiti. Simula separatamente e prova a vuoto. Esportare?","G54, surface Z0. M5 at start and end, no M3. Check spindle, tool, offsets, clamps and limits. Simulate independently and dry run. Export?"),cut.Checked?"CUT":"DRY RUN",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 using(var d=new SaveFileDialog{Filter="G-code|*.nc",FileName=cut.Checked?"studio-cut.nc":"studio-dry.nc"})if(d.ShowDialog()==DialogResult.OK)File.WriteAllText(d.FileName,output,Encoding.ASCII);}
 void TextPath(){ResetPath();Need(words.Text.Trim().Length>0,"Text?");
 if(strategy.SelectedIndex!=3){VectorText();return;}using(var font=new Font(fonts.Text,120,FontStyle.Regular,GraphicsUnit.Pixel))
 using(var tmp=new Bitmap(1,1))using(var gm=Graphics.FromImage(tmp)){
 var sz=gm.MeasureString(words.Text,font);
 using(var b=new Bitmap((int)Math.Ceiling(sz.Width)+8,(int)Math.Ceiling(sz.Height)+8)){
 using(var g=Graphics.FromImage(b)){g.Clear(Color.White);g.DrawString(words.Text,font,Brushes.Black,4,4);}Raster(b);}}}
 void ImagePath(){string f=Pick("Image|*.png;*.jpg;*.jpeg;*.bmp");if(f==null)return;ResetPath();using(var b=new Bitmap(f))Raster(b);}
 void Raster(Bitmap b){
 int w=Math.Min(2400,Math.Max(200,b.Width)),h=(int)Math.Round((double)width.Value*b.Height/b.Width/(double)spacing.Value);
 Need(h>0&&h<=2500,L("Modifica passo o larghezza","Adjust pitch or width"));
 var paths=new List<List<PointF>>();
 using(var r=new Bitmap(w,h)){
 using(var g=Graphics.FromImage(r)){g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,0,0,w,h);}
 for(int y=0;y<h;y++){int start=-1;
 for(int x=0;x<=w;x++){
 if(x<w&&r.GetPixel(x,y).GetBrightness()*255<(float)threshold.Value){if(start<0)start=x;}
 else if(start>=0){float py=(h-y-.5f)*(float)spacing.Value;
 var p=new List<PointF>{new PointF(start*(float)width.Value/w,py),new PointF(x*(float)width.Value/w,py)};
 if(y%2==1)p.Reverse();paths.Add(p);Need(paths.Count<26000,"Max 26000");start=-1;}}}}
 Generate(paths);}
 const string Example=@"%FSLAX46Y46*%
%MOMM*%
%LPD*%
%ADD10C,0.6*%
%ADD11C,2.4*%
%ADD12R,2.4X2.4*%
D12*
X2000000Y2000000D03*
D11*
X18000000Y12000000D03*
X2000000Y12000000D03*
X18000000Y2000000D03*
D10*
X2000000Y2000000D02*
X7000000Y2000000D01*
X7000000Y12000000D01*
X18000000Y12000000D01*
M02*";
 void Gerber(){string f=Pick("Gerber|*.gbr;*.gtl;*.gbl;*.ger;*.pho");if(f==null)return;ResetPath();Board(File.ReadAllText(f));}
 void Board(string src){
 const float scale=25;
 var aps=new Dictionary<int,float[]>();int ap=0;double div=0;bool mm=false,end=false;PointF? prev=null;
 var shapes=new List<Action<Graphics>>();float right=0,top=0;string err=L("Gerber non supportato: ","Unsupported Gerber: ");
 foreach(string token in src.Replace("%","").Split('*')){
 string s=token.Trim();if(s=="")continue;Need(!end,err+s);
 if(s.StartsWith("G04")||s.StartsWith("TF.")||s.StartsWith("TA.")||s.StartsWith("TD")||s.StartsWith("TO.")||s=="LPD"||s=="G01"||s=="G1")continue;
 if(s=="M02"){end=true;continue;}if(s=="MOMM"){mm=true;continue;}
 Match m=Regex.Match(s,@"^FSLAX([1-6])([1-6])Y\1\2$");if(m.Success){div=Math.Pow(10,N(m.Groups[2].Value));continue;}
 m=Regex.Match(s,@"^ADD(\d+)([CR]),([\d.]+)(?:X([\d.]+))?$");
 if(m.Success){bool rect=m.Groups[2].Value=="R";Need(rect==m.Groups[4].Success,err+s);float a=(float)N(m.Groups[3].Value),b=rect?(float)N(m.Groups[4].Value):a;Need(a>0&&b>0,err+s);aps.Add(int.Parse(m.Groups[1].Value),new float[]{a,b,rect?1:0});continue;}
 if(Regex.IsMatch(s,@"^D[1-9]\d+$")){ap=int.Parse(s.Substring(1));continue;}
 m=Regex.Match(s,@"^(?:G0?1)?(?:X(-?\d+))?(?:Y(-?\d+))?D0?([123])$");
 Need(mm&&div>0&&m.Success&&aps.ContainsKey(ap)&&(m.Groups[1].Success||m.Groups[2].Success)&&(prev.HasValue||m.Groups[1].Success&&m.Groups[2].Success),err+s.Substring(0,Math.Min(45,s.Length)));
 float x=m.Groups[1].Success?(float)(Ncoord(m.Groups[1].Value)/div):prev.Value.X,y=m.Groups[2].Success?(float)(Ncoord(m.Groups[2].Value)/div):prev.Value.Y;
 var p=new PointF(x,y);string op=m.Groups[3].Value;var d=aps[ap];float dia=(float)diam.Value,a1=d[0]+dia,b1=d[1]+dia;
 Need(x>a1/2+.1&&y>b1/2+.1&&x<300&&y<300,err+"XY > 0 + margin");
 right=Math.Max(right,x+a1/2);top=Math.Max(top,y+b1/2);
 if(op=="3")shapes.Add(g=>{if(d[2]==0)g.FillEllipse(Brushes.Black,x-a1/2,y-b1/2,a1,b1);else g.FillRectangle(Brushes.Black,x-a1/2,y-b1/2,a1,b1);});
 if(op=="1"){Need(prev.HasValue&&d[2]==0&&prev.Value.X>a1/2+.1&&prev.Value.Y>a1/2+.1,err+s);PointF q=prev.Value;right=Math.Max(right,q.X+a1/2);top=Math.Max(top,q.Y+a1/2);
 shapes.Add(g=>{using(var pen=new Pen(Color.Black,a1)){pen.StartCap=pen.EndCap=LineCap.Round;g.DrawLine(pen,q,p);}});}
 prev=p;Need(shapes.Count<20000,"Max 20000");
 }
 Need(end&&shapes.Count>0,err+"M02");int w=(int)Math.Ceiling(right*scale)+5,h=(int)Math.Ceiling(top*scale)+5;
 Need(w*h<5000000,"PCB > 8000 mm²");bool[,] mask=new bool[w,h];
 using(var b=new Bitmap(w,h)){
 using(var g=Graphics.FromImage(b)){g.Clear(Color.White);g.ScaleTransform(scale,scale);foreach(var draw in shapes)draw(g);}
 for(int j=0;j<h;j++)for(int i=0;i<w;i++)mask[i,j]=b.GetPixel(i,j).R<128;}
 var edges=new Dictionary<int,int>();Action<int,int> add=(a,b)=>{Need(!edges.ContainsKey(a),err+"touching contours");edges.Add(a,b);Need(edges.Count<250000,"Max 250000");};
 for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)if(mask[x,y]){
 int k=y*w+x;if(!mask[x,y-1])add(k,k+1);if(!mask[x+1,y])add(k+1,k+w+1);if(!mask[x,y+1])add(k+w+1,k+w);if(!mask[x-1,y])add(k+w,k);}
 var paths=new List<List<PointF>>();
 foreach(int start in edges.Keys.ToArray()){if(!edges.ContainsKey(start))continue;
 int k=start,dir=0;var path=new List<PointF>();
 do{int next=edges[k];edges.Remove(k);if(dir!=next-k)path.Add(new PointF(k%w/scale,k/w/scale));dir=next-k;k=next;}while(k!=start);
 path.Add(path[0]);paths.Add(path);}
 Generate(paths);}
 static double Ncoord(string s){return double.Parse(s,ci);}
 void Calc(){
 using(var f=new Form{Text=L("Avanzamento","Feed calculator"),ClientSize=new Size(390,300),StartPosition=FormStartPosition.CenterParent,BackColor=navy,ForeColor=white,Font=Font}){
 var input=new TextBox[3];var answer=new Label{Left=20,Top=174,Width=340,Height=110,ForeColor=mint};
 for(int i=0;i<3;i++){f.Controls.Add(new Label{Left=20,Top=24+45*i,Width=175,Text=new[]{"RPM",L("Taglienti","Flutes"),L("mm per dente","mm per tooth")}[i]});input[i]=new TextBox{BackColor=ink,ForeColor=white,Left=205,Top=22+45*i,Width=150};f.Controls.Add(input[i]);}
 foreach(var box in input)box.TextChanged+=(o,e)=>{answer.Text="—";try{var v=input.Select(t=>N(t.Text.Replace(',','.'))).ToArray();if(v.All(n=>n>0)&&v[1]==Math.Floor(v[1]))answer.Text=F(v[0]*v[1]*v[2])+" mm/min\n"+L("Usa i dati del produttore dell’utensile.","Use the tool manufacturer's data.");}catch(FormatException){}catch(Exception){answer.Text="—";}};
 f.Controls.Add(answer);f.ShowDialog(this);}}
 void HelpDesk(){
 using(var f=new Form{Text=L("Aiuto e progetto","Help & project"),Size=new Size(760,680),StartPosition=FormStartPosition.CenterParent,BackColor=navy,ForeColor=white,Font=Font}){
 var t=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=ink,ForeColor=white,Font=Font,Text=L(Italian,English).Replace("\r","").Replace("\n","\r\n")};
 var p=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=165,AutoScroll=true,Padding=new Padding(8)};
 string suffix=en?"-en":"";
 Action<string,string> link=(name,url)=>p.Controls.Add(Btn(name,()=>Process.Start(url),false));
 link(L("Progetto CNC · Cults3D","CNC plans · Cults3D"),"https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed");
 link("MyMiniCNC.it","https://myminicnc.it/index"+suffix+".php");
 link(L("Guide","Guides"),"https://myminicnc.it/guide"+suffix+".php");
 link("KiCad","https://myminicnc.it/kicad"+suffix+".php");
 link("EMI","https://myminicnc.it/emi"+suffix+".php");
 link(L("Strumenti","Tools"),"https://myminicnc.it/strumenti"+suffix+".php");
 link("GitHub","https://github.com/Swisusto/MyMiniCNC_Studio");
 link(L("Aggiornamenti","Updates"),"https://myminicnc.it/index"+suffix+".php#studio");
 link(L("Segnala un problema","Report issue"),"https://github.com/Swisusto/MyMiniCNC_Studio/issues");
 link("info@myminicnc.it","mailto:info@myminicnc.it");link("PayPal","https://myminicnc.it/dona.php");
 f.Controls.Add(t);f.Controls.Add(p);f.ShowDialog(this);}}
 const string Italian=@"MYMINICNC STUDIO   /   BETA 0.4   /   MIT

L’app gratuita funziona offline. I pulsanti qui sotto aprono risorse online. Per costruire la fresatrice apri Progetto CNC, acquista il pacchetto digitale e scaricalo dai tuoi acquisti su Cults3D. Componenti fisici esclusi.

UTENSILI E CONTORNI
Scegli una lavorazione e un profilo. I modelli sono esempi. Imposta il diametro effettivo alla profondità di lavoro, taglienti, RPM e mm/dente secondo il produttore per il materiale. XY = RPM × taglienti × mm/dente. Imposta separatamente affondo Z, profondità e passata. Gestisci utensili salva i valori correnti per materiale. Il programma non imposta i giri del mandrino.
Per i contorni usa frese cilindriche. Origine nell’angolo inferiore sinistro della figura nominale. L’esterno usa anche coordinate negative. Cerchi approssimati con segmenti. Nessun ponte di tenuta. Il passo righe è indipendente dal diametro.

01   TESTO E IMMAGINI
Scegli un font installato o un’immagine PNG, JPEG o BMP. Il testo segue i bordi vettoriali del font. Seleziona sagome, fori o entrambi. Interno sposta la fresa nel pieno delle lettere, esterno nel vuoto, di mezzo diametro. La compensazione esterna può generare coordinate negative. I fori vengono prima delle sagome. Il riempimento a righe resta opzionale per il testo ed è usato per le immagini. La larghezza del testo vettoriale esclude i margini. Verifica gli spazi con Impronta fresa. Play mostra la sequenza, non il tempo reale. Cambia soglia o passo e rigenera. Salva prima di cambiare sorgente o lingua.

02   PCB
Importa un solo strato di rame Gerber metrico positivo con margine dagli assi e coordinate positive. Supporto parziale per linee rette con aperture circolari e piazzole circolari o rettangolari. Isolamento approssimato a griglia di 0,04 mm. Nessuna specchiatura automatica o verifica di connessioni. Confronta con KiCad. Se piste distinte si uniscono, scarta il file.

03   ANTEPRIMA
Apri un .nc con G21 G90 espliciti e movimenti lineari G0/G1. Il cursore mostra i passi da un’origine iniziale presunta X0 Y0 Z0. Le dimensioni includono i rapidi. Nessuna simulazione di urti, asportazione o mandrino.

04   ESPORTAZIONE
Prima prova a vuoto a quota libera. G54, Z0 sulla superficie. Testo e immagini partono dal bordo inferiore sinistro del riquadro. PCB mantiene l’origine Gerber. Passate multiple per testo, immagini e contorni. PCB a passata singola. M5 iniziale e finale, nessun M3. Solo mandrino indipendente manuale per taglio reale. Verifica quote, limiti, staffaggi, utensile e avanzamenti con simulazione indipendente e prova a vuoto sorvegliata. Nessun comando inviato alla macchina.";
 const string English=@"MYMINICNC STUDIO   /   BETA 0.4   /   MIT

The free app runs offline. Links below open online resources. To build the CNC, open CNC plans and download the digital project from your Cults3D purchases after checkout. Hardware sold separately.

TOOLS AND CONTOURS
Choose operation and profile. Templates are examples. Set effective diameter, flutes, RPM and chip load from manufacturer data for your material. XY = RPM × flutes × chip load. Set plunge, depth and step separately. Manage tools saves current values by material. Spindle speed is not controlled.
Use cylindrical cutters for contours. Origin at nominal lower left. Outside offsets use negative coordinates. Segmented circles. No tabs. Raster pitch is independent of diameter.

01   TEXT AND IMAGES
Choose an installed font or PNG, JPEG or BMP. Vector text follows font edges, holes first. Choose outer shapes, holes or both. Inside offsets into the solid letter and outside into the surrounding space by the tool radius. Outside can produce negative coordinates. Raster fill is optional for text and standard for images. Vector width excludes margins. Check spacing with Tool width. Play shows order, not actual speed. Change threshold or pitch and regenerate. Save before changing source or language.

02   PCB
Single positive metric copper Gerber layer, positive coordinates with margin from axes. Limited to straight tracks with circular apertures and circular or rectangular pads. Approximate 0.04 mm isolation grid. No automatic mirroring or connectivity checks. Compare with KiCad and discard if distinct tracks merge.

03   PREVIEW
Open .nc files with explicit G21 G90 and G0/G1 moves. Slider starts at assumed X0 Y0 Z0. Bounds include rapids. No collision, material removal or spindle simulation.

04   EXPORT
Dry run first at clearance height. G54, Z0 on stock surface. Lower left frame origin for images and text. PCB retains Gerber origin. Multiple passes except PCB. Initial and final M5, no M3. Independent manual spindle only for cutting. Check offsets, clamps, limits, cutter and feeds in independent simulation and supervised dry run. No machine commands sent.";
 [STAThread] static int Main(string[] args){
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 bool test=testing=args.Contains("--test");
 try{using(var app=new Studio(args.Contains("en"))){
 if(test){
 Need(app.output.Contains("G0 Z5")&&!app.output.Contains("Z-"),"dry");
 app.Show();app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png"));}
  app.words.Text="B";app.width.Value=60;app.TextPath();Need(app.lastLoops==3,"B rings "+app.lastLoops);
 if(args.Contains("--sample"))File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"B-dry.nc"),app.output);app.loops.SelectedIndex=2;app.TextPath();Need(app.lastLoops==2,"B holes");
 app.loops.SelectedIndex=1;app.TextPath();Need(app.lastLoops==1,"B outer");
 app.words.Text="O";app.diam.Value=1;app.strategy.SelectedIndex=1;app.TextPath();Need(Math.Abs(app.x1-59.5)<.05,"inside O "+app.x1);
 app.strategy.SelectedIndex=2;app.TextPath();Need(Math.Abs(app.x0+.5)<.05,"outside O "+app.x0);
 app.strategy.SelectedIndex=3;app.TextPath();Need(app.pts.Count>100,"raster");app.strategy.SelectedIndex=0;app.loops.SelectedIndex=0;app.words.Text="MyMiniCNC";app.width.Value=80;app.TextPath();
 app.library=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"profile-test.tsv");
 app.records.Add(new[]{"Test","Demo","2","2","10000","0.02","55","0.23","0.1","0.3","5"});
 app.StoreRecords();app.StoreRecords();var saved=File.ReadAllLines(app.library);Need(saved.Length==1,"save");
 File.Delete(app.library);Directory.Delete(Path.GetDirectoryName(app.library));app.records[3]=saved[0].Split('\t');app.RefreshTools(3);Need(app.feed.Value==400&&app.diam.Value==2&&app.plunge.Value==55,"load");app.tools.SelectedIndex=1;
 app.ResetPath();app.Board(Example);Need(app.pts.Count>15,"pcb");app.operation.SelectedIndex=3;app.offset.SelectedIndex=1;app.Contour();Need(app.x1==79.5,"inside");app.offset.SelectedIndex=2;app.Contour();Need(app.x0==-.5,"outside");
 app.shape.SelectedIndex=1;app.Contour();Need(app.pts.Count>100,"circle");
 app.operation.SelectedIndex=0;app.rpm.Value=10000;app.chip.Value=.02M;Need(app.feed.Value==400,"rate");app.depth.Value=.23M;app.cut.Checked=true;app.TextPath();Need(app.output.Contains("Z-0.23"),"passes");Need(app.output.Contains("Z-0.1"),"cut");
 bool reject=false;try{app.Parse("G21 G90\nG2 X1");}catch{reject=true;}Need(reject,"arc");
 app.Parse("G21 G90\nG0 X2 Y3\nG1 X50 Y20");Need(app.x1==50&&app.y1==20,"bounds");
 return 0;}
 Application.Run(app);return 0;}}
 catch(Exception ex){if(test)File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-error.txt"),ex.ToString());else MessageBox.Show(ex.Message);return 1;}}
}
