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
class Studio:Form {
 static CultureInfo ci=CultureInfo.InvariantCulture;
 static Color ink=Color.FromArgb(14,24,34), navy=Color.FromArgb(26,43,58), mint=Color.FromArgb(100,231,196), white=Color.WhiteSmoke;
 bool en;
 string L(string a,string b){return en?b:a;}
 FlowLayoutPanel side=new FlowLayoutPanel();
 CanvasView canvas=new CanvasView();
 Label stat=new Label();
 TrackBar seek=new TrackBar();
 TextBox words=new TextBox();
 ComboBox fonts=new ComboBox();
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
 p.Controls.Add(new Label{Text=s,Width=169,Height=26,TextAlign=ContentAlignment.MiddleLeft});p.Controls.Add(n);side.Controls.Add(p);n.ValueChanged+=(o,e)=>ResetPath();return n;}
 void ResetPath(){output="";pts.Clear();save.Enabled=false;stat.Text=L("Genera o apri un percorso","Generate or open a path");seek.Maximum=0;canvas.Invalidate();}
 public Studio(bool english){
 en=english;Text="MyMiniCNC Studio   /   0.2.0   •   Windows";Font=new Font("Segoe UI",10);MinimumSize=new Size(880,600);Size=new Size(1200,820);StartPosition=FormStartPosition.CenterScreen;BackColor=ink;ForeColor=white;
 var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=61,BackColor=navy,Padding=new Padding(9,8,0,0),AutoScroll=true,WrapContents=false};
 top.Controls.Add(new Label{Text="◈  MyMiniCNC",Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=mint,Width=209,Height=39,TextAlign=ContentAlignment.MiddleLeft});
 top.Controls.Add(Btn(L("Apri G-code","Open G-code"),OpenCode,false));top.Controls.Add(Btn(L("Calcolatore","Calculator"),Calc,false));top.Controls.Add(Btn(L("Aiuto e progetto","Help & project"),HelpDesk,false));
 top.Controls.Add(Btn(en?"IT":"EN",()=>{if(MessageBox.Show(L("Riavviare in inglese? Salva prima i percorsi.","Restart in Italian? Save your paths first."),Text,MessageBoxButtons.YesNo)==DialogResult.Yes){Process.Start(Application.ExecutablePath,en?"it":"en");Close();}},false));
 save=Btn(L("Esporta .nc","Export .nc"),Export,true);top.Controls.Add(save);
 side.Dock=DockStyle.Left;side.Width=318;side.Padding=new Padding(12,5,0,12);side.BackColor=navy;side.FlowDirection=FlowDirection.TopDown;side.WrapContents=false;side.AutoScroll=true;
 Title(L("01    TESTO E IMMAGINI","01    TEXT & IMAGES"));words.Width=272;words.Text="MyMiniCNC";words.MaxLength=50;side.Controls.Add(words);
 fonts.Width=272;fonts.DropDownStyle=ComboBoxStyle.DropDownList;foreach(var f in FontFamily.Families)if(f.IsStyleAvailable(FontStyle.Regular))fonts.Items.Add(f.Name);fonts.SelectedItem="Arial";if(fonts.SelectedIndex<0)fonts.SelectedIndex=0;side.Controls.Add(fonts);
 width=Field(L("Larghezza mm","Width mm"),80,1,1000,1);spacing=Field(L("Passo righe mm","Line pitch mm"),0.25M,0.02M,5,2);threshold=Field(L("Soglia","Threshold"),150,1,254,0);
 var row=new FlowLayoutPanel{Width=280,Height=46,WrapContents=false};row.Controls.Add(Btn(L("Incidi testo","Engrave text"),TextPath,true));row.Controls.Add(Btn(L("Immagine","Image"),ImagePath,false));side.Controls.Add(row);
 Title("02    PCB  /  GERBER");diam=Field(L("Diametro reale mm","Effective Ø mm"),0.2M,0.1M,3,2);
 var pcb=new FlowLayoutPanel{Width=280,Height=46};pcb.Controls.Add(Btn("Gerber…",Gerber,false));pcb.Controls.Add(Btn(L("Esempio","Example"),()=>{ResetPath();Board(Example);},false));side.Controls.Add(pcb);
 Title(L("03    PARAMETRI COMUNI","03    COMMON SETTINGS"));safe=Field(L("Z libera mm","Clearance mm"),5,0.5M,100,2);depth=Field(L("Profondità mm","Depth mm"),0.1M,0.01M,5,2);feed=Field("XY mm/min",300,1,10000,0);plunge=Field("Z mm/min",60,1,2000,0);
 cut.Text=L("Incisione reale · singola passata","Real cut · single pass");cut.AutoSize=true;cut.ForeColor=Color.Orange;side.Controls.Add(cut);
 side.Controls.Add(new Label{Width=270,Height=90,Text=L("Predefinito: prova a vuoto a Z libera. Valori di esempio. Mandrino manuale. Rigenera dopo ogni modifica.","Default: dry run at clearance. Sample values. Manual spindle. Regenerate after each change.")});
 cut.CheckedChanged+=(o,e)=>ResetPath();words.TextChanged+=(o,e)=>ResetPath();fonts.SelectedIndexChanged+=(o,e)=>ResetPath();
 var mid=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16)};
 stat.Dock=DockStyle.Bottom;stat.Height=58;stat.TextAlign=ContentAlignment.MiddleLeft;seek.Dock=DockStyle.Bottom;seek.TickStyle=TickStyle.None;seek.ValueChanged+=(o,e)=>canvas.Invalidate();
 var cap=new Label{Dock=DockStyle.Top,Height=38,Text=L("VISTA XY    /    Verde  ·  avanzamento      Arancio  ·  rapido      Bianco  ·  posizione","XY VIEW    /    Green  ·  feed      Orange  ·  rapid      White  ·  position"),ForeColor=mint};
 canvas.Dock=DockStyle.Fill;canvas.Paint+=(o,e)=>Draw(e.Graphics);mid.Controls.Add(canvas);mid.Controls.Add(cap);mid.Controls.Add(seek);mid.Controls.Add(stat);
 Controls.Add(mid);Controls.Add(side);Controls.Add(top);ResetPath();TextPath();}
 void Draw(Graphics g){
 int w=canvas.Width,h=canvas.Height;g.Clear(ink);
 using(var grid=new Pen(navy)){for(int i=0;i<w;i+=28)g.DrawLine(grid,i,0,i,h);for(int j=0;j<h;j+=28)g.DrawLine(grid,0,j,w,j);}
 if(pts.Count<2||w<60||h<60)return;
 double k=Math.Min((w-48)/Math.Max(0.001,x1-x0),(h-48)/Math.Max(0.001,y1-y0));
 Func<Pt,PointF> to=p=>new PointF((float)(w/2+(p.x-(x1+x0)/2)*k),(float)(h/2-(p.y-(y1+y0)/2)*k));
 g.SmoothingMode=SmoothingMode.AntiAlias;
 using(var a=new Pen(mint,1.5f))using(var b=new Pen(Color.FromArgb(58,255,162,69),1)){
 b.DashStyle=DashStyle.Dash;for(int i=1;i<=seek.Value;i++)g.DrawLine(pts[i].rapid?b:a,to(pts[i-1]),to(pts[i]));}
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
 void OpenCode(){string f=Pick("G-code|*.nc;*.tap;*.gcode;*.txt");if(f==null)return;ResetPath();Parse(File.ReadAllText(f));}
 void Generate(List<List<PointF>> paths){
 Need(paths.Count>0,L("Nessun percorso","No path"));string z=F((double)safe.Value);
 StringBuilder b=new StringBuilder("G21 G90 G17 G94 G54\nM5\nG0 Z"+z+"\n");
 foreach(var path in paths){
 for(int i=0;i<path.Count;i++){
 b.AppendLine((i==0?"G0":"G1")+" X"+F(path[i].X)+" Y"+F(path[i].Y)+(i==0?"":" F"+feed.Value));
 if(i==0&&cut.Checked)b.AppendLine("G1 Z-"+F((double)depth.Value)+" F"+plunge.Value);}
 b.AppendLine("G0 Z"+z);Need(b.Length<3000000,L("Troppi segmenti","Too many segments"));}
 b.AppendLine("M5\nM30");string code=b.ToString();Parse(code);output=code;save.Enabled=true;}
 void Export(){if(output=="")return;
 if(MessageBox.Show(L("G54, Z0 sulla superficie. M5 iniziale e finale, nessun M3. Verifica mandrino, utensile, quote, staffe e limiti. Simula separatamente e prova a vuoto. Esportare?","G54, surface Z0. M5 at start and end, no M3. Check spindle, tool, offsets, clamps and limits. Simulate independently and dry run. Export?"),cut.Checked?"CUT":"DRY RUN",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 using(var d=new SaveFileDialog{Filter="G-code|*.nc",FileName=cut.Checked?"studio-cut.nc":"studio-dry.nc"})if(d.ShowDialog()==DialogResult.OK)File.WriteAllText(d.FileName,output,Encoding.ASCII);}
 void TextPath(){ResetPath();Need(words.Text.Trim().Length>0,"Text?");
 using(var font=new Font(fonts.Text,120,FontStyle.Regular,GraphicsUnit.Pixel))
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
 for(int i=0;i<3;i++){f.Controls.Add(new Label{Left=20,Top=24+45*i,Width=175,Text=new[]{"RPM",L("Taglienti","Flutes"),L("mm per dente","mm per tooth")}[i]});input[i]=new TextBox{Left=205,Top=22+45*i,Width=150};f.Controls.Add(input[i]);}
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
 const string Italian=@"MYMINICNC STUDIO   /   BETA 0.2   /   MIT

L’app gratuita funziona offline. I pulsanti qui sotto aprono risorse online. Per costruire la fresatrice apri Progetto CNC, acquista il pacchetto digitale e scaricalo dai tuoi acquisti su Cults3D. Componenti fisici esclusi.

01   TESTO E IMMAGINI
Scegli un font installato o un’immagine PNG, JPEG o BMP. Le aree scure vengono incise a righe. La larghezza include i margini. Cambia soglia o passo e rigenera. Salva prima di cambiare sorgente o lingua.

02   PCB
Importa un solo strato di rame Gerber metrico positivo con margine dagli assi e coordinate positive. Supporto parziale per linee rette con aperture circolari e piazzole circolari o rettangolari. Isolamento approssimato a griglia di 0,04 mm. Nessuna specchiatura automatica o verifica di connessioni. Confronta con KiCad. Se piste distinte si uniscono, scarta il file.

03   ANTEPRIMA
Apri un .nc con G21 G90 espliciti e movimenti lineari G0/G1. Il cursore mostra i passi da un’origine iniziale presunta X0 Y0 Z0. Le dimensioni includono i rapidi. Nessuna simulazione di urti, asportazione o mandrino.

04   ESPORTAZIONE
Prima prova a vuoto a quota libera. G54, Z0 sulla superficie. Testo e immagini partono dal bordo inferiore sinistro del riquadro. PCB mantiene l’origine Gerber. Una sola passata. M5 iniziale e finale, nessun M3. Solo mandrino indipendente manuale per taglio reale. Verifica quote, limiti, staffaggi, utensile e avanzamenti con simulazione indipendente e prova a vuoto sorvegliata. Nessun comando inviato alla macchina.";
 const string English=@"MYMINICNC STUDIO   /   BETA 0.2   /   MIT

The free app runs offline. Links below open online resources. To build the CNC, open CNC plans and download the digital project from your Cults3D purchases after checkout. Hardware sold separately.

01   TEXT AND IMAGES
Choose an installed font or PNG, JPEG or BMP. Dark areas become horizontal engraving passes. Width includes margins. Change threshold or pitch and regenerate. Save before changing source or language.

02   PCB
Single positive metric copper Gerber layer, positive coordinates with margin from axes. Limited to straight tracks with circular apertures and circular or rectangular pads. Approximate 0.04 mm isolation grid. No automatic mirroring or connectivity checks. Compare with KiCad and discard if distinct tracks merge.

03   PREVIEW
Open .nc files with explicit G21 G90 and G0/G1 moves. Slider starts at assumed X0 Y0 Z0. Bounds include rapids. No collision, material removal or spindle simulation.

04   EXPORT
Dry run first at clearance height. G54, Z0 on stock surface. Lower left frame origin for images and text. PCB retains Gerber origin. Single pass. Initial and final M5, no M3. Independent manual spindle only for cutting. Check offsets, clamps, limits, cutter and feeds in independent simulation and supervised dry run. No machine commands sent.";
 [STAThread] static int Main(string[] args){
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 bool test=args.Contains("--test");
 try{using(var app=new Studio(args.Contains("en"))){
 if(test){
 Need(app.output.Contains("G0 Z5")&&!app.output.Contains("Z-"),"dry");
 app.Show();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png"));}
 app.ResetPath();app.Board(Example);Need(app.pts.Count>15,"pcb");app.cut.Checked=true;app.TextPath();Need(app.output.Contains("Z-0.1"),"cut");
 bool reject=false;try{app.Parse("G21 G90\nG2 X1");}catch{reject=true;}Need(reject,"arc");
 app.Parse("G21 G90\nG0 X2 Y3\nG1 X50 Y20");Need(app.x1==50&&app.y1==20,"bounds");
 return 0;}
 Application.Run(app);return 0;}}
 catch(Exception ex){if(test)File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-error.txt"),ex.ToString());else MessageBox.Show(ex.Message);return 1;}}
}
