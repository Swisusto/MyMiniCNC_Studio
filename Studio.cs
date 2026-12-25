using System;
using System.IO;
using System.Xml;
using System.Drawing.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
using W=System.Windows;
using M=System.Windows.Media;

static class SimpleSvg {
 static readonly CultureInfo CI=CultureInfo.InvariantCulture;
 const string Number=@"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?";
 static void Check(bool good,string message){if(!good)throw new FormatException(message);}
 static double Num(string s){double n;Check(double.TryParse(s,NumberStyles.Float,CI,out n)&&!double.IsNaN(n)&&!double.IsInfinity(n)&&Math.Abs(n)<=1000000,"Invalid CAD coordinate");return n;}
 static double[] Values(string s){var ms=Regex.Matches(s,Number);Check(Regex.IsMatch(Regex.Replace(s,Number,""),@"\A[\s,]*\z"),"Invalid CAD values");return ms.Cast<Match>().Select(m=>Num(m.Value)).ToArray();}
 static double Attr(XmlElement e,string k,double fallback=0){return e.HasAttribute(k)?Num(e.GetAttribute(k)):fallback;}
 static double Mm(string s){var m=Regex.Match(s.Trim(),"^("+Number+@")(mm|cm|in|pt|pc|px)?$");Check(m.Success,"SVG physical length required");var n=Num(m.Groups[1].Value);string u=m.Groups[2].Value;return n*(u=="mm"?1:u=="cm"?10:u=="in"?25.4:u=="pt"?25.4/72:u=="pc"?25.4/6:25.4/96);}
 static PointF Pt(double x,double y){Check(!double.IsNaN(x)&&!double.IsNaN(y)&&Math.Abs(x)<=10000&&Math.Abs(y)<=10000,"CAD coordinate exceeds 10000 mm");return new PointF((float)x,(float)y);}
 static void Add(List<List<PointF>> paths,List<PointF> path,ref long count){
  Check(path.Count>=2&&path.Any(p=>p!=path[0]),"Degenerate CAD path");count+=path.Count+3;Check(count<119000&&paths.Count<10000,"CAD path exceeds complexity budget");paths.Add(path);
 }
 static M.Matrix Transform(string raw){
  var result=M.Matrix.Identity;var ms=Regex.Matches(raw,@"([A-Za-z]+)\s*\(([^()]*)\)");
  Check(Regex.IsMatch(Regex.Replace(raw,@"([A-Za-z]+)\s*\(([^()]*)\)",""),@"\A[\s,]*\z"),"Invalid SVG transform");
  foreach(Match m in ms){var a=Values(m.Groups[2].Value);var t=M.Matrix.Identity;switch(m.Groups[1].Value){
   case "matrix":Check(a.Length==6,"matrix");t=new M.Matrix(a[0],a[1],a[2],a[3],a[4],a[5]);break;
   case "translate":Check(a.Length==1||a.Length==2,"translate");t.Translate(a[0],a.Length==2?a[1]:0);break;
   case "scale":Check(a.Length==1||a.Length==2,"scale");t.Scale(a[0],a.Length==2?a[1]:a[0]);break;
   case "rotate":Check(a.Length==1||a.Length==3,"rotate");if(a.Length==1)t.Rotate(a[0]);else t.RotateAt(a[0],a[1],a[2]);break;
   case "skewX":Check(a.Length==1,"skewX");t.Skew(a[0],0);break;
   case "skewY":Check(a.Length==1,"skewY");t.Skew(0,a[0]);break;
   default:throw new FormatException("SVG transform "+m.Groups[1].Value);
  }t.Append(result);result=t;}
  Check(result.HasInverse,"Singular SVG transform");return result;
 }
 internal static List<List<PointF>> Svg(string xml){
  var doc=new XmlDocument{XmlResolver=null};using(var sr=new StringReader(xml))using(var rd=XmlReader.Create(sr,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000}))doc.Load(rd);
  var root=doc.DocumentElement;Check(root!=null&&root.LocalName=="svg"&&root.NamespaceURI=="http://www.w3.org/2000/svg","SVG root");
  Check(root.HasAttribute("width")&&root.HasAttribute("height"),"SVG width and height required");
  double w=Mm(root.GetAttribute("width")),h=Mm(root.GetAttribute("height"));Check(w>0&&h>0&&w<=10000&&h<=10000,"SVG physical dimensions");
  double[] box=root.HasAttribute("viewBox")?Values(root.GetAttribute("viewBox")):new[]{0.0,0.0,w*96/25.4,h*96/25.4};
  Check(box.Length==4&&box[2]>0&&box[3]>0,"SVG viewBox");
  var par=root.GetAttribute("preserveAspectRatio").Trim();double sx=w/box[2],sy=h/box[3],ox=0,oy=0;
  if(par!="none"){
   if(par=="")par="xMidYMid meet";var a=par.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
   Check(a.Length<=2&&Regex.IsMatch(a[0],"^x(Min|Mid|Max)Y(Min|Mid|Max)$")&&(a.Length==1||a[1]=="meet"),"SVG slice alignment not supported");
   double s=Math.Min(sx,sy);ox=(w-box[2]*s)*(a[0].StartsWith("xMin")?0:a[0].StartsWith("xMid")?.5:1);oy=(h-box[3]*s)*(a[0].EndsWith("YMin")?0:a[0].EndsWith("YMid")?.5:1);sx=sy=s;
  }
  var physical=new M.Matrix(sx,0,0,-sy,ox-box[0]*sx,h-oy+box[1]*sy);
  var paths=new List<List<PointF>>();long count=0;int nodes=0;
  Action<XmlElement,M.Matrix,int> visit=null;visit=(e,parent,level)=>{
   Check(level<=32&&++nodes<=30000&&e.NamespaceURI==root.NamespaceURI,"SVG nesting or namespace");
   // CSS and effects are not silently ignored. Paint-only inline declarations
   // from common vector editors are accepted; geometry-changing ones are not.
   foreach(string blocked in new[]{"clip-path","mask","filter","marker-start","marker-mid","marker-end","stroke-dasharray","class","display","visibility"})Check(!e.HasAttribute(blocked),"Unsupported SVG attribute: "+blocked);
   if(e.HasAttribute("style"))foreach(string decl in e.GetAttribute("style").Split(';')){
    if(String.IsNullOrWhiteSpace(decl))continue;var kv=decl.Split(new[]{':'},2);
    Check(kv.Length==2&&new[]{"fill","stroke","stroke-width","stroke-linecap","stroke-linejoin","stroke-miterlimit","fill-rule","fill-opacity","stroke-opacity","opacity","paint-order"}.Contains(kv[0].Trim())&&!kv[1].Contains("url("),"SVG style changes unsupported geometry");
   }
   var t=Transform(e.GetAttribute("transform"));t.Append(parent);M.Geometry geo=null;
   switch(e.LocalName){
    case "svg":Check(level==0,"Nested SVG");goto case "g";
    case "g":foreach(XmlNode n in e.ChildNodes)if(n is XmlElement)visit((XmlElement)n,t,level+1);return;
    case "title":case "desc":case "metadata":return;
    case "path":geo=M.Geometry.Parse(e.GetAttribute("d"));break;
    case "circle":case "ellipse":{
     double rx=Attr(e,e.LocalName=="circle"?"r":"rx"),ry=Attr(e,e.LocalName=="circle"?"r":"ry");Check(rx>0&&ry>0,"SVG radius");geo=new M.EllipseGeometry(new W.Point(Attr(e,"cx"),Attr(e,"cy")),rx,ry);break;}
    case "rect":{
     double rw=Attr(e,"width"),rh=Attr(e,"height"),rx=Attr(e,"rx",Attr(e,"ry")),ry=Attr(e,"ry",rx);
     Check(rw>0&&rh>0&&rx>=0&&ry>=0,"SVG rect");geo=new M.RectangleGeometry(new W.Rect(Attr(e,"x"),Attr(e,"y"),rw,rh),Math.Min(rx,rw/2),Math.Min(ry,rh/2));break;}
    case "line":geo=new M.LineGeometry(new W.Point(Attr(e,"x1"),Attr(e,"y1")),new W.Point(Attr(e,"x2"),Attr(e,"y2")));break;
    case "polyline":case "polygon":{var a=Values(e.GetAttribute("points"));Check(a.Length>=4&&a.Length%2==0,"SVG points");var figure=new M.PathFigure{StartPoint=new W.Point(a[0],a[1]),IsClosed=e.LocalName=="polygon",IsFilled=false};for(int i=2;i<a.Length;i+=2)figure.Segments.Add(new M.LineSegment(new W.Point(a[i],a[i+1]),true));geo=new M.PathGeometry(new[]{figure});break;}
    default:throw new FormatException("Unsupported SVG element: "+e.LocalName+" (convert to paths)");
   }
   // Geometry.Parse may return a frozen WPF Freezable; clone before changing its transform.
   if(geo.IsFrozen)geo=geo.Clone();
   geo.Transform=new M.MatrixTransform(t);
   var flat=geo.GetFlattenedPathGeometry(.015,M.ToleranceType.Absolute);
   foreach(var f in flat.Figures){
    var p=new List<PointF>();Action<W.Point> v=q=>{var pt=Pt(q.X,q.Y);if(p.Count==0||p.Last()!=pt)p.Add(pt);};
    v(f.StartPoint);foreach(var seg in f.Segments){var line=seg as M.LineSegment;if(line!=null)v(line.Point);else{var poly=seg as M.PolyLineSegment;Check(poly!=null,"Flattened SVG segment");foreach(var q in poly.Points)v(q);}}
    if(f.IsClosed&&p.Last()!=p[0])p.Add(p[0]);Add(paths,p,ref count);
   }
  };
  visit(root,physical,0);Check(paths.Count>0,"No SVG geometry");return paths;
 }
 static double Dist(PointF a,PointF b){double x=(double)a.X-b.X,y=(double)a.Y-b.Y;return Math.Sqrt(x*x+y*y);}
 internal static double Travel(List<List<PointF>> paths){var pos=new PointF(0,0);double d=0;foreach(var p in paths){d+=Dist(pos,p[0]);pos=p.Last();}return d;}
 // Greedy nearest endpoints; reversing an open path is permissible only for
 // this centerline preview. Closed paths retain orientation and exact segments.
 internal static List<List<PointF>> Optimize(List<List<PointF>> src){
  Check(src!=null&&src.Count>0&&src.Count<=4000,"Path optimizer: 1–4000 paths");
  var remaining=src.Select(p=>new List<PointF>(p)).ToList();var result=new List<List<PointF>>();var pos=new PointF(0,0);
  while(remaining.Count>0){
   int best=0;bool rev=false;double min=Double.MaxValue;
   for(int i=0;i<remaining.Count;i++){var p=remaining[i];double a=Dist(pos,p[0]),b=p[0]==p.Last()?Double.MaxValue:Dist(pos,p.Last());if(Math.Min(a,b)<min){min=Math.Min(a,b);best=i;rev=b<a;}}
   var chosen=remaining[best];remaining.RemoveAt(best);if(rev)chosen.Reverse();result.Add(chosen);pos=chosen.Last();
  }
  return Travel(result)<=Travel(src)?result:src.Select(p=>new List<PointF>(p)).ToList();
 }
 internal static void SelfTest(){
  string svg="<svg xmlns='http://www.w3.org/2000/svg' width='40mm' height='20mm' viewBox='0 0 40 20'><g transform='translate(2 3) scale(2)'><path d='M1,1 l4,0 q2,1 3,2 a2,2 0 0 1 4,0'/></g><ellipse cx='20' cy='10' rx='3' ry='2'/><rect x='30' y='3' width='8' height='6' rx='1'/></svg>";
  var p=Svg(svg);Check(p.Count==3&&p[0].Count>8&&Dist(p[0][0],new PointF(4,15))<.001&&p[1][0]==p[1].Last(),"SVG transformed curves and closed shapes");
  var x=new List<List<PointF>>{new List<PointF>{new PointF(100,0),new PointF(101,0)},new List<PointF>{new PointF(2,0),new PointF(1,0)},new List<PointF>{new PointF(4,0),new PointF(5,0)}};
  var o=Optimize(x);Check(o.Count==3&&o[0][0].X==1&&Travel(o)<Travel(x),"Centerline rapid travel optimization");
  bool refused=false;try{Svg(svg.Replace("<ellipse","<ellipse clip-path='url(#clip)'"));}catch(FormatException){refused=true;}Check(refused,"SVG clip rejected");
 }
}


// Shared positive-polarity Gerber aperture/region geometry. Unsupported syntax
// is rejected, never replaced with an assumed circle or bounding rectangle.
static class GerberGeometry {
 const double Tolerance=.0005;
 static void Check(bool ok,string msg){if(!ok)throw new FormatException("Gerber: "+msg);}
 static double Number(string s){double n;Check(double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!Double.IsNaN(n)&&!Double.IsInfinity(n)&&Math.Abs(n)<=1000000,"invalid number");return n;}
 internal static Dictionary<string,string[]> Macros(ref string src){
  var definitions=new Dictionary<string,string[]>(StringComparer.Ordinal);
  src=Regex.Replace(src,@"%AM([A-Za-z_][A-Za-z0-9_.-]{0,63})\*([^%]*)%",m=>{
   var lines=m.Groups[2].Value.Split('*').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
   Check(definitions.Count<128&&lines.Length>0&&lines.Length<=256&&!definitions.ContainsKey(m.Groups[1].Value),"macro complexity or duplicate");
   definitions.Add(m.Groups[1].Value,lines);return "";
  });return definitions;
 }
 sealed class Expression {
  readonly string s;readonly Dictionary<int,double> vars;int i,steps;internal Expression(string text,Dictionary<int,double> v){s=Regex.Replace(text,@"\s","");vars=v;Check(s.Length>0&&s.Length<=256,"macro expression length");}
  double Bound(double n){Check(++steps<=512&&!Double.IsNaN(n)&&!Double.IsInfinity(n)&&Math.Abs(n)<=1000000,"macro calculation range");return n;}
  internal double Read(){double n=Sum(0);Check(i==s.Length,"macro expression");return n;}
  double Sum(int depth){Check(depth<24,"macro expression nesting");double n=Product(depth);while(i<s.Length&&(s[i]=='+'||s[i]=='-')){char op=s[i++];double q=Product(depth);n=Bound(op=='+'?n+q:n-q);}return n;}
  double Product(int depth){double n=Atom(depth);while(i<s.Length&&(s[i]=='x'||s[i]=='X'||s[i]=='/')){char op=s[i++];double q=Atom(depth);Check(op!='/'||q!=0,"macro division by zero");n=Bound(op=='/'?n/q:n*q);}return n;}
  double Atom(int depth){Check(i<s.Length&&depth<24,"macro expression");char c=s[i];if(c=='+'||c=='-'){i++;double n=Atom(depth+1);return Bound(c=='-'?-n:n);}
   if(c=='('){i++;double n=Sum(depth+1);Check(i<s.Length&&s[i++]==')',"macro parentheses");return n;}
   if(c=='$'){i++;int start=i;while(i<s.Length&&Char.IsDigit(s[i]))i++;int v=0;Check(i>start&&int.TryParse(s.Substring(start,i-start),out v)&&v>=1&&v<=256,"macro variable");double n;return vars.TryGetValue(v,out n)?n:0;}
   int p=i;while(i<s.Length&&(Char.IsDigit(s[i])||s[i]=='.'))i++;Check(i>p,"macro operand");return Number(s.Substring(p,i-p));
  }
 }
 static M.Geometry Polygon(IList<W.Point> points,bool closed=true){Check(points.Count>=3&&points.Count<=50000,"polygon vertices");var g=new M.StreamGeometry{FillRule=M.FillRule.EvenOdd};using(var c=g.Open()){c.BeginFigure(points[0],true,closed);c.PolyLineTo(points.Skip(1).ToList(),true,false);}return g;}
 static M.Geometry Transform(M.Geometry shape,M.Matrix matrix){var g=shape.Clone();var old=g.Transform==null?M.Matrix.Identity:g.Transform.Value;old.Append(matrix);g.Transform=new M.MatrixTransform(old);return g;}
 internal static M.Geometry Place(M.Geometry shape,W.Point at,bool mirror){return Transform(shape,new M.Matrix(mirror?-1:1,0,0,1,at.X,at.Y));}
 internal static W.Rect Bounds(M.Geometry shape,W.Point at){var r=shape.Bounds;r.Offset(at.X,at.Y);return r;}
 static M.Geometry Rotate(M.Geometry shape,double angle){Check(Math.Abs(angle)<=360000,"macro rotation");var m=M.Matrix.Identity;m.Rotate(angle);return Transform(shape,m);}
 static M.Geometry Box(double cx,double cy,double width,double height){Check(width>0&&height>0,"invalid rectangular aperture");return new M.RectangleGeometry(new W.Rect(cx-width/2,cy-height/2,width,height));}
 static M.Geometry Vector(W.Point a,W.Point b,double width){Check(width>0&&(b-a).Length>1e-10,"invalid vector primitive");var n=b-a;n.Normalize();var d=new W.Vector(-n.Y,n.X)*(width/2);return Polygon(new[]{a+d,b+d,b-d,a-d});}
 static M.Geometry Combine(M.Geometry a,M.Geometry b,bool dark){return M.Geometry.Combine(a,b,dark?M.GeometryCombineMode.Union:M.GeometryCombineMode.Exclude,null,Tolerance,M.ToleranceType.Absolute);}
 // Read exactly the supported standard primitives and AM expression syntax.
 internal static M.Geometry Aperture(string type,string arguments,double units,Dictionary<string,string[]> macros){
  Check(units==1||units==25.4,"missing aperture unit");var p=String.IsNullOrEmpty(arguments)?new double[0]:arguments.Split('X').Select(Number).ToArray();Check(p.Length<=256,"aperture parameter count");
  M.Geometry shape=null;
  if(type=="O"){Check(p.Length==2&&p[0]>0&&p[1]>0,"obround aperture");double w=p[0]*units,h=p[1]*units,r=Math.Min(w,h)/2;shape=new M.RectangleGeometry(new W.Rect(-w/2,-h/2,w,h),r,r);}
  else if(type=="P"){Check(p.Length>=2&&p.Length<=3&&p[0]>0&&p[1]==Math.Floor(p[1])&&p[1]>=3&&p[1]<=12,"polygon aperture");int n=(int)p[1];double rot=p.Length==3?p[2]*Math.PI/180:0,r=p[0]*units/2;shape=Polygon(Enumerable.Range(0,n).Select(i=>new W.Point(r*Math.Cos(rot+i*2*Math.PI/n),r*Math.Sin(rot+i*2*Math.PI/n))).ToList());}
  else{
   string[] lines;Check(macros.TryGetValue(type,out lines),"unsupported aperture "+type);
   var vars=new Dictionary<int,double>();for(int i=0;i<p.Length;i++)vars[i+1]=p[i];
   foreach(string raw in lines){var line=raw.Trim();if(line.StartsWith("0"))continue;
    if(line.StartsWith("$")){var m=Regex.Match(line,@"^\$(\d+)\s*=\s*(.+)$");int key=0;Check(m.Success&&int.TryParse(m.Groups[1].Value,out key)&&key>=1&&key<=256,"macro assignment");vars[key]=new Expression(m.Groups[2].Value,vars).Read();continue;}
    var a=line.Split(',');Check(a.Length>=2&&a.Length<=1024,"macro primitive");int code;Check(int.TryParse(a[0],out code),"macro primitive code");
    var q=a.Skip(1).Select(x=>new Expression(x,vars).Read()).ToArray();Check(q.Length>=1&&(q[0]==0||q[0]==1),"macro exposure");
    Func<int,double> u=i=>q[i]*units;M.Geometry part=null;double rotation=0;
    if(code==1){Check(q.Length==4||q.Length==5,"circle primitive");Check(u(1)>0,"circle diameter");part=new M.EllipseGeometry(new W.Point(u(2),u(3)),u(1)/2,u(1)/2);if(q.Length==5)rotation=q[4];}
    else if(code==20){Check(q.Length==7,"vector primitive");part=Vector(new W.Point(u(2),u(3)),new W.Point(u(4),u(5)),u(1));rotation=q[6];}
    else if(code==21){Check(q.Length==6,"centre-line primitive");part=Box(u(3),u(4),u(1),u(2));rotation=q[5];}
    else if(code==4){Check(q.Length>=9&&q[1]==Math.Floor(q[1])&&q[1]>=3&&q[1]<=256&&q.Length==2+2*((int)q[1]+1)+1,"outline primitive");int n=(int)q[1];var v=Enumerable.Range(0,n+1).Select(i=>new W.Point(u(2+i*2),u(3+i*2))).ToList();Check((v[0]-v.Last()).Length<=1e-8,"macro outline not closed");part=Polygon(v);rotation=q.Last();}
    else if(code==5){Check(q.Length==6&&q[1]==Math.Floor(q[1])&&q[1]>=3&&q[1]<=12&&u(4)>0,"polygon primitive");int n=(int)q[1];part=Polygon(Enumerable.Range(0,n).Select(i=>new W.Point(u(2)+u(4)/2*Math.Cos(i*2*Math.PI/n),u(3)+u(4)/2*Math.Sin(i*2*Math.PI/n))).ToList());rotation=q[5];}
    else throw new FormatException("Gerber: unsupported aperture macro primitive "+code);
    part=Rotate(part,rotation);Check(!part.Bounds.IsEmpty&&part.Bounds.Width<=100&&part.Bounds.Height<=100&&Math.Abs(part.Bounds.Left)<=100&&Math.Abs(part.Bounds.Top)<=100,"macro primitive outside aperture limits");
    if(q[0]==1)shape=shape==null?part:Combine(shape,part,true);else if(shape!=null)shape=Combine(shape,part,false);
   }
  }
  Check(shape!=null&&!shape.Bounds.IsEmpty&&shape.Bounds.Width>0&&shape.Bounds.Height>0&&shape.Bounds.Width<=100&&shape.Bounds.Height<=100&&shape.GetArea(Tolerance,M.ToleranceType.Absolute)>0,"empty or invalid aperture");if(shape.CanFreeze)shape.Freeze();return shape;
 }
 internal static List<W.Point> Arc(W.Point a,W.Point b,double i,double j,bool clockwise){
  var o=a+new W.Vector(i,j);double r=(a-o).Length,r1=(b-o).Length;Check(r>=.0005&&r<=500&&Math.Abs(r-r1)<=.002,"arc centre/radius");
  double start=Math.Atan2(a.Y-o.Y,a.X-o.X),end=Math.Atan2(b.Y-o.Y,b.X-o.X),s=end-start;if(clockwise){while(s>=0)s-=2*Math.PI;}else while(s<=0)s+=2*Math.PI;
  double max=2*Math.Acos(Math.Max(-1,1-Tolerance/r));int n=Math.Max(2,(int)Math.Ceiling(Math.Abs(s)/max));Check(n<=10000,"arc vertex limit");
  var pts=new List<W.Point>{a};for(int k=1;k<n;k++){double t=start+s*k/n;pts.Add(new W.Point(o.X+r*Math.Cos(t),o.Y+r*Math.Sin(t)));}pts.Add(b);return pts;
 }
 internal static M.Geometry Region(List<List<W.Point>> rings){Check(rings.Count>0&&rings.Count<=128&&rings.Sum(x=>(long)x.Count)<=50000,"region complexity");var g=new M.StreamGeometry{FillRule=M.FillRule.EvenOdd};using(var c=g.Open())foreach(var ring in rings){Check(ring.Count>=4&&(ring[0]-ring.Last()).Length<=.00001,"region contour not closed");c.BeginFigure(ring[0],true,true);c.PolyLineTo(ring.Skip(1).ToList(),true,false);}
  Check(!g.Bounds.IsEmpty&&g.GetArea(Tolerance,M.ToleranceType.Absolute)>0,"empty region");g.Freeze();return g;
 }
 internal static M.Geometry CurvedStroke(IList<W.Point> points,double width){var g=new M.StreamGeometry();using(var c=g.Open()){c.BeginFigure(points[0],false,false);c.PolyLineTo(points.Skip(1).ToList(),true,false);}return g.GetWidenedPathGeometry(new M.Pen(M.Brushes.Black,width+.002){StartLineCap=M.PenLineCap.Round,EndLineCap=M.PenLineCap.Round,LineJoin=M.PenLineJoin.Round},Tolerance,M.ToleranceType.Absolute);}
 internal static string TestGerber="%FSLAX46Y46*%%MOMM*%%LPD*%%AMRounded*4,1,4,-.75,-.55,.75,-.55,.75,.55,-.75,.55,-.75,-.55,0*1,1,$1+$1,-.75,-.55*1,1,$1+$1,.75,-.55*1,1,$1+$1,.75,.55*1,1,$1+$1,-.75,.55*20,1,$1+$1,-.75,-.55,.75,-.55,0*20,1,$1+$1,.75,-.55,.75,.55,0*20,1,$1+$1,.75,.55,-.75,.55,0*20,1,$1+$1,-.75,.55,-.75,-.55,0*%%ADD10Rounded,.25*%%ADD11C,.2*%D10*X2000000Y2000000D03*D11*X6000000Y2000000D02*G75*G02*X4000000Y2000000I-1000000J0D01*G01*G36*X10000000Y2000000D02*X14000000Y2000000D01*X14000000Y6000000D01*X10000000Y6000000D01*X10000000Y2000000D01*G37*M02*";
}

static class FreeCamKernel {
 internal const double Tol=.005, Guard=.025;
 static readonly CultureInfo CI=CultureInfo.InvariantCulture;
 internal static void Check(bool ok,string msg){if(!ok)throw new FormatException(msg);}
 internal static double Num(string s){double v;if(!double.TryParse(s,NumberStyles.Float,CI,out v)||Double.IsNaN(v)||Double.IsInfinity(v)||Math.Abs(v)>10000000000d)throw new FormatException("Invalid number: "+s);return v;}
 internal static string F(double d){return d.ToString("0.####",CI);}
 internal static double Width(double tip,double angle,double depth,double body){
  Check(tip>=0&&angle>0&&angle<180&&depth>0&&body>0&&tip<=body,"V-bit: check tip, included angle, body diameter and depth.");
  double d=tip+2*depth*Math.Tan(angle*Math.PI/360);
  Check(d<=body+1e-8,"Depth exceeds the conical cutting geometry.");return d;
 }
 internal static List<double> Depths(double total,double step,bool multiple){
  Check(total>0&&step>0&&total<=100,"Invalid machining depth / step.");
  int n=multiple?(int)Math.Ceiling(total/step-1e-9):1;Check(n>=1&&n<=200,"Maximum 200 depth passes.");
  return Enumerable.Range(1,n).Select(i=>multiple?Math.Min(i*step,total):total).ToList();
 }
 internal sealed class Feature { internal W.Point A,B; internal double X,Y;internal bool Rect,Flash;internal string Net;internal M.Geometry Shape;internal List<W.Point> Curve; }
 internal sealed class Gerber {internal List<Feature> Items=new List<Feature>();internal bool Bottom;}
 internal sealed class Board {internal Gerber Copper;internal W.Rect Bounds;internal double Margin;internal bool Mirror;internal W.Point Map(W.Point p){return new W.Point(Margin+(Mirror?Bounds.Right-p.X:p.X-Bounds.Left),Margin+p.Y-Bounds.Top);}}
 static W.Point Coords(Match m,W.Point? last,double dx,double dy){
  Check(last.HasValue||(m.Groups[1].Success&&m.Groups[2].Success),"First position needs X and Y.");
  var p=new W.Point(m.Groups[1].Success?Num(m.Groups[1].Value)/dx:last.Value.X,m.Groups[2].Success?Num(m.Groups[2].Value)/dy:last.Value.Y);
  Check(Math.Abs(p.X)<=100000&&Math.Abs(p.Y)<=100000,"Coordinate range");return p;
 }
 internal static Gerber ReadGerber(string src){
  Check(src.Length<=16000000,"Gerber file too large.");
  var macros=GerberGeometry.Macros(ref src);var shapes=new Dictionary<int,M.Geometry>();var result=new Gerber();var aps=new Dictionary<int,double[]>();int ap=0,mode=0;double dx=0,dy=0,units=0;bool end=false,polarity=true;string net=null;W.Point? previous=null;int interpolation=1;bool multiQuadrant=false,inRegion=false;var region=new List<List<W.Point>>();int vertices=0;
  foreach(string raw in src.Replace("%","").Split('*')){
   string s=raw.Trim();if(s.Length==0)continue;Check(!end,"Data after M02");
   if(s.StartsWith("G04"))continue;
   if(s.StartsWith("TF.")){if(s.StartsWith("TF.FileFunction,Copper")&&s.EndsWith(",Bot"))result.Bottom=true;
    if(s.StartsWith("TF.FilePolarity,"))Check(s=="TF.FilePolarity,Positive","Negative Gerber polarity is not supported.");continue;}
   if(s.StartsWith("TO.N,")){net=s.Substring(5);continue;}
   if(s=="TD"||s=="TD.N"){net=null;continue;}
   if(s.StartsWith("TA.")||s.StartsWith("TO.")||s.StartsWith("TD."))continue;
   if(s=="M02"){end=true;continue;} if(s=="MOMM"||s=="MOIN"){Check(units==0,"Multiple unit definitions");units=s=="MOMM"?1:25.4;continue;}
   if(s=="LPD"){polarity=true;continue;} if(s=="LPC"){polarity=false;throw new FormatException("Clear polarity not supported.");}
   if(s=="G01"||s=="G1"){interpolation=1;continue;}
   if(s=="G02"||s=="G2"){interpolation=2;continue;}if(s=="G03"||s=="G3"){interpolation=3;continue;}if(s=="G75"){multiQuadrant=true;continue;}if(s=="G74"){multiQuadrant=false;continue;}
   if(s=="G36"){Check(!inRegion,"Invalid region start");inRegion=true;region.Clear();continue;}
   if(s=="G37"){Check(inRegion,"Unexpected region end");var shape=GerberGeometry.Region(region);result.Items.Add(new Feature{A=new W.Point(0,0),B=new W.Point(0,0),Flash=true,Shape=shape,X=shape.Bounds.Width,Y=shape.Bounds.Height,Net=net});inRegion=false;region.Clear();Check(result.Items.Count<=3500,"Gerber feature limit 3500.");continue;}
   Match m=Regex.Match(s,@"^FSLAX([1-6])([1-6])Y([1-6])([1-6])$");
   if(m.Success){dx=Math.Pow(10,Num(m.Groups[2].Value));dy=Math.Pow(10,Num(m.Groups[4].Value));continue;}
   m=Regex.Match(s,@"^ADD(\d+)([CR]),([\d.]+)(?:X([\d.]+))?$");
   if(m.Success){Check(units>0,"Aperture unit missing");var rect=m.Groups[2].Value=="R";Check(rect==m.Groups[4].Success,"Unsupported aperture");double x=Num(m.Groups[3].Value)*units,y=rect?Num(m.Groups[4].Value)*units:x;Check(x>0&&y>0&&x<=100&&y<=100,"Aperture size");aps.Add(int.Parse(m.Groups[1].Value),new[]{x,y,rect?1d:0d});continue;}
   m=Regex.Match(s,@"^ADD(\d+)([A-Za-z_][A-Za-z0-9_.-]*)(?:,(.*))?$");
   if(m.Success){Check(units>0,"Aperture unit missing");int id=int.Parse(m.Groups[1].Value);var shape=GerberGeometry.Aperture(m.Groups[2].Value,m.Groups[3].Value,units,macros);shapes.Add(id,shape);aps.Add(id,new[]{shape.Bounds.Width,shape.Bounds.Height,2d});continue;}
   if(Regex.IsMatch(s,@"^D[1-9]\d+$")&&int.Parse(s.Substring(1))>=10){ap=int.Parse(s.Substring(1));continue;}
   if(Regex.IsMatch(s,@"^D0?[123]$")){mode=int.Parse(s.Substring(1));continue;}
   var prefix=Regex.Match(s,@"^G0?([123])(?=[XYIJ])");if(prefix.Success){interpolation=int.Parse(prefix.Groups[1].Value);s=s.Substring(prefix.Length);}
   m=Regex.Match(s,@"^(?:X([+-]?\d+))?(?:Y([+-]?\d+))?(?:I([+-]?\d+))?(?:J([+-]?\d+))?(?:D0?([123]))?$");
   Check(m.Success&&(m.Groups[1].Success||m.Groups[2].Success||m.Groups[3].Success||m.Groups[4].Success)&&units>0&&dx>0&&dy>0&&polarity&&(inRegion||aps.ContainsKey(ap)),"Unsupported Gerber command: "+s);
   if(m.Groups[5].Success)mode=int.Parse(m.Groups[5].Value);Check(mode>=1&&mode<=3,"Missing operation");
   W.Point p=Coords(m,previous,dx,dy);var q=new W.Point(p.X*units,p.Y*units);double[] a=inRegion?null:aps[ap];List<W.Point> curve=null;
   if(mode==1&&interpolation!=1){Check(previous.HasValue&&multiQuadrant&&(m.Groups[3].Success||m.Groups[4].Success),"Only valid multi-quadrant arcs supported");var start=new W.Point(previous.Value.X*units,previous.Value.Y*units);curve=GerberGeometry.Arc(start,q,m.Groups[3].Success?Num(m.Groups[3].Value)/dx*units:0,m.Groups[4].Success?Num(m.Groups[4].Value)/dy*units:0,interpolation==2);vertices+=curve.Count;Check(vertices<=90000,"Gerber curve vertex limit");}
   else Check(!m.Groups[3].Success&&!m.Groups[4].Success,"Unexpected arc offset");
   if(inRegion){
    if(mode==2){region.Add(new List<W.Point>{q});vertices++;}else if(mode==1){Check(region.Count>0&&previous.HasValue,"Region needs a starting point");if(curve!=null)region.Last().AddRange(curve.Skip(1));else{region.Last().Add(q);vertices++;}}else throw new FormatException("Region cannot contain flashes");Check(vertices<=90000,"Gerber region vertex limit");
   }else if(mode==1){Check(previous.HasValue&&a[2]==0,"Only circular-aperture conductive strokes supported");
    result.Items.Add(new Feature{A=new W.Point(previous.Value.X*units,previous.Value.Y*units),B=q,X=a[0],Y=a[1],Net=net,Curve=curve});}
   else if(mode==3){M.Geometry shape;shapes.TryGetValue(ap,out shape);result.Items.Add(new Feature{A=q,B=q,X=a[0],Y=a[1],Rect=a[2]==1,Flash=true,Net=net,Shape=shape});}
   previous=p;Check(result.Items.Count<=3500,"Gerber feature limit 3500.");
  }
  Check(end&&!inRegion&&result.Items.Count>0,"Gerber empty, unterminated region or missing M02");return result;
 }
 internal static Board Setup(Gerber copper,double margin){
  Check(copper!=null&&margin>=.5&&margin<=100,"Invalid copper or margin");
  W.Rect bounds=W.Rect.Empty;
  foreach(var f in copper.Items){var r=FeatureBounds(f);bounds.Union(r);}
  Check(!bounds.IsEmpty&&bounds.Width+2*margin<=500&&bounds.Height+2*margin<=500,"Working area maximum 500 x 500 mm.");
  return new Board{Copper=copper,Bounds=bounds,Margin=margin};
 }
 static M.Geometry Union(M.Geometry a,M.Geometry b){return M.Geometry.Combine(a,b,M.GeometryCombineMode.Union,null,Tol,M.ToleranceType.Absolute);}
 static M.Geometry Unite(List<M.Geometry> list){Check(list.Count>0,"No geometry");while(list.Count>1){var next=new List<M.Geometry>();for(int i=0;i<list.Count;i+=2)next.Add(i+1<list.Count?Union(list[i],list[i+1]):list[i]);list=next;}return list[0];}
 internal static M.Geometry Expand(M.Geometry geo,double delta){
  if(delta<=0)return geo;
  var pen=new M.Pen(M.Brushes.Black,2*delta){LineJoin=M.PenLineJoin.Round,StartLineCap=M.PenLineCap.Round,EndLineCap=M.PenLineCap.Round};
  return Union(geo,geo.GetWidenedPathGeometry(pen,Tol,M.ToleranceType.Absolute));
 }
 static W.Rect FeatureBounds(Feature f){
  if(f.Shape!=null)return GerberGeometry.Bounds(f.Shape,f.A);
  if(f.Curve!=null)return GerberGeometry.CurvedStroke(f.Curve,f.X).Bounds;
  var r=new W.Rect(f.A,f.B);r.Inflate(f.X/2,f.Y/2);return r;
 }
 static M.Geometry Geometry(Feature f,Board b){
  W.Point a=b.Map(f.A),z=b.Map(f.B);
  if(f.Shape!=null)return GerberGeometry.Place(f.Shape,a,b.Mirror);
  if(f.Curve!=null)return GerberGeometry.CurvedStroke(f.Curve.Select(b.Map).ToList(),f.X);
  if(f.Flash||a==z)return f.Rect?(M.Geometry)new M.RectangleGeometry(new W.Rect(a.X-f.X/2,a.Y-f.Y/2,f.X,f.Y)):new M.EllipseGeometry(a,f.X/2,f.Y/2);
  return new M.LineGeometry(a,z).GetWidenedPathGeometry(new M.Pen(M.Brushes.Black,f.X){StartLineCap=M.PenLineCap.Round,EndLineCap=M.PenLineCap.Round},Tol,M.ToleranceType.Absolute);
 }
 internal static List<List<W.Point>> Rings(M.Geometry g){
  var result=new List<List<W.Point>>();
  foreach(var figure in g.GetOutlinedPathGeometry(Tol,M.ToleranceType.Absolute).GetFlattenedPathGeometry(Tol,M.ToleranceType.Absolute).Figures){
   var p=new List<W.Point>{figure.StartPoint}; foreach(var seg in figure.Segments){var line=seg as M.LineSegment;if(line!=null)p.Add(line.Point);else{var poly=seg as M.PolyLineSegment;Check(poly!=null,"Nonlinear flattened geometry");p.AddRange(poly.Points);}}
   for(int i=p.Count-1;i>0;i--)if((p[i]-p[i-1]).Length<.000001)p.RemoveAt(i);
   if(p.Count>=3){if(p[0]!=p.Last())p.Add(p[0]);if(p.Count>=4)result.Add(p);}
  }
  Check(result.Sum(x=>(long)x.Count)<90000,"Too many path vertices");return result;
 }
 static bool InRing(List<W.Point> ring,W.Point point){
  bool inside=false;for(int i=1;i<ring.Count;i++){W.Point a=ring[i-1],z=ring[i];if((a.Y>point.Y)!=(z.Y>point.Y)&&point.X<(z.X-a.X)*(point.Y-a.Y)/(z.Y-a.Y)+a.X)inside=!inside;}return inside;
 }
 internal static string Topology(List<List<W.Point>> rings){
  int outer=0,hole=0;foreach(var ring in rings){int nest=rings.Count(r=>r!=ring&&InRing(r,ring[0]));if(nest%2==0)outer++;else hole++;}
  return outer.ToString(CI)+":"+hole.ToString(CI);
 }
 internal static M.Geometry Copper(Board b){
  Check(b.Copper!=null,"Import copper Gerber.");return Unite(b.Copper.Items.Select(f=>Geometry(f,b)).ToList());
 }
 internal static void VerifyIsolationSweep(M.Geometry copper,List<List<W.Point>> paths,double tool){
  Check(tool>=.01&&tool<=25&&!Double.IsNaN(tool),"Isolation cutter diameter");
  const double sweepTol=.0005;
  var pen=new M.Pen(M.Brushes.Black,tool+2*sweepTol){LineJoin=M.PenLineJoin.Round,StartLineCap=M.PenLineCap.Round,EndLineCap=M.PenLineCap.Round};
  foreach(var path in paths){
   Check(path.Count>=2,"PCB_ISOLATION_SWEEP: Empty contour");
   var points=path.Select(p=>new W.Point(Num(F(p.X)),Num(F(p.Y)))).ToList();
   Check(points.All(p=>p.X>=0&&p.Y>=0&&p.X<=500&&p.Y<=500),"PCB_ISOLATION_SWEEP: XY outside project");
   var line=new M.StreamGeometry();
   using(var c=line.Open()){c.BeginFigure(points[0],false,false);c.PolyLineTo(points.Skip(1).ToList(),true,false);}
   var swept=line.GetWidenedPathGeometry(pen,sweepTol,M.ToleranceType.Absolute);
   if(swept.Bounds.IntersectsWith(copper.Bounds)){
    var hit=M.Geometry.Combine(swept,copper,M.GeometryCombineMode.Intersect,null,sweepTol,M.ToleranceType.Absolute);
    Check(hit.GetArea(sweepTol,M.ToleranceType.Absolute)<=1e-10,"PCB_ISOLATION_SWEEP: Cutter touches protected copper");
   }
  }
 }
 // Diagnostics only: intersect compensated areas of distinct copper islands and named nets.
 // Never used to authorize export or to fabricate a route through a blocked gap.
 internal static List<List<W.Point>> GapRegions(Board b,double tool,int passes,double overlap){
  Check(tool>=.01&&tool<=25&&passes>=1&&passes<=12&&overlap>=0&&overlap<.95,"Invalid diagnostic settings");
  var copper=Copper(b);var rings=Rings(copper);
  var depths=rings.Select(r=>rings.Count(q=>q!=r&&InRing(q,r[0]))).ToArray();
  var islands=new List<M.Geometry>();var result=new List<List<W.Point>>();
  for(int i=0;i<rings.Count;i++)if(depths[i]%2==0){
   var geom=new M.StreamGeometry{FillRule=M.FillRule.EvenOdd};
   using(var c=geom.Open())for(int j=0;j<rings.Count;j++)if(j==i||(depths[j]==depths[i]+1&&InRing(rings[i],rings[j][0]))){var ring=rings[j];c.BeginFigure(ring[0],true,true);c.PolyLineTo(ring.Skip(1).ToList(),true,false);}
   islands.Add(geom);
  }
  Action<List<M.Geometry>,double> overlaps=(shapes,radius)=>{
   var expanded=shapes.Select(g=>Expand(g,radius)).OrderBy(g=>g.Bounds.Left).ToList();int comparisons=0;
   for(int i=0;i<expanded.Count;i++)for(int j=i+1;j<expanded.Count&&expanded[j].Bounds.Left<=expanded[i].Bounds.Right;j++){
    if(!expanded[i].Bounds.IntersectsWith(expanded[j].Bounds))continue;
    Check(++comparisons<=20000,"Diagnostic complexity limit");
    var hit=M.Geometry.Combine(expanded[i],expanded[j],M.GeometryCombineMode.Intersect,null,Tol,M.ToleranceType.Absolute);
    if(hit.GetArea(Tol,M.ToleranceType.Absolute)>1e-8)result.AddRange(Rings(hit));
    Check(result.Sum(r=>(long)r.Count)<90000,"Diagnostic vertex limit");
   }
  };
  double maxRadius=tool/2+Guard+(passes-1)*tool*(1-overlap);
  overlaps(islands,maxRadius);
  var nets=b.Copper.Items.Where(x=>!String.IsNullOrEmpty(x.Net)).GroupBy(x=>x.Net).Select(g=>Unite(g.Select(x=>Geometry(x,b)).ToList())).ToList();
  overlaps(nets,tool/2+Guard);
  // A completely consumed internal gap is also a blocked region.
  var inflated=Expand(copper,maxRadius);
  for(int i=0;i<rings.Count;i++)if(depths[i]%2==1){
   var hole=new M.StreamGeometry();using(var c=hole.Open()){c.BeginFigure(rings[i][0],true,true);c.PolyLineTo(rings[i].Skip(1).ToList(),true,false);}
   var open=M.Geometry.Combine(hole,inflated,M.GeometryCombineMode.Exclude,null,Tol,M.ToleranceType.Absolute);
   if(open.GetArea(Tol,M.ToleranceType.Absolute)<1e-8)result.Add(rings[i]);
  }
  return result;
 }
 internal static List<List<W.Point>> Isolate(Board b,double tool,int passes,double overlap){
  Check(tool>=.01&&tool<=25&&passes>=1&&passes<=12&&overlap>=0&&overlap<.95,"Isolation tool / passes / overlap.");
  var copper=Copper(b);string original=Topology(Rings(copper));
  // Named distinct nets must not touch even before compensation.
  var nets=b.Copper.Items.Where(x=>!String.IsNullOrEmpty(x.Net)).GroupBy(x=>x.Net).Select(g=>Expand(Unite(g.Select(x=>Geometry(x,b)).ToList()),tool/2+Guard)).ToList();
  for(int i=0;i<nets.Count;i++)for(int j=0;j<i;j++)if(nets[i].Bounds.IntersectsWith(nets[j].Bounds))
   Check(M.Geometry.Combine(nets[i],nets[j],M.GeometryCombineMode.Intersect,null,Tol,M.ToleranceType.Absolute).GetArea(Tol,M.ToleranceType.Absolute)<1e-8,"Isolation impossible: cutter too wide at this depth for adjacent nets. Reduce depth or tool width.");
  var result=new List<List<W.Point>>();
  for(int i=0;i<passes;i++){
   double radius=tool/2+Guard+i*tool*(1-overlap);
   var inflated=Expand(copper,radius);var rings=Rings(inflated);
   // Even without net attributes reject merged / vanished copper regions.
   Check(Topology(rings)==original&&rings.Count>0,"Isolation gap too narrow / contour changed. Reduce depth, cutter or isolation passes.");
   Check(rings.All(p=>p.All(q=>q.X>=0&&q.Y>=0)),"Increase common origin margin.");
   VerifyIsolationSweep(copper,rings,tool);
   result.AddRange(rings);
  }
  return result;
 }
 internal static void Test(){
  Check(Math.Abs(Width(.1,30,.1,3.175)-.1535898385)<1e-8,"Conical width");
  var sample=ReadGerber("%FSLAX46Y46*%%MOMM*%%LPD*%%ADD10C,1*%D10*%TO.N,A*%X0Y-2000000D03*%TO.N,B*%X1200000D03*M02*");
  Check(sample.Items[1].A.Y==-2,"signed/modal Gerber");
  var b=Setup(sample,5);Check(Isolate(b,.08,1,.3).Count==2,"small tool clearance");
  bool denied=false;try{Isolate(b,.3,1,.3);}catch(FormatException){denied=true;}Check(denied,"oversized tool blocked");
  Check(GapRegions(b,.08,1,.3).Count==0&&GapRegions(b,.3,1,.3).Count>0,"localized named gap");sample.Items.ForEach(f=>f.Net=null);Check(GapRegions(b,.3,1,.3).Count>0,"localized unnamed gap");PreviewCamera.Test();OriginFrame.Test();
  Check(Depths(.23,.1,true).Count==3,"multi-depth");
  var gerber=ReadGerber(GerberGeometry.TestGerber);Check(gerber.Items.Count==3&&gerber.Items[0].Shape!=null&&gerber.Items[1].Curve.Count>10&&gerber.Items[2].Shape!=null,"Macro, arc, filled region");var pad=gerber.Items[0].Shape;Check(Math.Abs(pad.Bounds.Width-2)<.005&&Math.Abs(pad.Bounds.Height-1.6)<.005&&!pad.FillContains(new W.Point(.99,.79),.0005,M.ToleranceType.Absolute),"True rounded pad, not bounding box: "+pad.Bounds.ToString()+" corner="+pad.FillContains(new W.Point(.99,.79),.0005,M.ToleranceType.Absolute));
  var board=Setup(gerber,5);Check(Copper(board).GetArea()>15&&Rings(Copper(board)).Count>=3,"Filled region and arc protected in copper");
  bool unsupported=false;try{ReadGerber(GerberGeometry.TestGerber.Replace("20,1,$1+$1","99,1,$1+$1"));}catch(FormatException){unsupported=true;}Check(unsupported,"Unknown macro primitive rejected");
 }
}

class CanvasView:Panel {
 public CanvasView(){DoubleBuffered=true;ResizeRedraw=true;SetStyle(ControlStyles.Selectable,true);TabStop=true;}
}
internal sealed class PreviewCamera {
 internal double Zoom=1,Yaw=Math.PI/4,Pitch=Math.PI/6;internal PointF Pan;
 internal void Reset(){Zoom=1;Pan=PointF.Empty;Yaw=Math.PI/4;Pitch=Math.PI/6;}
 internal PointF Map(PointF p,Size size){return new PointF((float)(size.Width/2.0+(p.X-size.Width/2.0)*Zoom+Pan.X),(float)(size.Height/2.0+(p.Y-size.Height/2.0)*Zoom+Pan.Y));}
 internal void ZoomAt(double factor,PointF cursor,Size size){
  double next=Math.Max(.25,Math.Min(40,Zoom*factor)),ratio=next/Zoom;
  double x=cursor.X-size.Width/2.0,y=cursor.Y-size.Height/2.0;
  Pan=new PointF((float)(x+(Pan.X-x)*ratio),(float)(y+(Pan.Y-y)*ratio));Zoom=next;
 }
 internal void Drag(int dx,int dy,bool rotate){
  if(rotate){Yaw=(Yaw+dx*.012)%(2*Math.PI);Pitch=Math.Max(0,Math.Min(Math.PI/2,Pitch+dy*.012));}
  else Pan=new PointF(Pan.X+dx,Pan.Y+dy);
 }
 internal PointF Project(double x,double y,double z){
  double a=x*Math.Cos(Yaw)-y*Math.Sin(Yaw),b=x*Math.Sin(Yaw)+y*Math.Cos(Yaw);
  // Screen down is negative world up. Use the same right-handed basis as XY.
  return new PointF((float)a,(float)(-b*Math.Sin(Pitch)-z*Math.Cos(Pitch)));
 }
 internal double ViewDepth(double x,double y,double z){double b=x*Math.Sin(Yaw)+y*Math.Cos(Yaw);return -b*Math.Cos(Pitch)+z*Math.Sin(Pitch);}
 internal void Top(){Zoom=1;Pan=PointF.Empty;Yaw=0;Pitch=Math.PI/2;}
 internal void Attach(Control c,Func<bool> orbit){
  Point last=Point.Empty;MouseButtons down=MouseButtons.None;
  c.MouseEnter+=(o,e)=>{if(c.CanFocus)c.Focus();};
  c.MouseWheel+=(o,e)=>{ZoomAt(Math.Pow(1.2,e.Delta/120.0),e.Location,c.ClientSize);c.Invalidate();};
  c.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left||e.Button==MouseButtons.Right||e.Button==MouseButtons.Middle){down=e.Button;last=e.Location;c.Capture=true;c.Cursor=Cursors.SizeAll;}};
  c.MouseMove+=(o,e)=>{if(down==MouseButtons.None)return;Drag(e.X-last.X,e.Y-last.Y,down==MouseButtons.Left&&orbit());last=e.Location;c.Invalidate();};
  c.MouseUp+=(o,e)=>{down=MouseButtons.None;c.Capture=false;c.Cursor=Cursors.Default;};
  c.MouseCaptureChanged+=(o,e)=>{if(!c.Capture){down=MouseButtons.None;c.Cursor=Cursors.Default;}};
  c.MouseDoubleClick+=(o,e)=>{Reset();c.Invalidate();};
 }
 internal static void Test(){
  var cam=new PreviewCamera();var size=new Size(500,400);var p=new PointF(123,143);cam.ZoomAt(3,p,size);var mapped=cam.Map(p,size);
  if(Math.Abs(mapped.X-p.X)>.01||Math.Abs(mapped.Y-p.Y)>.01)throw new Exception("Zoom anchor");
  cam.Drag(20,30,false);mapped=cam.Map(p,size);if(Math.Abs(mapped.X-p.X-20)>.01||Math.Abs(mapped.Y-p.Y-30)>.01)throw new Exception("Pan");
  var before=cam.Project(3,2,-1);cam.Drag(50,30,true);if(cam.Project(3,2,-1)==before)throw new Exception("Orbit");
  cam.ZoomAt(10000,p,size);if(cam.Zoom!=40)throw new Exception("Zoom clamp");cam.Reset();if(cam.Zoom!=1||cam.Pan!=PointF.Empty)throw new Exception("Fit");
  cam.Top();var x=cam.Project(1,0,0);var y=cam.Project(0,1,0);var z=cam.Project(0,0,1);
  if(x.X<.99||Math.Abs(x.Y)>.001||y.Y>-.99||Math.Abs(y.X)>.001||Math.Abs(z.Y)>.001||cam.ViewDepth(0,0,1)<.99)throw new Exception("Top view agrees with XY, +Z toward viewer");
  cam.Drag(199,-60,true);var screenX=cam.Project(1,0,0);var screenY=cam.Project(0,1,0);var screenZ=cam.Project(0,0,1);
  double handed=screenX.X*(screenY.Y*cam.ViewDepth(0,0,1)-screenZ.Y*cam.ViewDepth(0,1,0))-screenY.X*(screenX.Y*cam.ViewDepth(0,0,1)-screenZ.Y*cam.ViewDepth(1,0,0))+screenZ.X*(screenX.Y*cam.ViewDepth(0,1,0)-screenY.Y*cam.ViewDepth(1,0,0));
  if(handed>-.99||handed<-1.01)throw new Exception("Orbit right-handed world, screen down");
 }
}
// Shared G54 overlay: positions are projected from the same world frame as
// the toolpath. Constant maximum screen length does not imply machine travel.
internal static class G54Axes {
 internal static void Plan(Graphics g,Font font,PointF p){Draw(g,font,p,new PointF(p.X+1,p.Y),new PointF(p.X,p.Y-1),p);}
 internal static void Draw(Graphics g,Font font,PointF p,PointF x,PointF y,PointF z){
  var directions=new[]{x,y,z};var colors=new[]{Color.FromArgb(255,87,87),Color.FromArgb(120,236,117),Color.FromArgb(82,174,255)};
  var labels=new[]{"X+","Y+","Z+"};double span=directions.Max(q=>Math.Sqrt((q.X-p.X)*(q.X-p.X)+(q.Y-p.Y)*(q.Y-p.Y)));
  if(span<1e-8||Single.IsNaN(p.X)||Single.IsInfinity(p.X)||Single.IsNaN(p.Y)||Single.IsInfinity(p.Y))return;
  var old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var bg=new SolidBrush(Color.FromArgb(210,17,24,39)))g.FillEllipse(bg,p.X-5,p.Y-5,10,10);
  using(var dot=new Pen(Color.WhiteSmoke,1))g.DrawEllipse(dot,p.X-4,p.Y-4,8,8);
  for(int i=0;i<3;i++){
   float dx=(float)((directions[i].X-p.X)*46/span),dy=(float)((directions[i].Y-p.Y)*46/span);
   var end=new PointF(p.X+dx,p.Y+dy);
   using(var halo=new Pen(Color.FromArgb(230,17,24,39),4.3f))using(var pen=new Pen(colors[i],2.1f))using(var brush=new SolidBrush(colors[i])){
    if(Math.Abs(dx)+Math.Abs(dy)<5){g.FillEllipse(brush,p.X-2.5f,p.Y-2.5f,5,5);end=new PointF(p.X+6,p.Y+14);}
    else {g.DrawLine(halo,p,end);pen.EndCap=LineCap.ArrowAnchor;g.DrawLine(pen,p,end);end=new PointF(end.X+(dx<0?-19:3),end.Y+(dy<0?-15:1));}
    var size=g.MeasureString(labels[i],font);using(var backdrop=new SolidBrush(Color.FromArgb(230,17,24,39)))g.FillRectangle(backdrop,end.X,end.Y,size.Width,size.Height);g.DrawString(labels[i],font,brush,end);
   }
  }
  using(var brush=new SolidBrush(Color.WhiteSmoke))using(var bg=new SolidBrush(Color.FromArgb(225,17,24,39))){var l=new PointF(p.X-30,p.Y+4);g.FillRectangle(bg,l.X,l.Y,30,font.Height+1);g.DrawString("G54",font,brush,l);}
  g.SmoothingMode=old;
 }
}
class NightBox:ComboBox {
 public NightBox(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=22;}
 protected override void OnDrawItem(DrawItemEventArgs e){
 int i=e.Index<0?SelectedIndex:e.Index;
 bool hot=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;
 using(var b=new SolidBrush(hot?Color.FromArgb(60,48,35):BackColor))e.Graphics.FillRectangle(b,e.Bounds);
 if(i>=0&&i<Items.Count)TextRenderer.DrawText(e.Graphics,Items[i].ToString(),Font,e.Bounds,ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
 }
 protected override void WndProc(ref Message m){
 base.WndProc(ref m);
 if((m.Msg==15||m.Msg==792)&&IsHandleCreated){
 using(var g=m.Msg==792&&m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle)){
 using(var b=new SolidBrush(BackColor))g.FillRectangle(b,ClientRectangle);
 if(SelectedIndex>=0)TextRenderer.DrawText(g,Text,Font,new Rectangle(5,1,Width-28,Height-2),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
 int x=Width-14,y=Height/2;using(var arrow=new SolidBrush(Color.FromArgb(245,172,69)))g.FillPolygon(arrow,new[]{new Point(x-4,y-2),new Point(x+4,y-2),new Point(x,y+3)});
 using(var p=new Pen(Focused?Color.FromArgb(245,172,69):Color.SlateGray))g.DrawRectangle(p,0,0,Width-1,Height-1);
 }}}
}
// Keep the native scrolling/keyboard/focus behavior in the viewport. The native
// scrollbar lives outside the clipped viewport; this themed control mirrors it.
class NightScrollBar:Control {
 readonly ScrollableControl owner;
 readonly Timer syncTimer;
 bool dragging,hover;int grab,previousOffset=-1,previousMax=-1,previousHeight=-1;
 public NightScrollBar(ScrollableControl scroll,string name){
  owner=scroll;AccessibleName=name;AccessibleRole=AccessibleRole.ScrollBar;TabStop=true;Dock=DockStyle.Right;
  Width=Math.Max(16,SystemInformation.VerticalScrollBarWidth);
  BackColor=Color.FromArgb(19,27,42);ForeColor=Color.FromArgb(110,126,150);
  SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
  owner.Scroll+=(o,e)=>Sync();owner.Layout+=(o,e)=>Sync();owner.SizeChanged+=(o,e)=>Sync();
  syncTimer=new Timer{Interval=120};syncTimer.Tick+=(o,e)=>Sync();
 }
 protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);syncTimer.Start();}
 protected override void OnHandleDestroyed(EventArgs e){syncTimer.Stop();base.OnHandleDestroyed(e);}
 protected override void Dispose(bool disposing){if(disposing)syncTimer.Dispose();base.Dispose(disposing);}
 public int MaximumOffset{get{return owner.VerticalScroll.Visible?Math.Max(0,owner.VerticalScroll.Maximum-owner.VerticalScroll.LargeChange+1):0;}}
 public int Offset{get{return Math.Max(0,-owner.AutoScrollPosition.Y);}}
 void Sync(){int offset=Offset,max=MaximumOffset,h=owner.ClientSize.Height;if(offset!=previousOffset||max!=previousMax||h!=previousHeight){previousOffset=offset;previousMax=max;previousHeight=h;Invalidate();}}
 Rectangle Thumb(){int max=MaximumOffset,track=Math.Max(1,Height-8),visible=Math.Max(1,owner.ClientSize.Height);int h=max==0?track:Math.Min(track,Math.Max(28,(int)Math.Round(track*visible/(double)(visible+max))));int y=4+(max==0?0:(int)Math.Round(Math.Min(1,Offset/(double)max)*(track-h)));return new Rectangle(3,y,Math.Max(1,Width-6),h);}
 public void ScrollTo(int value){if(owner.IsDisposed)return;owner.AutoScrollPosition=new Point(Math.Max(0,-owner.AutoScrollPosition.X),Math.Max(0,Math.Min(MaximumOffset,value)));Sync();Invalidate();}
 protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.Clear(BackColor);if(MaximumOffset>0){using(var b=new SolidBrush(dragging?Color.FromArgb(245,172,69):hover||Focused?Color.FromArgb(147,162,183):ForeColor))e.Graphics.FillRectangle(b,Thumb());}if(Focused){using(var p=new Pen(Color.FromArgb(245,172,69)))e.Graphics.DrawRectangle(p,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));}}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||MaximumOffset==0)return;Focus();var t=Thumb();if(t.Contains(e.Location)){dragging=true;grab=e.Y-t.Y;Capture=true;}else ScrollTo(Offset+(e.Y<t.Top?-1:1)*Math.Max(40,owner.ClientSize.Height-24));Invalidate();}
 protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging){var t=Thumb();int travel=Math.Max(1,Height-8-t.Height);ScrollTo((int)Math.Round((e.Y-grab-4)/(double)travel*MaximumOffset));}}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;Capture=false;Invalidate();}
 protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){dragging=false;Invalidate();}}
 protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);ScrollTo(Offset-e.Delta/120*54);}
 protected override bool IsInputKey(Keys k){switch(k&Keys.KeyCode){case Keys.Up:case Keys.Down:case Keys.PageUp:case Keys.PageDown:case Keys.Home:case Keys.End:return true;default:return base.IsInputKey(k);}}
 protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);int val=Offset;switch(e.KeyCode){case Keys.Up:val-=28;break;case Keys.Down:val+=28;break;case Keys.PageUp:val-=owner.ClientSize.Height;break;case Keys.PageDown:val+=owner.ClientSize.Height;break;case Keys.Home:val=0;break;case Keys.End:val=MaximumOffset;break;default:return;}ScrollTo(val);e.Handled=true;}
 protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
 protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
}
// Shared G54 workpiece frame: origin choices use nominal geometry/stock, not toolpath bounds.
// Common generated CNC subset. Check the actual command sequence, not merely
// presence of spindle commands. A workpiece origin is never a parking point.
internal static class CncSpindleCycle {
 internal static bool Verify(string code,bool real,string safeZ,decimal rpm){
  if(String.IsNullOrEmpty(code)||code.Length>3000000)return false;
  double clearance;var ci=CultureInfo.InvariantCulture;
  if(!Double.TryParse(safeZ,NumberStyles.Float,ci,out clearance)||clearance<5||clearance>100||Double.IsNaN(clearance))return false;
  var lines=code.Replace("\r\n","\n").Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
  int i=0;if(lines.Length>0&&lines[0].StartsWith("(MyMiniCNC PRO - ")&&lines[0].EndsWith(")"))i++;
  if(lines.Length<i+7||lines[i++]!="G21 G90 G17 G94 G54"||lines[i++]!="M5"||lines[i++]!="G0 Z"+safeZ)return false;
  if(real&&(rpm<1||rpm>100000||i+2>=lines.Length||lines[i++]!="M3 S"+rpm.ToString("0",ci)||lines[i++]!="G4 P10"))return false;
  if(lines[lines.Length-3]!="G0 Z"+safeZ||lines[lines.Length-2]!="M5"||lines[lines.Length-1]!="M30")return false;
  const string num=@"-?\d+(?:\.\d+)?";var xy=new Regex(@"^G0 X"+num+" Y"+num+"$");var cutXY=new Regex(@"^G1 X"+num+" Y"+num+@" F(\d+(?:\.\d+)?)$");var cutZ=new Regex(@"^G1 Z-("+num+@") F(\d+(?:\.\d+)?)$");
  bool atSafe=true,knownXY=false,worked=false;
  for(;i<lines.Length-2;i++){
   string line=lines[i];if(line=="G0 Z"+safeZ){atSafe=true;continue;}
   if(xy.IsMatch(line)){if(!atSafe)return false;knownXY=true;continue;}
   var m=cutZ.Match(line);if(m.Success){double depth,feed;if(!real||!knownXY||!Double.TryParse(m.Groups[1].Value,NumberStyles.Float,ci,out depth)||depth<=0||depth>100||!Double.TryParse(m.Groups[2].Value,NumberStyles.Float,ci,out feed)||feed<1||feed>2000)return false;atSafe=false;worked=true;continue;}
   m=cutXY.Match(line);if(m.Success){double feed;if(!knownXY||real==atSafe||!Double.TryParse(m.Groups[1].Value,NumberStyles.Float,ci,out feed)||feed<1||feed>10000)return false;worked=true;continue;}
   return false;
  }
  return atSafe&&knownXY&&(worked||!real);
 }
}
internal static class OriginFrame {
 internal static W.Point Anchor(int index,double width,double height){
  if(index<0||index>6||double.IsNaN(width)||double.IsNaN(height)||double.IsInfinity(width)||double.IsInfinity(height)||width<0||height<0)throw new FormatException("Invalid G54 workpiece frame");
  return index==6?new W.Point(width/2,height/2):new W.Point(width*(index%3)/2,height*(index/3));
 }
 internal static void Test(){for(int i=0;i<7;i++){var a=Anchor(i,118,110);var expected=new[]{new W.Point(0,0),new W.Point(59,0),new W.Point(118,0),new W.Point(0,110),new W.Point(59,110),new W.Point(118,110),new W.Point(59,55)};if(a!=expected[i])throw new Exception("G54 anchor "+i);}}
 internal static string[] Names(bool en){return en?new[]{"Lower left","Lower centre","Lower right","Upper left","Upper centre","Upper right","Centre of part"}:new[]{"In basso a sinistra","In basso al centro","In basso a destra","In alto a sinistra","In alto al centro","In alto a destra","Centro del pezzo"};}
}
// Original pixel-cell boundary extraction. No raster sampling or centerline inference.
// Foreground uses 4-connectivity, alpha < 128 is always background (even inverted).
// A checkerboard vertex is ambiguous: reject rather than join/split boundaries.
internal static class ImageTraceKernel {
 internal const int MaxPixels=2000000,MaxEdges=60000,MaxVertices=20000,MaxRings=256;
 internal sealed class Mask {internal int Width,Height,Removed;internal bool[] Cells;internal bool Refined,RefineFallback;}
 static void Check(bool yes,string code){if(!yes)throw new FormatException(code);}
 static void Budget(Stopwatch sw){Check(sw.ElapsedMilliseconds<4000,"TRACE_LIMIT");}
 internal static Bitmap Load(string file){
  var info=new FileInfo(file);Check(info.Length>0&&info.Length<=16000000,"TRACE_FILE");
  using(var s=File.OpenRead(file))using(var img=Image.FromStream(s,true,true)){
   Check(img.RawFormat.Guid==System.Drawing.Imaging.ImageFormat.Png.Guid||
    img.RawFormat.Guid==System.Drawing.Imaging.ImageFormat.Jpeg.Guid||
    img.RawFormat.Guid==System.Drawing.Imaging.ImageFormat.Bmp.Guid,"TRACE_FILE");
   // Bound source decoding separately from vector mask processing. Cached decoding has
   // its own explicit memory bound, independent of the smaller trace limit.
   Check(img.Width>0&&img.Height>0&&(long)img.Width*img.Height<=16000000,"TRACE_IMAGE_SIZE");
   var bmp=new Bitmap(img.Width,img.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
   try{using(var g=Graphics.FromImage(bmp)){g.CompositingMode=CompositingMode.SourceCopy;g.DrawImageUnscaled(img,0,0);}return bmp;}
   catch{bmp.Dispose();throw;}
  }
 }
 internal static Mask Select(Bitmap bmp,int low,int high,bool invert,int minimum){
  Check(bmp!=null&&bmp.Width>0&&bmp.Height>0&&(long)bmp.Width*bmp.Height<=MaxPixels,"TRACE_LIMIT");
  Check(low>=0&&high<=255&&low<=high&&minimum>=1&&minimum<=10000,"TRACE_RANGE");
  int w=bmp.Width,h=bmp.Height;var m=new Mask{Width=w,Height=h,Cells=new bool[w*h]};var sw=Stopwatch.StartNew();
  var data=bmp.LockBits(new Rectangle(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
  try{
   var row=new int[w];for(int y=0;y<h;y++){
    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,w);
    for(int x=0;x<w;x++){uint c=unchecked((uint)row[x]);int a=(int)(c>>24),r=(int)((c>>16)&255),g=(int)((c>>8)&255),b=(int)(c&255);
     int lum=(299*r+587*g+114*b+500)/1000;if(invert)lum=255-lum;
     m.Cells[y*w+x]=a>=128&&lum>=low&&lum<=high;
    }if((y&63)==0)Budget(sw);
   }
  }finally{bmp.UnlockBits(data);}
  // Remove only complete foreground components, never silently fill holes.
  if(minimum>1){
   var seen=new bool[m.Cells.Length];var queue=new int[m.Cells.Length];
   for(int i=0;i<m.Cells.Length;i++){
    if((i&4095)==0)Budget(sw);if(!m.Cells[i]||seen[i])continue;
    int head=0,tail=1;queue[0]=i;seen[i]=true;
    Action<int> add=n=>{if(m.Cells[n]&&!seen[n]){seen[n]=true;queue[tail++]=n;}};
    while(head<tail){int q=queue[head++];if(q%w>0)add(q-1);if(q%w<w-1)add(q+1);if(q>=w)add(q-w);if(q<m.Cells.Length-w)add(q+w);if((head&4095)==0)Budget(sw);}
    if(tail<minimum){for(int k=0;k<tail;k++)m.Cells[queue[k]]=false;m.Removed++;}
   }
  }return m;
 }
 internal static Bitmap Preview(Mask mask){
  var bmp=new Bitmap(mask.Width,mask.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
  try{
   var data=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),System.Drawing.Imaging.ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
   try{int[] row=new int[bmp.Width];for(int y=0;y<bmp.Height;y++){for(int x=0;x<bmp.Width;x++)row[x]=mask.Cells[y*bmp.Width+x]?unchecked((int)0xff202020):unchecked((int)0xffeeeeee);System.Runtime.InteropServices.Marshal.Copy(row,0,IntPtr.Add(data.Scan0,y*data.Stride),row.Length);}}
   finally{bmp.UnlockBits(data);}return bmp;
  }catch{bmp.Dispose();throw;}
 }
 internal static List<List<PointF>> Outline(Mask m,double width,double height,bool simplify){
  Check(m!=null&&width>0&&height>0&&width<=1000&&height<=1000&&width/m.Width>=.003&&height/m.Height>=.003,"TRACE_SCALE");
  int w=m.Width,h=m.Height,stride=w+1;var sw=Stopwatch.StartNew();
  var next=new Dictionary<int,int>();var incoming=new HashSet<int>();
  // Each foreground pixel contributes its four oriented sides where exposed.
  // Vertices are indexed on the (w+1) by (h+1) integer grid.
  Action<int,int> add=(a,b)=>{Check(next.Count<MaxEdges,"TRACE_LIMIT");Check(!next.ContainsKey(a)&&incoming.Add(b),"TRACE_DIAGONAL");next.Add(a,b);};
  for(int y=0;y<h;y++){for(int x=0;x<w;x++){
   int i=y*w+x;if(!m.Cells[i])continue;int a=y*stride+x,b=a+1,c=b+stride,d=a+stride;
   if(y==0||!m.Cells[i-w])add(a,b);if(x==w-1||!m.Cells[i+1])add(b,c);
   if(y==h-1||!m.Cells[i+w])add(c,d);if(x==0||!m.Cells[i-1])add(d,a);
  }if((y&63)==0)Budget(sw);}
  Check(next.Count>0,"TRACE_EMPTY");
  // Stable order, independent of Dictionary enumeration.
  var starts=next.Keys.OrderBy(i=>i).ToArray();var visited=new HashSet<int>();var rings=new List<List<PointF>>();int total=0;
  Func<int,PointF> point=i=>new PointF((float)(i%stride*width/w),(float)((h-i/stride)*height/h));
  foreach(int start in starts){
   if(visited.Contains(start))continue;Check(rings.Count<MaxRings,"TRACE_LIMIT");
   var raw=new List<int>();int at=start;
   do{Check(visited.Add(at),"TRACE_DIAGONAL");raw.Add(at);int following;Check(next.TryGetValue(at,out following),"TRACE_DIAGONAL");at=following;if((raw.Count&4095)==0)Budget(sw);}while(at!=start);
   Check(raw.Count>=4,"TRACE_DIAGONAL");var ring=new List<PointF>();
   for(int i=0;i<raw.Count;i++){
    int p=raw[(i+raw.Count-1)%raw.Count],q=raw[i],r=raw[(i+1)%raw.Count];
    if(!simplify||q-p!=r-q)ring.Add(point(q));
   }
   Check(ring.Count>=4,"TRACE_DIAGONAL");ring.Add(ring[0]);total+=ring.Count;Check(total<=MaxVertices,"TRACE_LIMIT");rings.Add(ring);
  }
  Check(visited.Count==next.Count,"TRACE_DIAGONAL");
  if(!simplify)return rings;
  // Recover oblique lines from pixel staircases. Work in physical mm, with
  // a conservative sub-pixel tolerance, capped at 0.50 mm. Keep a complete
  // exact boundary fallback if the topology, nesting, or work budget fails.
  m.Refined=false;m.RefineFallback=false;
  try{
   double px=width/w,py=height/h;
   var refined=rings.Select(q=>Refine(q,px,py,sw)).ToList();
   if(!refined.Where((q,i)=>q.Count<rings[i].Count).Any())return rings;
   Check(refined.Sum(q=>q.Count)<=MaxVertices,"TRACE_LIMIT");
   foreach(var q in refined)SimpleRounded(q,sw);
   // No ring may change its identity, touch another, or alter nesting.
   for(int i=0;i<rings.Count;i++)for(int j=i+1;j<rings.Count;j++){
    Check(InRing(rings[i],rings[j][0])==InRing(refined[i],refined[j][0])&&InRing(rings[j],rings[i][0])==InRing(refined[j],refined[i][0]),"TRACE_OFFSET");
    var a=refined[i];var b=refined[j];for(int u=1;u<a.Count;u++){for(int v=1;v<b.Count;v++)Check(!SegmentsMeet(a[u-1],a[u],b[v-1],b[v]),"TRACE_OFFSET");if((u&31)==0)Budget(sw);}Budget(sw);
   }
   m.Refined=true;return refined;
  }catch(FormatException){m.RefineFallback=true;return rings;}
 }
 // Closed Ramer-Douglas-Peucker split at two well-separated anchors.
 // Orthogonal corners with both adjacent legs >= 2 source pixels are fixed.
 // The chord must stay within both the normalized pixel and physical limits.
 static double DistanceToSegment(double x,double y,double ax,double ay,double bx,double by){
  double dx=bx-ax,dy=by-ay,d=dx*dx+dy*dy,t=d<1e-20?0:Math.Max(0,Math.Min(1,((x-ax)*dx+(y-ay)*dy)/d));dx=x-ax-t*dx;dy=y-ay-t*dy;return Math.Sqrt(dx*dx+dy*dy);
 }
 static List<PointF> Refine(List<PointF> ring,double px,double py,Stopwatch sw){
  int n=ring.Count-1;if(n<=4)return ring;Budget(sw);
  const double pixelTol=.90,physicalTol=.50;
  var anchors=new SortedSet<int>();anchors.Add(0);int far=1;double distance=-1;
  for(int i=1;i<n;i++){double dx=(ring[i].X-ring[0].X)/px,dy=(ring[i].Y-ring[0].Y)/py,d=dx*dx+dy*dy;if(d>distance){distance=d;far=i;}}
  anchors.Add(far);
  for(int i=0;i<n;i++){var a=ring[(i+n-1)%n];var b=ring[i];var c=ring[(i+1)%n];double l1=Math.Abs((b.X-a.X)/px)+Math.Abs((b.Y-a.Y)/py),l2=Math.Abs((c.X-b.X)/px)+Math.Abs((c.Y-b.Y)/py);if(l1>=1.999&&l2>=1.999)anchors.Add(i);}
  anchors.Add(n);var fixedIndices=anchors.ToArray();var retain=new bool[n+1];foreach(int i in fixedIndices)retain[i]=true;
  var pending=new Stack<Tuple<int,int>>();for(int i=1;i<fixedIndices.Length;i++)pending.Push(Tuple.Create(fixedIndices[i-1],fixedIndices[i]));
  long work=0;while(pending.Count>0){
   var segment=pending.Pop();int a=segment.Item1,b=segment.Item2,k=-1;double max=1;
   var p=ring[a];var q=ring[b];
   for(int i=a+1;i<b;i++){
    var t=ring[i];double e=Math.Max(DistanceToSegment(t.X/px,t.Y/py,p.X/px,p.Y/py,q.X/px,q.Y/py)/pixelTol,DistanceToSegment(t.X,t.Y,p.X,p.Y,q.X,q.Y)/physicalTol);
    if(e>max){max=e;k=i;}if((++work&4095)==0){Check(work<3000000,"TRACE_LIMIT");Budget(sw);}
   }
   if(k>=0){retain[k]=true;pending.Push(Tuple.Create(a,k));pending.Push(Tuple.Create(k,b));}
  }
  var result=ring.Where((q,i)=>retain[i]).ToList();
  Check(result.Count>=4&&result[0]==result.Last()&&result.Take(result.Count-1).Distinct().Count()==result.Count-1&&Area(result)*Area(ring)>0&&Math.Abs(Area(result))>.000001,"TRACE_OFFSET");
  return result;
 }
 // Original contours cannot intersect (single in/out at every lattice vertex).
 // For compensated profiles we offset each loop separately, preserve its identity,
 // then compare every pair's nesting relationship; reject touching or split loops.
 static M.PathGeometry Geometry(List<PointF> ring){
  var g=new M.StreamGeometry{FillRule=M.FillRule.EvenOdd};
  using(var c=g.Open()){c.BeginFigure(new W.Point(ring[0].X,ring[0].Y),true,true);c.PolyLineTo(ring.Skip(1).Take(ring.Count-2).Select(q=>new W.Point(q.X,q.Y)).ToList(),true,false);}
  return g.GetOutlinedPathGeometry(.001,M.ToleranceType.Absolute);
 }
 static bool InRing(List<PointF> ring,PointF p){bool inside=false;for(int i=1;i<ring.Count;i++){PointF a=ring[i-1],b=ring[i];if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;}return inside;}
 static double Area(List<PointF> ring){double a=0;for(int i=1;i<ring.Count;i++)a+=(double)ring[i-1].X*ring[i].Y-(double)ring[i].X*ring[i-1].Y;return a/2;}
 static M.IntersectionDetail Relation(M.Geometry a,M.Geometry b){return a.FillContainsWithDetail(b,.001,M.ToleranceType.Absolute);}
 static double Turn(PointF a,PointF b,PointF c){return ((double)b.X-a.X)*((double)c.Y-a.Y)-((double)b.Y-a.Y)*((double)c.X-a.X);}
 static bool SegmentsMeet(PointF a,PointF b,PointF c,PointF d){
  if(Math.Max(a.X,b.X)<Math.Min(c.X,d.X)||Math.Max(c.X,d.X)<Math.Min(a.X,b.X)||Math.Max(a.Y,b.Y)<Math.Min(c.Y,d.Y)||Math.Max(c.Y,d.Y)<Math.Min(a.Y,b.Y))return false;
  double u=Turn(a,b,c),v=Turn(a,b,d),w=Turn(c,d,a),z=Turn(c,d,b);
  return ((u<=0&&v>=0)||(v<=0&&u>=0))&&((w<=0&&z>=0)||(z<=0&&w>=0));
 }
 static void SimpleRounded(List<PointF> p,Stopwatch sw){
  int n=p.Count-1;Check(n<=8000,"TRACE_LIMIT");
  for(int i=0;i<n;i++){for(int j=i+2;j<n;j++){
   if(i==0&&j==n-1)continue;
   Check(!SegmentsMeet(p[i],p[i+1],p[j],p[j+1]),"TRACE_OFFSET");
  }if((i&31)==0)Budget(sw);}
 }
 static List<PointF> Quantized(List<W.Point> r){
  var p=new List<PointF>();foreach(var q in r){var v=new PointF((float)Math.Round(q.X,3),(float)Math.Round(q.Y,3));if(p.Count==0||p.Last()!=v)p.Add(v);}
  Check(p.Count>=4&&p[0]==p.Last()&&p.Take(p.Count-1).Distinct().Count()==p.Count-1&&Math.Abs(Area(p))>.000001,"TRACE_OFFSET");
  return p;
 }
 internal static List<List<PointF>> Profile(List<List<PointF>> rings,int mode,int filter,double diameter){
  Check(rings!=null&&rings.Count>0&&mode>=0&&mode<=2&&filter>=0&&filter<=2&&diameter>0&&diameter<=25,"TRACE_RANGE");
  // Orientations follow exposed pixel sides: material outer loops clockwise in
  // CNC coordinates; voids counter-clockwise. Nested material islands are outer.
  var paths=rings;var holes=rings.Select(q=>Area(q)>0).ToArray();
  if(mode!=0){
   Check(rings.Count<=48&&rings.Sum(q=>q.Count)<=8000,"TRACE_LIMIT");
   var original=rings.Select(Geometry).ToList();var changed=new List<M.PathGeometry>();paths=new List<List<PointF>>();var sw=Stopwatch.StartNew();
   for(int i=0;i<rings.Count;i++){
    var g=original[i];var border=g.GetWidenedPathGeometry(new M.Pen(M.Brushes.Black,diameter){LineJoin=M.PenLineJoin.Round},.001,M.ToleranceType.Absolute);
    bool shrink=mode==1?!holes[i]:holes[i];
    var offset=M.Geometry.Combine(g,border,shrink?M.GeometryCombineMode.Exclude:M.GeometryCombineMode.Union,null,.001,M.ToleranceType.Absolute);
    var result=FreeCamKernel.Rings(offset);Check(result.Count==1,"TRACE_OFFSET");var p=Quantized(result[0]);SimpleRounded(p,sw);paths.Add(p);var actual=Geometry(p);
    Check(FreeCamKernel.Rings(actual).Count==1&&Math.Abs(actual.GetArea(.001,M.ToleranceType.Absolute)-Math.Abs(Area(p)))<Math.Max(.00001,Math.Abs(Area(p))*.000001),"TRACE_OFFSET");
    var relation=Relation(g,actual);Check(relation==(shrink?M.IntersectionDetail.FullyContains:M.IntersectionDetail.FullyInside),"TRACE_OFFSET");changed.Add(actual);Budget(sw);
   }
   Check(paths.Sum(q=>q.Count)<=MaxVertices,"TRACE_LIMIT");
   var borders=changed.Select(g=>g.GetWidenedPathGeometry(new M.Pen(M.Brushes.Black,.004),.001,M.ToleranceType.Absolute)).ToList();
   for(int i=0;i<rings.Count;i++)for(int j=i+1;j<rings.Count;j++){
    var before=Relation(original[i],original[j]);Check(before!=M.IntersectionDetail.Intersects&&before!=M.IntersectionDetail.NotCalculated&&before==Relation(changed[i],changed[j]),"TRACE_OFFSET");
    if(borders[i].Bounds.IntersectsWith(borders[j].Bounds))Check(Relation(borders[i],borders[j])==M.IntersectionDetail.Empty,"TRACE_OFFSET");Budget(sw);
   }
  }
  // Deepest nested contours first. Filtering never changes the mask or
  // bypasses validation of unselected boundaries.
  var depth=new int[rings.Count];for(int i=0;i<rings.Count;i++)for(int j=0;j<rings.Count;j++)if(i!=j&&InRing(rings[j],rings[i][0]))depth[i]++;
  var selected=Enumerable.Range(0,paths.Count).Where(i=>filter==0||(filter==2)==holes[i]).OrderByDescending(i=>depth[i]).ThenBy(i=>i).Select(i=>paths[i]).ToList();
  Check(selected.Count>0,"TRACE_EMPTY");return selected;
 }
 internal static void SelfTest(){
  using(var b=new Bitmap(24,16,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(b)){g.Clear(Color.Transparent);g.FillRectangle(Brushes.Black,2,2,12,12);g.CompositingMode=CompositingMode.SourceCopy;g.FillRectangle(Brushes.Transparent,5,5,6,6);g.FillRectangle(Brushes.Black,18,3,4,4);g.FillRectangle(Brushes.Black,23,15,1,1);}
   var m=Select(b,0,128,false,2);var r=Outline(m,24,16,true);
   Check(m.Removed==1&&r.Count==3&&r.All(q=>q.Count==5&&q.First()==q.Last()),"trace ring island noise");
   Check(r.SelectMany(q=>q).Min(q=>q.X)==2&&r.SelectMany(q=>q).Max(q=>q.X)==22&&r.SelectMany(q=>q).Min(q=>q.Y)==2,"trace nominal margins");
   Check(Profile(r,0,1,1).Count==2&&Profile(r,0,2,1).Count==1,"trace ring classification");
   var inner=Profile(r,1,0,1);var outer=Profile(r,2,0,1);
   Check(inner.SelectMany(q=>q).Min(q=>q.X)>2&&outer.SelectMany(q=>q).Min(q=>q.X)<2,"trace compensation");
   bool blocked=false;try{Profile(r,1,0,10);}catch(FormatException){blocked=true;}Check(blocked,"trace collapsed island blocked");
   Check(Outline(m,24,16,false).Sum(q=>q.Count)>r.Sum(q=>q.Count),"exact collinear reduction");
   using(var preview=Preview(m)){Check(preview.Width==24&&preview.Height==16,"trace mask preview");}
  }
  using(var b=new Bitmap(3,3,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
   b.SetPixel(0,0,Color.Black);b.SetPixel(1,1,Color.Black);
   bool rejected=false;try{Outline(Select(b,0,128,false,1),3,3,true);}catch(FormatException ex){rejected=ex.Message=="TRACE_DIAGONAL";}Check(rejected,"trace ambiguous corner blocked");
   b.SetPixel(0,0,Color.White);b.SetPixel(1,1,Color.FromArgb(120,255,255,255));b.SetPixel(2,2,Color.FromArgb(255,160,160,160));
   var r=Outline(Select(b,0,20,true,1),3,3,true);Check(r.Count==1&&r[0].Min(q=>q.Y)==2,"inverted alpha threshold image edge");
   Check(Outline(Select(b,150,170,false,1),3,3,true).Count==1,"brightness interval");
   bool empty=false;try{Outline(Select(b,1,10,false,1),3,3,true);}catch(FormatException ex){empty=ex.Message=="TRACE_EMPTY";}Check(empty,"trace empty blocked");
  }
  using(var nestedImage=new Bitmap(40,40,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(nestedImage)){g.Clear(Color.White);g.FillRectangle(Brushes.Black,2,2,36,36);g.FillRectangle(Brushes.White,8,8,24,24);g.FillRectangle(Brushes.Black,15,15,10,10);}
   var nr=Outline(Select(nestedImage,0,128,false,1),40,40,true);
   var inside=Profile(nr,1,0,1);var outside=Profile(nr,2,0,1);
   Check(nr.Count==3&&inside.Count==3&&outside.Count==3&&Profile(nr,0,1,1).Count==2&&Profile(nr,0,2,1).Count==1&&inside[0].Max(q=>q.X)<25,"Nested island stays independent, deepest contour first");
  }
  // Synthetic stair-step pointed logo: long slopes become true diagonal
  // segments within the declared tolerance; the rectangle and ring tests above
  // ensure nominal corners, topology, and independent islands remain unchanged.
  using(var logo=new Bitmap(80,80,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(logo)){g.Clear(Color.White);}
   for(int y=4;y<65;y++){int inset=y<25?0:(y-25)/2;for(int x=20+inset;x<60-inset;x++)logo.SetPixel(x,y,Color.Black);}
   var mask=Select(logo,0,128,false,1);var exact=Outline(mask,20,20,false);var clean=Outline(mask,20,20,true);
   Check(mask.Refined&&clean.Count==1&&clean[0].Count<exact[0].Count/4&&clean[0].Zip(clean[0].Skip(1),(a,b)=>Math.Abs(a.X-b.X)>.5&&Math.Abs(a.Y-b.Y)>.5).Any(v=>v),"Pointed logo: real oblique G1 segments replace pixel stairs");
   Check(clean[0].First()==clean[0].Last()&&Math.Abs(clean[0].Min(v=>v.Y)-exact[0].Min(v=>v.Y))<=.3&&Profile(clean,0,0,1).Count==1,"Pointed logo keeps tip and closed geometry");
  }
  // Real file decoder coverage: lossless alpha, opaque BMP and lossy JPEG.
  string folder=Path.Combine(Path.GetTempPath(),"mcnc-trace-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
  try{
   using(var artwork=new Bitmap(48,32,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
    using(var g=Graphics.FromImage(artwork)){g.Clear(Color.Transparent);g.FillRectangle(Brushes.Black,5,5,20,20);}
    string png=Path.Combine(folder,"art.png");artwork.Save(png,System.Drawing.Imaging.ImageFormat.Png);
    using(var decoded=Load(png)){Check(decoded.Width==48&&decoded.Height==32&&decoded.GetPixel(0,0).A==0&&decoded.GetPixel(10,10).A==255,"PNG decoded alpha preserved");Check(Outline(Select(decoded,0,128,false,1),48,32,true).Count==1,"PNG source contour");}
    using(var g=Graphics.FromImage(artwork)){g.Clear(Color.White);g.FillEllipse(Brushes.Black,5,5,34,22);}
    foreach(var fmt in new[]{System.Drawing.Imaging.ImageFormat.Bmp,System.Drawing.Imaging.ImageFormat.Jpeg}){
     string file=Path.Combine(folder,fmt==System.Drawing.Imaging.ImageFormat.Bmp?"art.bmp":"art.jpg");artwork.Save(file,fmt);
     using(var decoded=Load(file)){var rr=Outline(Select(decoded,0,128,false,1),48,32,true);Check(decoded.Width==48&&decoded.Height==32&&rr.Count==1&&rr[0].Count>8&&rr[0].First()==rr[0].Last(),"Decoded rounded silhouette "+fmt.ToString());}
    }
   }
  }finally{Directory.Delete(folder,true);}
 }
}

class Studio:Form {
 // Prepare vector artwork before toolpath generation; source and mask never appear in machining view.
 Bitmap imageSource,traceMask;
 List<List<PointF>> traceOutline;
 double traceWidth,traceHeight;
 bool traceImported; Button traceImport,traceEdit;
 ComboBox traceProfile=new NightBox(),traceFilter=new NightBox(),traceBackground=new NightBox();
 NumericUpDown traceLow,traceHigh,traceMinimum;
 CheckBox traceInvert,traceSimplify,traceOverlay;
 Label traceInfo;
 bool Tracing(){return operation.SelectedIndex==1;}
 void ClearTracePreview(){if(traceMask!=null){traceMask.Dispose();traceMask=null;}traceOutline=null;traceWidth=traceHeight=0;if(traceInfo!=null)traceInfo.Text=L("Disegni ad alto contrasto, non fotografie. Trasparenza < 50% esclusa; tratti spessi diventano bordi.","High contrast artwork, not photographs. Alpha below 50% excluded; thick lines become boundaries.");}
 void ClearImage(){traceImported=false;if(imageSource!=null){imageSource.Dispose();imageSource=null;}ClearTracePreview();if(traceImport!=null)TraceVisibility();}
 string TraceError(string code){
  switch(code){
   case "TRACE_FILE":return L("Formato o file non valido (PNG, JPEG, BMP; massimo 16 MB).","Invalid format or file (PNG, JPEG, BMP; 16 MB max).");
   case "TRACE_IMAGE_SIZE":return L("Immagine troppo grande (massimo 16 milioni di pixel).","Image too large (16 million pixels max).");
   case "TRACE_LIMIT":return L("Ricalco troppo complesso: massimo 2 milioni di pixel, 60.000 lati, 20.000 vertici e 256 contorni; riduci dettagli e risoluzione.","Trace too complex: max 2 million pixels, 60,000 edges, 20,000 vertices and 256 loops; reduce detail and resolution.");
   case "TRACE_DIAGONAL":return L("Contatto diagonale ambiguo: modifica soglia o disegno. Nessun bordo unito automaticamente.","Ambiguous diagonal contact: adjust threshold or artwork. No automatic joining.");
   case "TRACE_RANGE":return L("Intervallo luminosità o utensile non valido.","Invalid brightness interval or cutter.");
   case "TRACE_SCALE":return L("Scala non valida o pixel troppo piccoli (< 0,003 mm): ingrandisci l'immagine o riduci risoluzione.","Invalid scale or pixels too small (< 0.003 mm): enlarge or reduce resolution.");
   case "TRACE_EMPTY":return L("Nessun contorno corrispondente. Controlla soglie, trasparenza e filtro.","No matching contour. Check thresholds, transparency and filter.");
   case "TRACE_OFFSET":return L("Compensazione non sicura per la topologia: riduci il diametro o ingrandisci il disegno.","Offset cannot preserve topology: reduce diameter or enlarge artwork.");
   default:return code;
  }
 }
 void TraceVisibility(){
  bool image=Tracing(),prepare=image&&!traceImported&&imageSource!=null;
  foreach(Control c in new Control[]{traceBackground,traceLow.Parent,traceHigh.Parent,traceMinimum.Parent,traceInvert,traceSimplify,traceOverlay,traceInfo,traceImport})c.Visible=prepare;
  foreach(Control c in new Control[]{traceProfile,traceFilter,traceEdit})c.Visible=image&&traceImported;
  spacing.Parent.Visible=threshold.Parent.Visible=operation.SelectedIndex==0&&strategy.SelectedIndex==3;
 }
 void ImportTrace(){
  Need(Tracing()&&imageSource!=null,L("Carica prima un'immagine.","Load an image first."));
  InvalidateApproval();ResetPath();traceImported=false;RebuildImage();
  Need(traceOutline!=null&&traceOutline.Count>0,L("Nessun contorno da importare.","No boundaries to import."));
  traceImported=true;TraceVisibility();FreePreviewNow(true);
 }
 void EditTrace(){traceImported=false;InvalidateApproval();ResetPath();TraceVisibility();FreePreviewNow(true);}
 void SetupImageTrace(){
  traceLow=Field(L("Luminosità minima","Minimum brightness"),0,0,255,0);traceHigh=Field(L("Luminosità massima","Maximum brightness"),128,0,255,0);
  traceMinimum=Field(L("Min. pixel per isola","Min. pixels per island"),1,1,10000,0);
  traceInvert=new CheckBox{Text=L("Inverte luminosità","Invert brightness"),AutoSize=true,ForeColor=white};
  traceSimplify=new CheckBox{Text=L("Regolarizza bordi (max 0,50 mm)","Smooth edges (max 0.50 mm)"),Checked=true,AutoSize=true,ForeColor=white};
  side.Controls.Add(traceInvert);side.Controls.Add(traceSimplify);
  SelectBox(traceProfile,L("Profilo sulla linea","Profile on line"),L("Interno al disegno","Inside artwork"),L("Esterno al disegno","Outside artwork"));traceProfile.Width=272;
  SelectBox(traceFilter,L("Tutti i contorni","All boundaries"),L("Solo sagome","Outer shapes only"),L("Solo fori","Holes only"));traceFilter.Width=272;
  SelectBox(traceBackground,L("Sfondo: maschera","Background: mask"),L("Sfondo: originale","Background: original"),L("Sfondo: nessuno","Background: none"));traceBackground.Width=272;
  traceOverlay=new CheckBox{Text=L("Mostra contorni del ricalco","Show traced boundaries"),Checked=true,AutoSize=true,ForeColor=white};side.Controls.Add(traceOverlay);
  traceInfo=new Label{Width=272,Height=88,ForeColor=white,Text=L("Disegni ad alto contrasto, non fotografie. Trasparenza < 50% esclusa; tratti spessi diventano bordi.","High contrast artwork, not photographs. Alpha below 50% excluded; thick lines become boundaries.")};side.Controls.Add(traceInfo);
  traceImport=Btn(L("Importa vettori","Import vectors"),ImportTrace,true);traceImport.Width=272;side.Controls.Add(traceImport);side.Controls.SetChildIndex(traceImport,side.Controls.GetChildIndex(traceInfo));
  traceEdit=Btn(L("Modifica immagine","Edit image"),EditTrace,false);traceEdit.Width=272;side.Controls.Add(traceEdit);
  Action changed=()=>{ClearTracePreview();InvalidateApproval();ResetPath();};
  foreach(var n in new[]{traceLow,traceHigh,traceMinimum})n.ValueChanged+=(o,e)=>changed();
  foreach(var c in new[]{traceProfile,traceFilter})c.SelectedIndexChanged+=(o,e)=>changed();
  traceInvert.CheckedChanged+=(o,e)=>changed();traceSimplify.CheckedChanged+=(o,e)=>changed();
  traceOverlay.CheckedChanged+=(o,e)=>canvas.Invalidate();traceBackground.SelectedIndexChanged+=(o,e)=>canvas.Invalidate();
  FormClosed+=(o,e)=>ClearImage();
 }
 void RebuildImage(){
  Need(imageSource!=null,L("Carica un'immagine.","Load an image."));
  ClearTracePreview();
  Need(Tracing(),L("Seleziona ricalco immagini.","Select image tracing."));
  traceWidth=(double)width.Value;traceHeight=lockAspect.Checked?traceWidth*imageSource.Height/imageSource.Width:(double)engravingHeight.Value;
  try{
   var mask=ImageTraceKernel.Select(imageSource,(int)traceLow.Value,(int)traceHigh.Value,traceInvert.Checked,(int)traceMinimum.Value);
   if(!traceImported)traceMask=ImageTraceKernel.Preview(mask);
   traceOutline=ImageTraceKernel.Outline(mask,traceWidth,traceHeight,traceSimplify.Checked);
   traceInfo.Text=L("Contorni: ","Boundaries: ")+traceOutline.Count+L(" · isole filtrate: "," · islands filtered: ")+mask.Removed+
     (mask.RefineFallback?L(" · contorni esatti (regolarizzazione non sicura)"," · exact boundaries (refinement unsafe)"):mask.Refined?L(" · bordi regolarizzati"," · edges refined"):"")+
     L("\nTratti spessi = bordi. Alpha < 50% escluso. Non adatto alle foto.","\nThick lines = boundaries. Alpha below 50% excluded. Not for photographs.");
   if(!traceImported){stat.Text=L("Immagine pronta: importa i vettori per lavorare.","Artwork ready: import vectors to machine.");canvas.Invalidate();return;}
   var paths=ImageTraceKernel.Profile(traceOutline,traceProfile.SelectedIndex,traceFilter.SelectedIndex,FreeEffective());
   Generate(paths,traceWidth,traceHeight);
  }catch(Exception ex){canvas.Invalidate();throw new FormatException(TraceError(ex.Message),ex);}
 }

 // Shared conservative 2D stock/holding geometry. Dimensions in millimetres,
 // referenced to the nominal workpiece; no change to the G54 origin.
 sealed class Holding2D {
  internal decimal XMargin,YMargin;internal int Mode,Side;
  internal List<decimal[]> Boxes=new List<decimal[]>();
  internal bool Active{get{return XMargin>0||YMargin>0||Mode>0||Boxes.Count>0;}}
  internal decimal[] Encode(){Need(Boxes.Count<=32&&Mode>=0&&Mode<=4&&Side>=0&&Side<4&&XMargin>=0&&XMargin<=100&&YMargin>=0&&YMargin<=100,"Invalid holding config");return new[]{XMargin,YMargin,(decimal)Mode,(decimal)Side}.Concat(Boxes.SelectMany(b=>b)).ToArray();}
  internal static Holding2D Decode(decimal[] data){
   Need(data!=null&&data.Length>=4&&(data.Length-4)%6==0&&data.Length<=196,"Invalid holding project");
   Need(data[0]>=0&&data[0]<=100&&data[1]>=0&&data[1]<=100&&data[2]>=0&&data[2]<=4&&data[2]==decimal.Truncate(data[2])&&data[3]>=0&&data[3]<4&&data[3]==decimal.Truncate(data[3]),"Invalid holding project values");
   var h=new Holding2D{XMargin=data[0],YMargin=data[1],Mode=(int)data[2],Side=(int)data[3]};
   for(int i=4;i<data.Length;i+=6){var b=data.Skip(i).Take(6).ToArray();Need(b[0]>=0&&b[0]<=3&&b[0]==decimal.Truncate(b[0])&&b[1]>=0&&b[1]<=480&&b[2]>0&&b[2]<=480&&b[3]>=0&&b[3]<=100&&b[4]>=0&&b[4]<=100&&b[3]+b[4]>0&&b[5]>=0&&b[5]<=100,"Invalid declared fixture");h.Boxes.Add(b);}return h;
  }
  internal Holding2D Copy(){return new Holding2D{XMargin=XMargin,YMargin=YMargin,Mode=Mode,Side=Side,Boxes=Boxes.Select(b=>(decimal[])b.Clone()).ToList()};}
  internal W.Rect Frame(double w,double h,double x,double y){Need(w>0&&h>0&&w+2*(double)XMargin<=1000&&h+2*(double)YMargin<=1000,"Invalid stock size");return new W.Rect(x-(double)XMargin,y-(double)YMargin,w+2*(double)XMargin,h+2*(double)YMargin);}
  internal W.Rect Box(W.Rect stock,decimal[] b){
   Need(b!=null&&b.Length==6&&b[0]>=0&&b[0]<=3&&b[0]==decimal.Truncate(b[0]),"Invalid fixture side");
   int side=(int)b[0];double p=(double)b[1],w=(double)b[2],inside=(double)b[3],outside=(double)b[4],h=(double)b[5];
   Need(p>=0&&w>0&&inside>=0&&outside>=0&&inside+outside>0&&h>=0&&h<=100&&p+w<=(side<2?stock.Height:stock.Width)+1e-8&&inside<=(side<2?stock.Width:stock.Height)+1e-8,"Fixture does not fit configured stock");
   if(side<2)return new W.Rect(side==0?stock.Left-outside:stock.Right-inside,stock.Top+p,outside+inside,w);
   return new W.Rect(stock.Left+p,side==2?stock.Top-outside:stock.Bottom-inside,w,outside+inside);
  }
  static bool Cross(W.Point a,W.Point b,W.Rect r,double radius){
   r.Inflate(radius,radius);double lo=0,hi=1;double[] start={a.X,a.Y},delta={b.X-a.X,b.Y-a.Y},min={r.Left,r.Top},max={r.Right,r.Bottom};
   for(int i=0;i<2;i++){if(Math.Abs(delta[i])<1e-12){if(start[i]<min[i]||start[i]>max[i])return false;continue;}double t0=(min[i]-start[i])/delta[i],t1=(max[i]-start[i])/delta[i];lo=Math.Max(lo,Math.Min(t0,t1));hi=Math.Min(hi,Math.Max(t0,t1));if(lo>hi)return false;}return true;
  }
  // Inspect generated G0/G1 XY. Every XY approach is conservatively screened
  // as a potential plunge/retract; cuts are screened at nominal stock-top
  // or below, even for dry-run programs. Unknown start and holder still require
  // physical verification. The writer emits explicit complete XY pairs.
  internal bool Hits(string code,W.Rect frame,double radius,double safe){
   Need(Boxes.Count<=32&&radius>0&&safe>0,"Invalid fixture screening parameters");if(Boxes.Count==0)return false;
   var boxes=Boxes.Select(b=>Box(frame,b)).ToArray();W.Point? previous=null;
   foreach(string line in code.Split('\n')){
    var raw=line.Trim();if(!(raw.StartsWith("G0 X",StringComparison.Ordinal)||raw.StartsWith("G1 X",StringComparison.Ordinal)))continue;
    var words=raw.Split(' ');Need(words.Length>=3&&words[2].StartsWith("Y"),"Invalid fixture screening move");
    var q=new W.Point(Double.Parse(words[1].Substring(1),ci),Double.Parse(words[2].Substring(1),ci));bool rapid=words[0]=="G0";
    for(int k=0;k<boxes.Length;k++){
     if(Cross(q,q,boxes[k],radius))return true;
     if(previous.HasValue&&(!rapid||safe<=(double)Boxes[k][5]+.001)&&Cross(previous.Value,q,boxes[k],radius))return true;
    }previous=q;
   }return false;
  }
  internal W.Rect Bounds(W.Rect frame){var r=frame;foreach(var b in Boxes)r.Union(Box(frame,b));return r;}
  internal void Draw(Graphics g,W.Rect stock,Func<W.Point,PointF> map,bool collision){
   var p=new[]{new W.Point(stock.Left,stock.Top),new W.Point(stock.Right,stock.Top),new W.Point(stock.Right,stock.Bottom),new W.Point(stock.Left,stock.Bottom)};
   using(var pen=new Pen(Color.Gold,1.3f))using(var brush=new SolidBrush(Color.FromArgb(32,Color.Gold))){g.FillPolygon(brush,p.Select(map).ToArray());g.DrawPolygon(pen,p.Select(map).ToArray());}
   if(Mode==2||Mode==3){using(var pen=new Pen(Color.DeepSkyBlue,2){EndCap=LineCap.ArrowAnchor}){Action<int> draw=k=>{var a=k==0?new W.Point(stock.Left,stock.Top+stock.Height/2):k==1?new W.Point(stock.Right,stock.Top+stock.Height/2):k==2?new W.Point(stock.Left+stock.Width/2,stock.Top):new W.Point(stock.Left+stock.Width/2,stock.Bottom);var b=map(a);var q=map(new W.Point(a.X+(k==0?-1:k==1?1:0),a.Y+(k==2?-1:k==3?1:0)));double d=Math.Sqrt((q.X-b.X)*(q.X-b.X)+(q.Y-b.Y)*(q.Y-b.Y));if(d>.00001)g.DrawLine(pen,new PointF((float)(b.X+(q.X-b.X)*18/d),(float)(b.Y+(q.Y-b.Y)*18/d)),b);};draw(Side);if(Mode==3)draw(Side^1);}}
   Color color=collision?Color.OrangeRed:Color.DeepSkyBlue;
   foreach(var b in Boxes){var r=Box(stock,b);var poly=new[]{map(r.TopLeft),map(r.TopRight),map(r.BottomRight),map(r.BottomLeft)};using(var pen=new Pen(color,1.6f))using(var brush=new SolidBrush(Color.FromArgb(95,color))){g.FillPolygon(brush,poly);g.DrawPolygon(pen,poly);}}
  }
  internal static void SelfTest(){var h=new Holding2D{XMargin=5,YMargin=5,Mode=4};h.Boxes.Add(new[]{0M,5M,10M,5M,4M,6M});var r=h.Frame(20,20,-10,-10);var b=h.Box(r,h.Boxes[0]);Need(b.Left==-19&&b.Right==-10&&b.Top==-10,"2D stock-relative fixture and centred G54");
   Need(h.Hits("G0 X0 Y0\nG1 X-11 Y0\n",r,.5,8),"2D clamp cutting hit");Need(h.Hits("G0 X-22 Y0\nG0 X0 Y0\n",r,.5,5),"2D clamp rapid hit");Need(!h.Hits("G0 X-22 Y0\nG0 X0 Y0\n",r,.5,8),"2D raised rapid clears explicit box");Need(!h.Hits("G0 X0 Y0\nG1 X6 Y0\n",r,.5,5),"2D clamp clearance");Need(Decode(h.Encode()).Boxes.Single().SequenceEqual(h.Boxes.Single()),"Holding config roundtrip");h.Boxes[0][5]=0;Need(Decode(h.Encode()).Boxes.Single()[5]==0&&h.Hits("G0 X0 Y0\nG1 X-11 Y0\n",r,.5,8),"Flush fixture keeps cutting guard and exact zero height");}
 }
 Holding2D EditHolding2D(IWin32Window owner,Holding2D old){
  var h=old.Copy();using(var f=new Form{Text=L("Grezzo e fissaggi","Stock and holding"),Size=new Size(480,690),MinimumSize=new Size(455,580),StartPosition=FormStartPosition.CenterParent,BackColor=ink,ForeColor=white,Font=Font}){
   var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(8),BackColor=ink};var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,BackColor=navy};f.Controls.Add(flow);f.Controls.Add(bottom);
   Func<string,decimal,decimal,decimal,NumericUpDown> number=(label,value,min,max)=>{var panel=new Panel{Width=400,Height=34};var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,DecimalPlaces=2,Increment=.5M,BackColor=navy,ForeColor=white,Dock=DockStyle.Right,Width=110};panel.Controls.Add(new Label{Text=label,Width=280,Height=33,TextAlign=ContentAlignment.MiddleLeft});panel.Controls.Add(n);flow.Controls.Add(panel);return n;};
   var mx=number(L("Margine X per lato (mm)","X margin per side (mm)"),h.XMargin,0,100);var my=number(L("Margine Y per lato (mm)","Y margin per side (mm)"),h.YMargin,0,100);
   var mode=new NightBox{Width=400,BackColor=navy,ForeColor=white,DropDownStyle=ComboBoxStyle.DropDownList};mode.Items.AddRange(new[]{L("Non dichiarato","Not declared"),L("Biadesivo","Tape"),L("Morsetti laterali","Side clamps"),L("Morsa","Vise"),L("Staffe / ingombri","Straps / envelopes")});mode.SelectedIndex=h.Mode;flow.Controls.Add(mode);
   var side=new NightBox{Width=400,BackColor=navy,ForeColor=white,DropDownStyle=ComboBoxStyle.DropDownList};side.Items.AddRange(new[]{"−X","+X","−Y","+Y"});side.SelectedIndex=h.Side;flow.Controls.Add(side);
   var pos=number(L("Posizione dal lato minimo (mm)","Position from minimum edge (mm)"),0,0,480);var width=number(L("Larghezza staffa","Clamp width"),10,.1M,480);var inside=number(L("Sporgenza dentro","Inward overlap"),5,0,100);var outside=number(L("Ingombro fuori","Outward reach"),5,0,100);var height=number(L("Altezza sopra grezzo (mm)","Height above stock (mm)"),h.Mode==4?5:0,0,100);
   var list=new ListBox{Width=400,Height=90,BackColor=navy,ForeColor=white};flow.Controls.Add(list);Action refresh=()=>{list.Items.Clear();foreach(var b in h.Boxes)list.Items.Add(side.Items[(int)b[0]]+" · "+b[1]+" / "+b[2]+" mm · Z+"+b[5]);};refresh();
   var buttons=new FlowLayoutPanel{Width=400,Height=42};buttons.Controls.Add(Btn(L("Aggiungi ingombro","Add envelope"),()=>{Need(h.Boxes.Count<32&&inside.Value+outside.Value>0,L("Controlla numero e sporgenza degli ingombri.","Check envelope count and reach."));h.Boxes.Add(new[]{(decimal)side.SelectedIndex,pos.Value,width.Value,inside.Value,outside.Value,height.Value});refresh();},true));buttons.Controls.Add(Btn(L("Rimuovi","Remove"),()=>{if(list.SelectedIndex>=0){h.Boxes.RemoveAt(list.SelectedIndex);refresh();}},false));flow.Controls.Add(buttons);
   flow.Controls.Add(new Label{Width=400,Height=72,ForeColor=Color.Orange,Text=L("Solo ingombri dichiarati. Verifica fisicamente fissaggi, biadesivo, pinza, posizione iniziale e quote Z. Le frecce non indicano ingombri controllati.","Declared envelopes only. Physically check workholding, tape, holder, start and Z clearance. Arrows are not checked envelopes.")});
   Action show=()=>{bool visible=mode.SelectedIndex>=2;side.Visible=visible;foreach(var n in new[]{pos,width,inside,outside,height})n.Parent.Visible=visible;buttons.Visible=list.Visible=visible||h.Boxes.Count>0;};mode.SelectedIndexChanged+=(o,e)=>{height.Value=mode.SelectedIndex==4?5:0;show();};show();
   bottom.Controls.Add(Btn(L("Applica","Apply"),()=>{h.XMargin=mx.Value;h.YMargin=my.Value;h.Mode=mode.SelectedIndex;h.Side=side.SelectedIndex;f.DialogResult=DialogResult.OK;f.Close();},true));bottom.Controls.Add(Btn(L("Annulla","Cancel"),()=>f.Close(),false));return f.ShowDialog(owner)==DialogResult.OK?h:old;
  }
 }
 Holding2D freeHolding=new Holding2D();bool freeHoldingHit,freeHoldingFrame;
 W.Rect FreeHoldingFrame(){var a=OriginFrame.Anchor(workOrigin.SelectedIndex,lastOriginWidth,lastOriginHeight);return freeHolding.Frame(lastOriginWidth,lastOriginHeight,-a.X,-a.Y);}

 static CultureInfo ci=CultureInfo.InvariantCulture;
 // Navy and amber theme. Legacy mint field is the visual accent, not a safety state.
 static Color ink=Color.FromArgb(17,24,39), navy=Color.FromArgb(25,34,54), mint=Color.FromArgb(245,172,69), white=Color.WhiteSmoke;

 ComboBox operation=new NightBox(),tools=new NightBox(),materials=new NightBox(),shape=new NightBox(),offset=new NightBox();
 ComboBox workOrigin=new NightBox();double lastOriginWidth,lastOriginHeight,externalOriginWidth=-1,externalOriginHeight=-1;
 ComboBox cncOperation=new NightBox();Button workspaceButton;bool syncingWorkspace;bool PcbWorkspace{get{return operation.SelectedIndex==2;}}
 void SetWorkspace(bool pcb){int target=pcb?2:(cncOperation.SelectedIndex==1?1:cncOperation.SelectedIndex==2?3:0);operation.SelectedIndex=target;RevealBasicWorkspace(pcb?1:0);}
 void SyncWorkspace(){syncingWorkspace=true;try{operation.Visible=false;cncOperation.Visible=!PcbWorkspace;if(!PcbWorkspace){int i=operation.SelectedIndex==3?2:operation.SelectedIndex;cncOperation.SelectedIndex=Math.Max(0,Math.Min(2,i));}if(workspaceButton!=null)workspaceButton.Text=PcbWorkspace?L("Area PCB","PCB workspace"):L("Area CNC","CNC workspace");}finally{syncingWorkspace=false;}}
 // Permanent area navigation. The shared FREE assembly contains no PRO engines.
 // PRO installs a verified-license route and embeds its own dedicated areas.
 Panel workspaceBasic,workspaceOverlay; TableLayoutPanel workspaceNav;
 Button[] areaButtons=new Button[4]; Panel workspaceLock;
 int currentArea=0; Func<int,bool> workspaceRoute; Func<bool> workspaceEntitled;
 Action workspaceActivate;
 TableLayoutPanel BuildWorkspaceNavigation(){
  var bar=new TableLayoutPanel{Dock=DockStyle.Top,Height=46,ColumnCount=4,RowCount=1,Padding=new Padding(8,3,8,3),BackColor=navy,Margin=new Padding(0)};
  for(int i=0;i<4;i++){bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));int area=i;var button=Btn("",()=>OpenWorkspaceArea(area),false);button.AutoSize=false;button.Dock=DockStyle.Fill;button.Margin=new Padding(3);button.Font=new Font(Font.FontFamily,10,FontStyle.Bold);areaButtons[i]=button;bar.Controls.Add(button,i,0);}
  workspaceNav=bar;RefreshWorkspaceNavigation();return bar;
 }
 void RefreshWorkspaceNavigation(){
  if(workspaceNav==null)return;bool active=workspaceEntitled!=null&&workspaceEntitled();
  var names=new[]{"CNC 2D","PCB",active?L("STEP · Meccanica","STEP · Mechanical"):"🔒 STEP",active?L("STL · Rilievo","STL · Relief"):"🔒 STL"};
  for(int i=0;i<4;i++){var b=areaButtons[i];if(b==null)continue;b.Text=names[i];b.AccessibleName=i>=2&&!active?names[i]+L(" · Richiede PRO"," · Requires PRO"):names[i];b.BackColor=currentArea==i?mint:Color.FromArgb(37,50,74);b.ForeColor=currentArea==i?ink:white;}
 }
 void OpenWorkspaceArea(int area){
  Need(area>=0&&area<4,"Workspace");
  if(workspaceRoute!=null&&workspaceRoute(area))return;
  if(area<2){SetWorkspace(area==1);return;}
  ShowLockedWorkspace(area);
 }
 void PauseSharedWorkspace(){
  if(save==null)return;freeRegen.Stop();InvalidateApproval();ResetPath();freeRegen.Stop();
 }
 void RevealBasicWorkspace(int area){
  if(workspaceBasic==null)return;
  if(workspaceOverlay.Visible)PauseSharedWorkspace();
  // Hide a retained PRO control; never dispose it on navigation.
  foreach(Control c in workspaceOverlay.Controls)c.Visible=false;
  workspaceOverlay.Visible=false;workspaceBasic.Visible=true;currentArea=area;RefreshWorkspaceNavigation();
 }
 void RevealWorkspace(Control control,int area){
  Need(workspaceBasic!=null&&workspaceOverlay!=null&&control!=null,"Workspace host");
  PauseSharedWorkspace();workspaceBasic.Visible=false;
  foreach(Control c in workspaceOverlay.Controls)c.Visible=false;
  if(!workspaceOverlay.Controls.Contains(control)){var form=control as Form;if(form!=null){Need(!form.TopLevel,"Embedded workspace required");}control.Dock=DockStyle.Fill;workspaceOverlay.Controls.Add(control);}
  workspaceOverlay.Visible=true;control.BringToFront();control.Visible=true;currentArea=area;RefreshWorkspaceNavigation();
 }
 void ShowLockedWorkspace(int area){
  if(workspaceLock!=null){workspaceOverlay.Controls.Remove(workspaceLock);workspaceLock.Dispose();}
  workspaceLock=new Panel{BackColor=ink,Dock=DockStyle.Fill,Padding=new Padding(24)};
  var card=new FlowLayoutPanel{BackColor=navy,Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(22)};
  var title=new Label{Text=area==2?L("STEP · Meccanica","STEP · Mechanical"):L("STL · Rilievo 3D","STL · 3D relief"),AutoSize=true,ForeColor=mint,Font=new Font(Font.FontFamily,18,FontStyle.Bold)};
  var description=new Label{Text=L("Funzione PRO. Le aree CNC 2D e PCB base restano gratuite.","PRO feature. CNC 2D and basic PCB remain free."),AutoSize=true,ForeColor=white,MaximumSize=new Size(650,0),Margin=new Padding(3,10,3,10)};
  card.Controls.Add(title);card.Controls.Add(description);card.Controls.Add(Btn(L("Acquista / attiva PRO · €4,90","Buy / activate PRO · €4.90"),()=>{if(workspaceActivate!=null)workspaceActivate();else Process.Start("https://myminicnc.it/studio-pro"+(en?"-en":"")+".php");},true));
  workspaceLock.Controls.Add(card);RevealWorkspace(workspaceLock,area);
 }

 List<int> toolRows=new List<int>();List<string> materialKeys=new List<string>();bool syncing;int builtInCount;
 CheckBox approved=new CheckBox();Label profileStatus;
 NumericUpDown rpm,teeth,chip,step,high;
 
 Label hint;
 List<string[]> records=new List<string[]>();
 string library=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyMiniCNC","tools-v3.tsv");
 static bool testing;
 static string LanguageFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyMiniCNC","language.txt");
 static bool EnglishFor(string[] args){if(args.Contains("en"))return true;if(args.Contains("it"))return false;try{if(File.Exists(LanguageFile))return File.ReadAllText(LanguageFile).Trim()=="en";}catch{}return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="it";}
 static void SaveLanguage(bool english){try{Directory.CreateDirectory(Path.GetDirectoryName(LanguageFile));File.WriteAllText(LanguageFile,english?"en":"it");}catch{}}
 // First-run onboarding is deliberately offline: no machine connection or real cut.
 string wizardMarker=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyMiniCNC","onboarding-v1.txt");
 static bool WizardSeen(string path){try{return File.Exists(path)&&File.ReadAllText(path).Trim()=="1";}catch{return false;}}
 static void RememberWizard(string path){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"1");}
 void ShowWizard(){
 using(var w=new WizardDialog(this)){
 var result=w.ShowDialog(this);
 if(result==DialogResult.OK){ApplyWizard(w.Job,w.Tool,w.Demo);}
 if(result==DialogResult.OK||result==DialogResult.Ignore){
 try{RememberWizard(wizardMarker);}catch(Exception ex){MessageBox.Show(L("Impossibile salvare la preferenza di avvio: ","Could not save the startup preference: ")+ex.Message,Text);}
 }
 }}
 void ApplyWizard(int job,int tool,bool demo){
 Need(job>=0&&job<operation.Items.Count&&tool>=0&&tool<records.Count,"Wizard");
 cut.Checked=false;operation.SelectedIndex=job;SelectRecord(tool);ApplyTool();
 ResetPath();
 if(!demo)return;
 // These dimensions describe a demo, not a machine or material recommendation.
 if(job==0){strategy.SelectedIndex=0;loops.SelectedIndex=0;words.Text="MyMiniCNC";width.Value=60;TextPath();}
 else if(job==1){
 width.Value=40;traceLow.Value=0;traceHigh.Value=150;traceProfile.SelectedIndex=0;traceFilter.SelectedIndex=0;
 ClearImage();imageSource=new Bitmap(240,120);
 using(var g=Graphics.FromImage(imageSource)){g.Clear(Color.White);g.FillRectangle(Brushes.Black,20,20,70,80);g.FillEllipse(Brushes.Black,130,20,80,80);}
 FreeAutoStart(1);ImportTrace();
 }
 else if(job==2)Board(Example);
 else{shape.SelectedIndex=0;offset.SelectedIndex=0;width.Value=40;high.Value=25;Contour();}
 }
 sealed class WizardDialog:Form {
 readonly Studio owner; int page;
 readonly Label progress=new Label(),heading=new Label(),description=new Label(),details=new Label();
 readonly ComboBox jobs=new NightBox(),profiles=new NightBox(),materialChoice=new NightBox();
 readonly List<string> wizardMaterials;List<int> wizardTools=new List<int>();
 readonly CheckBox example=new CheckBox();
 readonly Button back,next,skip,close;
 internal int Job{get{return jobs.SelectedIndex;}}
 internal int Tool{get{return profiles.SelectedIndex>=0&&profiles.SelectedIndex<wizardTools.Count?wizardTools[profiles.SelectedIndex]:-1;}}
 internal bool Demo{get{return example.Checked;}}
 internal int Page{get{return page;}}
 string L(string a,string b){return owner.L(a,b);}
 internal WizardDialog(Studio app){
 owner=app;Text=L("Primi passi · MyMiniCNC Studio","Getting started · MyMiniCNC Studio");Font=app.Font;
 StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.Sizable;
 MinimizeBox=false;MaximizeBox=false;ShowInTaskbar=false;MinimumSize=new Size(730,540);ClientSize=new Size(760,500);
 BackColor=ink;ForeColor=white;
 var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24),ColumnCount=1,RowCount=6};
 root.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
 root.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
 root.RowStyles.Add(new RowStyle(SizeType.Absolute,76));
 root.RowStyles.Add(new RowStyle(SizeType.Absolute,70));
 root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
 root.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
 Controls.Add(root);
 progress.Dock=DockStyle.Fill;progress.ForeColor=mint;progress.TextAlign=ContentAlignment.MiddleLeft;
 heading.Dock=DockStyle.Fill;heading.Font=new Font(Font.FontFamily,20,FontStyle.Bold);heading.ForeColor=white;
 description.Dock=DockStyle.Fill;description.ForeColor=white;
 details.Dock=DockStyle.Fill;details.ForeColor=mint;
 root.Controls.Add(progress,0,0);root.Controls.Add(heading,0,1);root.Controls.Add(description,0,2);
 var options=new Panel{Dock=DockStyle.Fill};root.Controls.Add(options,0,3);
 foreach(var c in new[]{jobs,profiles,materialChoice}){app.Dark(c);c.Width=578;c.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;options.Controls.Add(c);}
 profiles.Top=32;materialChoice.AccessibleName=L("Materiale","Material");
 jobs.AccessibleName=L("Lavorazione","Operation");profiles.AccessibleName=L("Profilo utensile","Tool profile");
 jobs.Items.AddRange(app.operation.Items.Cast<object>().ToArray());
 wizardMaterials=app.MaterialList();
 foreach(var k in wizardMaterials)materialChoice.Items.Add(app.MaterialLabel(k));
 jobs.SelectedIndex=Math.Max(0,app.operation.SelectedIndex);int selected=Math.Max(0,app.SelectedRecord());
 materialChoice.SelectedIndex=wizardMaterials.IndexOf(MaterialKey(app.records[selected][1]));LoadWizardTools(selected);
 example.Text=L("Carica un esempio e genera solo la prova a vuoto","Load an example and generate dry-run code only");
 example.Checked=true;example.AutoSize=true;example.Location=new Point(0,3);options.Controls.Add(example);
 root.Controls.Add(details,0,4);
 var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
 next=Btn(L("Avanti","Next"),()=>MovePage(1),true);
 back=Btn(L("Indietro","Back"),()=>MovePage(-1),false);
 skip=Btn(L("Salta e non mostrare più","Skip and don't show again"),()=>{DialogResult=DialogResult.Ignore;Close();},false);
 close=Btn(L("Annulla","Cancel"),()=>{DialogResult=DialogResult.Cancel;Close();},false);
 bar.Controls.Add(next);bar.Controls.Add(back);bar.Controls.Add(close);bar.Controls.Add(skip);
 root.Controls.Add(bar,0,5);AcceptButton=next;CancelButton=close;
 jobs.SelectedIndexChanged+=(o,e)=>{int i=wizardMaterials.IndexOf(Job==2?"PCB":"Other");if(materialChoice.SelectedIndex!=i)materialChoice.SelectedIndex=i;else Render();};
 materialChoice.SelectedIndexChanged+=(o,e)=>{LoadWizardTools(-1);Render();};
 profiles.SelectedIndexChanged+=(o,e)=>Render();
 example.CheckedChanged+=(o,e)=>Render();
 Render();
 }
 void LoadWizardTools(int preferred){
 if(materialChoice.SelectedIndex<0)return;string key=wizardMaterials[materialChoice.SelectedIndex];
 wizardTools=Enumerable.Range(0,owner.records.Count).Where(i=>MaterialKey(owner.records[i][1])==key).ToList();
 profiles.Items.Clear();foreach(int i in wizardTools)profiles.Items.Add(owner.ProfileLabel(i));if(wizardTools.Count>0)profiles.SelectedIndex=wizardTools.Contains(preferred)?wizardTools.IndexOf(preferred):0;
 }
 internal void MovePage(int direction){
 if(direction>0&&page==2){DialogResult=DialogResult.OK;Close();return;}
 page=Math.Max(0,Math.Min(2,page+direction));Render();
 }
 void Render(){
 progress.Text=L("PRIMI PASSI   ·   ","GETTING STARTED   ·   ")+(page+1)+" / 3";
 heading.Text=new[]{L("Scegli cosa creare","Choose what to create"),L("Materiale e utensile","Material and tool"),L("Inizia in sicurezza","Start safely")}[page];
 description.Text=new[]{
 L("Scegli una lavorazione. Puoi cambiare scelta in qualsiasi momento dal pannello principale.","Choose an operation. Change it at any time from the main panel."),
 L("Scegli materiale e fresa. I profili DEMO sono solo per anteprima; salva valori verificati in un profilo personale.","Choose material and cutter. DEMO profiles are preview only; save verified values in a personal profile."),
 L("Il wizard non collega né aziona la CNC. Puoi iniziare con un esempio in anteprima o aprire il pannello senza percorso.","The wizard does not connect to or operate your CNC. Start with a preview example or open the workspace without a path.")}[page];
 jobs.Visible=page==0;profiles.Visible=materialChoice.Visible=page==1;example.Visible=page==2;
 if(page==0){
 details.Text=new[]{
 L("Testo: scritte dai font Windows, tutti i bordi o solo sagome/fori.","Text: Windows font outlines, all edges or just outlines/holes."),
 L("Immagine: prepara e importa vettori da PNG, JPEG o BMP.","Image: prepare and import vectors from PNG, JPEG or BMP."),
 L("PCB: isolamento da un sottoinsieme di Gerber con origine normalizzata. Controlla il risultato con KiCad.","PCB: isolation from a Gerber subset with normalized origin. Cross-check with KiCad."),
 L("Contorni: rettangoli o cerchi con compensazione interna/esterna.","Contours: rectangles or circles with inside/outside compensation.")}[Job];
 }else if(page==1){
 if(Tool<0)return;var r=owner.records[Tool];
 details.Text=r[0]+"  /  "+owner.MaterialLabel(MaterialKey(r[1]))+"\nØ "+r[2]+" mm    ·    "+r[3]+" "+L("taglienti","flutes")+"\n\n"+
 L("Per il taglio reale, inserisci RPM, mm/dente, profondità e avanzamento Z secondo utensile e materiale. Non usare dati di esempio per tagliare.","For actual cutting, set RPM, chip load, depth and plunge feed for your tool and material. Do not cut with example values.");
 }else{
 details.Text=example.Checked?
 L("Verrà generato un esempio a Z libera. Usa Play per osservare la sequenza, controlla il riepilogo, poi verifica con un simulatore indipendente. Anche una prova a vuoto richiede controllo di quote, origine e fissaggi.","A clearance-height example will be generated. Use Play to view the sequence, check Summary, then verify in an independent simulator. Even a dry run requires checking clearance, origin and clamps."):
 L("Aprirai il pannello con la lavorazione e l’utensile scelti. Il taglio reale rimane disattivato. Genera un percorso prima di esportare.","The workspace opens with your selected operation and tool. Real cutting stays disabled. Generate a path before exporting.");
 details.Text+="\n\n"+L("Concludere sostituisce l’anteprima corrente; la libreria salvata non cambia.","Finishing replaces the current preview; the saved tool library is unchanged.");
 }
 back.Enabled=page>0;next.Text=page==2?L("Apri Studio","Open Studio"):L("Avanti","Next");
 }
 }

 void Dark(Control c){c.BackColor=ink;c.ForeColor=white;c.Width=272;
 var cb=c as ComboBox;if(cb!=null){cb.FlatStyle=FlatStyle.Flat;cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.DropDownWidth=310;}
 var tb=c as TextBox;if(tb!=null)tb.BorderStyle=BorderStyle.FixedSingle;}
 void SelectBox(ComboBox c,params string[] items){Dark(c);c.Items.AddRange(items);if(items.Length>0)c.SelectedIndex=0;side.Controls.Add(c);}
 void InitTools(){
 var opTitle=Title(L("02   OPERAZIONE","02   OPERATION"));
 SelectBox(operation,L("Incisione lettere","Text engraving"),L("Ricalco immagini","Image tracing"),"PCB · Gerber",L("Fresatura contorni","Contour milling"));operation.Visible=false;SelectBox(cncOperation,L("Incisione lettere","Text engraving"),L("Ricalco immagini","Image tracing"),L("Fresatura contorni","Contour milling"));cncOperation.SelectedIndexChanged+=(o,e)=>{if(!syncingWorkspace&&cncOperation.SelectedIndex>=0)operation.SelectedIndex=cncOperation.SelectedIndex==2?3:cncOperation.SelectedIndex;};
 var toolTitle=Title(L("01   MATERIALE E UTENSILE","01   MATERIAL & TOOL"));SelectBox(materials);SelectBox(tools);
 profileStatus=Title("");profileStatus.Height=38;profileStatus.Font=new Font(Font.FontFamily,9);
 var bar=new FlowLayoutPanel{Height=44,Width=278};
 bar.Controls.Add(Btn(L("Gestisci utensili","Manage tools"),Manage,false));side.Controls.Add(bar);
 side.Controls.SetChildIndex(toolTitle,side.Controls.GetChildIndex(opTitle));side.Controls.SetChildIndex(materials,side.Controls.GetChildIndex(opTitle));side.Controls.SetChildIndex(tools,side.Controls.GetChildIndex(opTitle));side.Controls.SetChildIndex(bar,side.Controls.GetChildIndex(opTitle));
 hint=Title("");hint.Height=40;hint.Font=new Font("Segoe UI",9);
 diam=Field(L("Ø effettivo mm","Effective Ø mm"),1,.05M,25,3);
 rpm=Field("RPM",0,0,100000,0);teeth=Field(L("Taglienti","Flutes"),1,1,20,0);chip=Field(L("mm / dente","mm / tooth"),0,0,2,4);chip.Increment=.0001M;
 foreach(var v in new[]{rpm,teeth,chip})v.ValueChanged+=(o,e)=>UpdateRate();
 records.Add(new[]{"V-bit 30°","PCB","0.2","1","0","0","60","0.1","0.1","0.12","5"});
 records.Add(new[]{L("Cilindrica 1 mm","Flat 1 mm"),"—","1","2","0","0","60","0.1","0.1","0.25","5"});
 records.Add(new[]{L("Monotagliente 3.175","Single flute 3.175"),"—","3.175","1","0","0","60","0.1","0.1","1","5"});
 // Synthetic values for software demonstrations only. No material can be safely
 // characterized by a universal cut recipe: the actual cutter and machine matter.
 var names=new[]{L("Cilindrica 1 mm","Flat 1 mm"),L("Monotagliente 3.175","Single flute 3.175")};
 string[] keys={"Aluminum","Plastic","Softwood","Hardwood","Other"};
 string[][] demo={
 new[]{"9000","0.008","45","0.06","0.03"},new[]{"8500","0.014","50","0.12","0.06"},
 new[]{"11000","0.018","65","0.30","0.15"},new[]{"10000","0.012","55","0.20","0.10"},
 new[]{"0","0","60","0.10","0.10"}};
 for(int m=0;m<keys.Length-1;m++)for(int t=0;t<names.Length;t++){
 var d=demo[m];decimal factor=t==0?1M:1.5M;
 records.Add(new[]{names[t],keys[m],t==0?"1":"3.175",t==0?"2":"1",d[0],
 (decimal.Parse(d[1],ci)*factor).ToString(ci),d[2],d[3],(decimal.Parse(d[4],ci)*factor).ToString(ci),t==0?"0.25":"1","5"});
 }
 builtInCount=records.Count;
 if(!testing){
 string old=Path.Combine(Path.GetDirectoryName(library),"tools-v2.tsv");string source=File.Exists(library)?library:File.Exists(old)?old:Path.Combine(Path.GetDirectoryName(library),"tools-v1.tsv");
 if(File.Exists(source))foreach(string line in File.ReadAllLines(source)){
  var a=line.Split('\t');if(ValidToolRecord(a)&&(!ToolHasGeometry(a)||!records.Any(r=>ToolId(r)==ToolId(a))))records.Add(a);
 }}
 }
 NumericUpDown[] Params(){return new[]{diam,teeth,rpm,chip,plunge,depth,step,spacing,safe};}
 static string MaterialKey(string value){
 string v=value.Trim();switch(v.ToLowerInvariant()){
 case "alluminio":case "aluminium":case "aluminum":return "Aluminum";
 case "plastica":case "plastic":return "Plastic";
 case "legno":case "legno tenero":case "softwood":case "wood":return "Softwood";
 case "legno duro":case "hardwood":return "Hardwood";
 case "pcb":return "PCB";
 case "—":case "":case "altro":case "other":case "altro / generico":case "other / generic":return "Other";
 default:return v;}
 }
 string MaterialLabel(string key){switch(key){
 case "Aluminum":return L("Alluminio","Aluminum");case "Plastic":return L("Plastica","Plastic");
 case "Softwood":return L("Legno tenero","Softwood");case "Hardwood":return L("Legno duro","Hardwood");
 case "Other":return L("Altro / generico","Other / generic");default:return key;}}
 List<string> MaterialList(){return new[]{"Aluminum","Plastic","Softwood","Hardwood","PCB","Other"}.Concat(records.Select(r=>MaterialKey(r[1]))).Distinct().ToList();}
 string ProfileLabel(int i){return (ToolId(records[i])>0?"T"+ToolId(records[i]).ToString("D3")+" · ":"")+records[i][0]+(i<builtInCount?L(" · DEMO"," · DEMO"):L(" · salvato"," · saved"));}
 int SelectedRecord(){return tools.SelectedIndex>=0&&tools.SelectedIndex<toolRows.Count?toolRows[tools.SelectedIndex]:-1;}
 void RebuildTools(int index){
 string key=materialKeys[materials.SelectedIndex];toolRows=Enumerable.Range(0,records.Count).Where(i=>MaterialKey(records[i][1])==key).ToList();
 tools.Items.Clear();foreach(int i in toolRows)tools.Items.Add(ProfileLabel(i));
 if(toolRows.Count>0)tools.SelectedIndex=toolRows.Contains(index)?toolRows.IndexOf(index):0;
 }
 void RefreshTools(int index){
 syncing=true;try{materialKeys=MaterialList();materials.Items.Clear();foreach(var k in materialKeys)materials.Items.Add(MaterialLabel(k));
 materials.SelectedIndex=materialKeys.IndexOf(MaterialKey(records[index][1]));RebuildTools(index);}finally{syncing=false;}
 ApplyTool();
 }
 void SelectRecord(int index){Need(index>=0&&index<records.Count,"Profile");RefreshTools(index);}
 void ChangeMaterial(){
 if(syncing||materials.SelectedIndex<0)return;int prev=SelectedRecord();
 string name=prev>=0?records[prev][0]:"";string key=materialKeys[materials.SelectedIndex];
 var matches=Enumerable.Range(0,records.Count).Where(i=>MaterialKey(records[i][1])==key&&records[i][0]==name).OrderByDescending(i=>i>=builtInCount).ToList();
 syncing=true;try{RebuildTools(matches.Count>0?matches[0]:-1);}finally{syncing=false;}ApplyTool();
 }
 void InvalidateApproval(){
 approved.Checked=false;cut.Checked=false;cut.Enabled=false;
 approved.Enabled=SelectedRecord()>=builtInCount&&ToolRealXY(ToolType(records[SelectedRecord()]));
 }
 void ApplyTool(){if(syncing||SelectedRecord()<0)return;InvalidateApproval();ResetPath();int index=SelectedRecord();var a=records[index];var controls=Params();
 for(int i=0;i<controls.Length;i++){var n=controls[i];decimal v=decimal.Parse(a[i+2],ci);n.Value=Math.Min(n.Maximum,Math.Max(n.Minimum,v));}UpdateRate();
 if(freeVbit!=null){
  freeVbit.Checked=ToolType(a)=="Vbit";
  if(ToolHasGeometry(a)&&freeVbit.Checked){freeTip.Value=ToolNumber(a,14);freeAngle.Value=ToolNumber(a,15);freeBody.Value=ToolNumber(a,13);}else if(index<builtInCount&&freeVbit.Checked){freeTip.Value=.1M;freeAngle.Value=30;freeBody.Value=3.175M;}
 }
 profileStatus.Text=index<builtInCount?L("DEMO · non usare per il taglio","DEMO · not for actual cutting"):!ToolRealXY(ToolType(a))?L("Geometria non supportata per taglio XY reale","Geometry not supported for real XY cutting"):L("Profilo salvato · verifica prima del taglio","Saved profile · verify before cutting");
 }
 void UpdateRate(){if(feed==null)return;decimal rate=decimal.Round(rpm.Value*teeth.Value*chip.Value,0);
 bool ok=rate>=1&&rate<=feed.Maximum;
 feed.Value=ok?rate:300;feed.ReadOnly=true;feed.Increment=0;feed.Controls[0].Enabled=false;
 hint.Text=ok?L("XY calcolato: ","Calculated XY: ")+rate+" mm/min":L("Imposta RPM e mm/dente. XY 300 solo per simulazione.","Set RPM and chip load. XY 300 for preview only.");}
 void StoreRecords(){Directory.CreateDirectory(Path.GetDirectoryName(library));string tmp=library+".tmp";File.WriteAllLines(tmp,records.Skip(builtInCount).Select(a=>string.Join("\t",a)).ToArray());if(File.Exists(library))File.Replace(tmp,library,null);else File.Move(tmp,library);}
 // v3 extends v2 with shank diameter and ball radius; v1/v2 files remain untouched.
 static int ToolId(string[] r){int v;return (r.Length==16||r.Length==18)&&Int32.TryParse(r[11],NumberStyles.None,ci,out v)?v:0;}
 static string ToolType(string[] r){return (r.Length==16||r.Length==18)?r[12]:(r[0].StartsWith("V-bit",StringComparison.OrdinalIgnoreCase)?"Vbit":"Flat");}
 static decimal ToolNumber(string[] r,int n){return decimal.Parse(r[n],ci);}
 static bool ToolHasGeometry(string[] r){return (r.Length==16||r.Length==18)&&ToolId(r)>0;}
 static bool ValidToolRecord(string[] r){
  if(r.Length!=11&&r.Length!=16&&r.Length!=18)return false;
  decimal v;if(String.IsNullOrWhiteSpace(r[0])||String.IsNullOrWhiteSpace(r[1])||!r.Skip(2).Take(9).All(x=>decimal.TryParse(x,NumberStyles.Number,ci,out v)))return false;
  if(r.Length==11)return true;
  if(ToolId(r)<=0||!(r.Length==18?ToolKinds:new[]{"Flat","Vbit","Drill"}).Contains(r[12])||!r.Skip(13).All(x=>decimal.TryParse(x,NumberStyles.Number,ci,out v)))return false;
  decimal body=ToolNumber(r,13),tip=ToolNumber(r,14),angle=ToolNumber(r,15);
  bool baseOk=body>=.05M&&body<=25&&tip>=0&&tip<=Math.Min(10M,body)&&angle>=1&&angle<=179&&ToolNumber(r,2)==body;
  if(!baseOk||r.Length==16)return baseOk;
  decimal shank=ToolNumber(r,16),radius=ToolNumber(r,17);
  return shank>=.05M&&shank<=25&&(r[12]=="Ball"?radius==body/2:radius==0);

 }
 static readonly string[] ToolKinds={"Flat","Vbit","Drill","Ball","Tapered","PCB","Chamfer","Surfacing"};
 static bool ToolRealXY(string kind){return kind=="Flat"||kind=="Vbit";}
 static bool ToolConical(string kind){return kind=="Vbit"||kind=="Tapered"||kind=="PCB"||kind=="Chamfer";}
 static string[] ToolRecord(string name,string material,decimal[] values,int id,string type,decimal body,decimal tip,decimal angle,decimal shank=0,decimal radius=0){
  Need(name.Trim().Length>0&&material.Trim().Length>0&&!name.Any(c=>c=='\t'||c=='\r'||c=='\n')&&!material.Any(c=>c=='\t'||c=='\r'||c=='\n'),"Tool name / material");
  Need(values.Length==9&&id>0&&values[1]>=1&&values[2]>=0&&values[3]>=0&&values[4]>0&&values[5]>0&&values[6]>0&&values[7]>0&&values[8]>0,"Tool machining data");
  values=(decimal[])values.Clone();values[0]=body;
  var r=new[]{name.Trim(),MaterialKey(material)}.Concat(values.Select(n=>n.ToString(ci))).Concat(new[]{id.ToString(ci),type,body.ToString(ci),tip.ToString(ci),angle.ToString(ci)}).ToArray();
  if(shank>0)r=r.Concat(new[]{shank.ToString(ci),radius.ToString(ci)}).ToArray();
  Need(ValidToolRecord(r),"Tool geometry");return r;
 }
 int NextToolId(){return Math.Max(0,records.Select(ToolId).DefaultIfEmpty(0).Max())+1;}
 string ToolTypeLabel(string t){return t=="Vbit"?L("Conica V-bit / incisione","V-bit / engraving"):t=="Drill"?L("Foratura · punta","Drilling · drill bit"):t=="Ball"?L("Rilievi · sferica","Relief · ball nose"):t=="Tapered"?L("Conica","Tapered"):t=="PCB"?L("Incisore PCB","PCB engraver"):t=="Chamfer"?L("Smussi · conica","Chamfer · conical"):t=="Surfacing"?L("Spianatura","Surfacing"):L("Fresatura · cilindrica","Milling · flat end mill");}
 // Draw original line-art cutter silhouettes; dimensions are labels, not metrology.
 static void DrawToolShape(Graphics g,Rectangle bounds,string type,Color color){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  float cx=bounds.Left+bounds.Width/2f,top=bounds.Top+2,bottom=bounds.Bottom-2;
  float half=bounds.Width*.27f,neck=top+(bottom-top)*.34f,tip=bottom-(bottom-top)*.25f;
  using(var pen=new Pen(color,Math.Max(1f,bounds.Width/30f))){
   pen.LineJoin=LineJoin.Round;pen.StartCap=pen.EndCap=LineCap.Round;
   g.DrawRectangle(pen,cx-half,top,2*half,neck-top);
   if(type=="Ball"){g.DrawLine(pen,cx-half,neck,cx-half,bottom-half);g.DrawLine(pen,cx+half,neck,cx+half,bottom-half);g.DrawArc(pen,cx-half,bottom-2*half,2*half,2*half,0,180);}
   else if(ToolConical(type)){
    g.DrawLines(pen,new[]{new PointF(cx-half,neck),new PointF(cx-half,tip),new PointF(cx,bottom),new PointF(cx+half,tip),new PointF(cx+half,neck)});
   }else if(type=="Drill"){
    g.DrawLines(pen,new[]{new PointF(cx-half,neck),new PointF(cx-half,tip),new PointF(cx,bottom),new PointF(cx+half,tip),new PointF(cx+half,neck)});
    g.DrawLine(pen,cx-half,neck+(tip-neck)*.2f,cx+half,neck+(tip-neck)*.7f);
   }else{
    g.DrawRectangle(pen,cx-half,neck,2*half,bottom-neck);
    g.DrawLine(pen,cx-half,neck+(bottom-neck)*.15f,cx+half,bottom-(bottom-neck)*.15f);
    g.DrawLine(pen,cx,neck,cx+half,neck+(bottom-neck)*.35f);
   }
  }
 }
 static ImageList ToolIcons(){
  var icons=new ImageList{ImageSize=new Size(25,27),ColorDepth=ColorDepth.Depth32Bit};var handle=icons.Handle;
  foreach(string type in ToolKinds){
   using(var bmp=new Bitmap(25,27)){using(var g=Graphics.FromImage(bmp))DrawToolShape(g,new Rectangle(2,1,21,25),type,mint);icons.Images.Add(type,bmp);}
  }return icons;
 }
 void Manage(){ManageLibrary(this);}
 void ManageLibrary(IWin32Window owner,Action<int> useSaved=null){
  using(var f=new Form{Text=L("Libreria frese e utensili","Cutter and tool library"),ClientSize=new Size(930,660),MinimumSize=new Size(780,600),StartPosition=FormStartPosition.CenterParent,BackColor=ink,ForeColor=white,Font=Font}){
   var header=new Label{Dock=DockStyle.Top,Height=50,Padding=new Padding(17,10,0,0),ForeColor=mint,Font=new Font(Font.FontFamily,15,FontStyle.Bold),Text=L("Libreria utensili  /  FREE + PRO","Tool library  /  FREE + PRO")};
   var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=56,Padding=new Padding(12,7,0,0),BackColor=navy,WrapContents=false};
   var split=new SplitContainer{Dock=DockStyle.Fill,FixedPanel=FixedPanel.None,BackColor=navy,SplitterWidth=6,Orientation=Orientation.Vertical};
   f.Controls.Add(split);f.Controls.Add(actions);f.Controls.Add(header);split.SplitterDistance=435;
   var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,BackColor=ink,ForeColor=white,BorderStyle=BorderStyle.None};
   var toolIcons=ToolIcons();list.SmallImageList=toolIcons;f.Disposed+=(o,e)=>toolIcons.Dispose();
   list.Columns.Add("ID",75);list.Columns.Add(L("Utensile","Tool"),140);list.Columns.Add(L("Tipo","Type"),98);list.Columns.Add("Ø mm",58);list.Columns.Add(L("Tagl.","Flutes"),64);
   list.Resize+=(o,e)=>{list.Columns[1].Width=Math.Max(85,list.ClientSize.Width-75-98-58-64-20);};
   list.OwnerDraw=true;
   list.DrawColumnHeader+=(o,e)=>{using(var b=new SolidBrush(navy))e.Graphics.FillRectangle(b,e.Bounds);using(var pen=new Pen(Color.FromArgb(37,50,74)))e.Graphics.DrawLine(pen,e.Bounds.Right-1,e.Bounds.Top,e.Bounds.Right-1,e.Bounds.Bottom);TextRenderer.DrawText(e.Graphics,e.Header.Text,Font,new Rectangle(e.Bounds.X+5,e.Bounds.Y,Math.Max(1,e.Bounds.Width-10),e.Bounds.Height),white,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);};
   list.DrawItem+=(o,e)=>e.DrawDefault=true;list.DrawSubItem+=(o,e)=>e.DrawDefault=true;
   var search=new TextBox{Dock=DockStyle.Top,BackColor=navy,ForeColor=white,BorderStyle=BorderStyle.FixedSingle};
   var searchLabel=new Label{Dock=DockStyle.Top,Height=27,Text=L("Cerca per utensile, materiale o tipo","Filter by tool, material or type"),ForeColor=mint};
   split.Panel1.Controls.Add(list);split.Panel1.Controls.Add(search);split.Panel1.Controls.Add(searchLabel);
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,BackColor=navy};split.Panel2.Controls.Add(p);
   var section=new Label{Width=365,Height=30,ForeColor=mint,Font=new Font(Font,FontStyle.Bold),Text=L("IDENTITÀ E GEOMETRIA","IDENTITY AND GEOMETRY")};p.Controls.Add(section);
   var idLabel=new Label{Width=365,Height=27,ForeColor=mint};
   var name=new TextBox{Width=355,MaxLength=50,BackColor=ink,ForeColor=white};var mat=new TextBox{Width=355,MaxLength=48,BackColor=ink,ForeColor=white};
   var type=new NightBox{Width=355,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=ink,ForeColor=white};
   type.Items.AddRange(ToolKinds.Select(t=>(object)ToolTypeLabel(t)).ToArray());type.SelectedIndex=0;
   p.Controls.Add(idLabel);p.Controls.Add(new Label{Width=355,Height=22,Text=L("Nome utensile","Tool name")});p.Controls.Add(name);p.Controls.Add(new Label{Width=355,Height=22,Text=L("Materiale / profilo","Material / profile")});p.Controls.Add(mat);p.Controls.Add(type);
   Func<string,decimal,decimal,decimal,int,NumericUpDown> number=(label,value,min,max,digits)=>{
    var row=new Panel{Width=355,Height=31};var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,DecimalPlaces=digits,Increment=digits==0?1M:.01M,Width=112,Dock=DockStyle.Right,BackColor=ink,ForeColor=white};row.Controls.Add(new Label{Text=label,Width=230,Height=28,TextAlign=ContentAlignment.MiddleLeft});row.Controls.Add(n);p.Controls.Add(row);return n;};
   var body=number(L("Ø corpo tagliente (mm)","Cutting body Ø (mm)"),1,.05M,25,3);
   var shank=number(L("Ø gambo (mm)","Shank Ø (mm)"),3.175M,.05M,25,3);
   var tip=number(L("Ø punta (mm)","Tip Ø (mm)"),.1M,0,10,3);
   var angle=number(L("Angolo incluso (°)","Included angle (°)"),30,1,179,1);
   var diagram=new CanvasView{Width=355,Height=140,BackColor=ink,Margin=new Padding(3,5,3,7)};p.Controls.Add(diagram);
   p.Controls.Add(new Label{Width=355,Height=30,ForeColor=mint,Font=new Font(Font,FontStyle.Bold),Text=L("PARAMETRI DI LAVORAZIONE","MACHINING PARAMETERS")});
   var fields=new[]{body,number(L("Taglienti","Flutes"),1,1,20,0),number("RPM",0,0,100000,0),number(L("mm / dente","Chip load mm"),0,0,2,4),number(L("Affondo Z (mm/min)","Plunge Z (mm/min)"),60,1,2000,0),number(L("Profondità (mm)","Depth (mm)"),.1M,.001M,5,3),number(L("Max per passata (mm)","Max per pass (mm)"),.1M,.01M,5,3),number(L("Passo (mm)","Pitch (mm)"),.25M,.02M,5,3),number(L("Z libera (mm)","Clearance Z (mm)"),5,.5M,100,2)};
   var result=new Label{Width=355,Height=68,ForeColor=mint};p.Controls.Add(result);
   var note=new Label{Width=355,Height=70,Text=L("I profili DEMO sono solo per anteprima. I valori salvati devono provenire dalla fresa reale e dal materiale; il salvataggio non autorizza il taglio.","DEMO profiles are for preview only. Saved values must match the actual cutter and material; saving does not authorize cutting.")};p.Controls.Add(note);
   diagram.Paint+=(o,e)=>{
    var g=e.Graphics;g.Clear(ink);
    string selectedType=ToolKinds[Math.Max(0,type.SelectedIndex)];
    DrawToolShape(g,new Rectangle(12,9,71,115),selectedType,mint);
    using(var brush=new SolidBrush(white))using(var dim=new Pen(Color.FromArgb(132,151,179))){
     g.DrawString(ToolTypeLabel(selectedType),Font,brush,100,10);
     g.DrawLine(dim,36,128,60,128);g.DrawLine(dim,36,123,36,132);g.DrawLine(dim,60,123,60,132);
     g.DrawString("Ø "+body.Value.ToString("0.###")+" mm",Font,brush,100,37);
     g.DrawString(L("Taglienti: ","Flutes: ")+fields[1].Value,Font,brush,100,60);
     g.DrawString(L("Gambo Ø ","Shank Ø ")+shank.Value.ToString("0.###")+" mm",Font,brush,100,79);
     if(ToolConical(selectedType))g.DrawString("Ø "+tip.Value.ToString("0.###")+" mm · "+angle.Value.ToString("0.#")+"°",Font,brush,100,98);
     if(selectedType=="Ball")g.DrawString("R "+(body.Value/2).ToString("0.####")+" mm",Font,brush,100,98);
     g.DrawString(L("Schema non in scala","Schematic, not to scale"),Font,brush,100,112);
    }
   };
   int selected=-1;bool filling=false;
   Action preview=()=>{
    string kind=ToolKinds[Math.Max(0,type.SelectedIndex)];tip.Parent.Visible=angle.Parent.Visible=ToolConical(kind);
    decimal rate=fields[1].Value*fields[2].Value*fields[3].Value;
    string d="Ø "+body.Value.ToString("0.###")+" mm";
    try{if(ToolConical(kind))d+=" · Ø "+FreeCamKernel.Width((double)tip.Value,(double)angle.Value,(double)fields[5].Value,(double)body.Value).ToString("0.###")+" mm @ Z";}
    catch(Exception){d=L("Geometria V-bit da verificare","Check V-bit geometry");}
    result.Text=d+"\nXY "+rate.ToString("0.#")+" mm/min"+(!ToolRealXY(kind)?L(" · geometria solo libreria"," · library geometry only"):"");diagram.Invalidate();};
   foreach(var n in fields.Concat(new[]{tip,angle,shank}))n.ValueChanged+=(o,e)=>preview();type.SelectedIndexChanged+=(o,e)=>preview();
   Action<int,bool> edit=(idx,current)=>{
    filling=true;try{
     selected=idx;var r=records[Math.Max(0,idx)];var t=ToolType(r);
     name.Text=idx<0?L("Nuovo utensile","New tool"):r[0];mat.Text=MaterialLabel(MaterialKey(r[1]));
     type.SelectedIndex=Math.Max(0,Array.IndexOf(ToolKinds,t));
     for(int i=0;i<fields.Length;i++){decimal v=current?Params()[i].Value:ToolNumber(r,i+2);fields[i].Value=Math.Min(fields[i].Maximum,Math.Max(fields[i].Minimum,v));}
     shank.Value=Math.Min(shank.Maximum,Math.Max(shank.Minimum,r.Length==18?ToolNumber(r,16):ToolNumber(r,2)));
     if(ToolHasGeometry(r)){body.Value=ToolNumber(r,13);tip.Value=ToolNumber(r,14);angle.Value=ToolNumber(r,15);}
     else if(type.SelectedIndex==1&&freeTip!=null){body.Value=freeBody.Value;tip.Value=freeTip.Value;angle.Value=freeAngle.Value;}
     idLabel.Text=idx<builtInCount?L("Nuovo / copia DEMO","New / DEMO copy"):(ToolId(r)==0?L("Profilo precedente · assegna ID al salvataggio","Legacy profile · ID assigned on save"):"T"+ToolId(r).ToString("D3"));
    }finally{filling=false;}preview();};
   Action<int> populate=idx=>{
    filling=true;try{list.BeginUpdate();list.Items.Clear();list.Groups.Clear();foreach(var kind in ToolKinds)list.Groups.Add(new ListViewGroup(kind,ToolTypeLabel(kind)));string q=search.Text.Trim();
     for(int i=0;i<records.Count;i++){var r=records[i];string desc=r[0]+" "+MaterialLabel(MaterialKey(r[1]))+" "+ToolTypeLabel(ToolType(r));if(q.Length>0&&desc.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)<0)continue;
      var item=new ListViewItem(i<builtInCount?"DEMO":ToolId(r)==0?"—":"T"+ToolId(r).ToString("D3"));item.Tag=i;item.ToolTipText=r[0]+" · "+MaterialLabel(MaterialKey(r[1]))+" · "+ToolTypeLabel(ToolType(r))+(r.Length==18?" · "+L("Gambo Ø ","Shank Ø ")+r[16]+" mm":"");item.ImageKey=ToolType(r);item.Group=list.Groups[ToolType(r)];item.SubItems.Add(r[0]+" · "+MaterialLabel(MaterialKey(r[1])));item.SubItems.Add(ToolTypeLabel(ToolType(r)));item.SubItems.Add(ToolHasGeometry(r)?r[13]:r[2]);item.SubItems.Add(r[3]);list.Items.Add(item);if(i==idx){item.Selected=true;item.Focused=true;}}
      list.EndUpdate();
    }finally{filling=false;}};
   list.SelectedIndexChanged+=(o,e)=>{if(!filling&&list.SelectedItems.Count==1)edit((int)list.SelectedItems[0].Tag,false);};search.TextChanged+=(o,e)=>populate(selected);
   Func<int> save=()=>{
    int id=selected>=builtInCount&&ToolId(records[selected])>0?ToolId(records[selected]):NextToolId();
    var t=ToolKinds[type.SelectedIndex];
    if(ToolConical(t))FreeCamKernel.Width((double)tip.Value,(double)angle.Value,(double)fields[5].Value,(double)body.Value);
    var r=ToolRecord(name.Text,mat.Text,fields.Select(n=>n.Value).ToArray(),id,t,body.Value,ToolConical(t)?tip.Value:0,ToolConical(t)?angle.Value:90,shank.Value,t=="Ball"?body.Value/2:0);
    int target=selected>=builtInCount?selected:records.Count;var old=target<records.Count?records[target]:null;
    if(old!=null)records[target]=r;else records.Add(r);
    try{StoreRecords();}catch{if(old!=null)records[target]=old;else records.RemoveAt(target);throw;}
    selected=target;RefreshTools(target);search.Clear();populate(target);edit(target,false);return target;};
   actions.Controls.Add(Btn(L("Nuovo","New"),()=>{int i=SelectedRecord();edit(Math.Max(0,i),true);selected=-1;idLabel.Text=L("Nuovo · ID automatico","New · automatic ID");name.Text=L("Nuovo utensile","New tool");},false));
   actions.Controls.Add(Btn(L("Duplica","Duplicate"),()=>{selected=-1;name.Text=name.Text+" "+L("copia","copy");idLabel.Text=L("Nuovo · ID automatico","New · automatic ID");},false));
   actions.Controls.Add(Btn(L("Elimina","Delete"),()=>{if(selected<builtInCount)return;if(MessageBox.Show(name.Text+"?",f.Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;int idx=selected;var old=records[idx];records.RemoveAt(idx);try{StoreRecords();}catch{records.Insert(idx,old);throw;}selected=1;RefreshTools(1);populate(1);edit(1,false);},false));
   actions.Controls.Add(Btn(L("Salva","Save"),()=>save(),true));
   actions.Controls.Add(Btn(L("Salva e usa","Save and use"),()=>{int i=save();if(useSaved!=null)useSaved(i);f.Close();},true));
   actions.Controls.Add(Btn(L("Usa utensile","Use tool"),()=>{if(selected<0||selected>=records.Count)return;int i=selected;if(useSaved!=null){if(i<builtInCount||!ToolHasGeometry(records[i])){MessageBox.Show(L("Salva prima un profilo personale con tipo e diametro.","Save a personal profile with type and diameter first."),f.Text);return;}useSaved(i);}else RefreshTools(i);f.Close();},false));
   actions.Controls.Add(Btn(L("Chiudi","Close"),()=>f.Close(),false));
   int initial=Math.Max(0,SelectedRecord());populate(initial);edit(initial,true);
   Exception uiError=null;
   if(testing)f.Shown+=(o,e)=>f.BeginInvoke((Action)(()=>{try{Need(list.Items.Count==records.Count&&fields.Length==9&&type.Items.Count==ToolKinds.Length,"tool library editor controls");Need(split.Panel1.Width>220&&split.Panel2.Width>285,"tool library editor layout");Need(toolIcons.Images.Count==ToolKinds.Length&&list.Items.Cast<ListViewItem>().All(item=>toolIcons.Images.ContainsKey(item.ImageKey)&&item.SubItems.Count==5),"Tool shape icons and flute column");Need(diagram.Width==355&&diagram.Height==140,"Tool geometry preview size");using(var image=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(image,new Rectangle(Point.Empty,f.Size));image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tool-library-"+(en?"en":"it")+".png"));}}catch(Exception ex){uiError=ex;}finally{f.Close();}}));
   f.ShowDialog(owner);if(uiError!=null)throw uiError;
  }
 }
 List<List<PointF>> svgLogo;
 PrivateFontCollection importedFonts;string importedFontLabel,importedFamily;
 FontFamily SelectedFontFamily(){return importedFonts!=null&&fonts.Text==importedFontLabel?new FontFamily(importedFamily,importedFonts):new FontFamily(fonts.Text);}
 void LoadPersonalFont(){
  string path=Pick("Font (*.ttf;*.otf)|*.ttf;*.otf");if(path!=null)UsePersonalFont(path);
 }
 void UsePersonalFont(string path){var candidate=new PrivateFontCollection();
  try{candidate.AddFontFile(path);var f=candidate.Families.FirstOrDefault(q=>q.IsStyleAvailable(FontStyle.Regular));Need(f!=null,L("Font non supportato oppure senza stile normale.","Font unsupported or has no regular style."));string name=f.Name;
   if(importedFontLabel!=null)fonts.Items.Remove(importedFontLabel);if(importedFonts!=null)importedFonts.Dispose();importedFonts=candidate;candidate=null;importedFamily=name;importedFontLabel="File · "+name;fonts.Items.Add(importedFontLabel);fonts.SelectedItem=importedFontLabel;InvalidateApproval();ResetPath();
  }finally{if(candidate!=null)candidate.Dispose();}
 }
 void LoadLogo(){
  string path=Pick("SVG (*.svg)|*.svg");if(path==null)return;var parsed=SimpleSvg.Svg(File.ReadAllText(path));svgLogo=parsed;previewCamera.Reset();InvalidateApproval();
  var all=parsed.SelectMany(q=>q).ToList();float x=all.Max(q=>q.X)-all.Min(q=>q.X),y=all.Max(q=>q.Y)-all.Min(q=>q.Y);decimal span=(decimal)(x>.001f?x:y);if(span>=width.Minimum&&span<=width.Maximum)width.Value=span;
  Contour();
 }
 static List<List<PointF>> LogoPaths(List<List<PointF>> input,double target,int mode,double diameter){
  Need(input!=null&&input.Count>0&&target>0&&mode>=0&&mode<=2,"SVG logo input");
  var all=input.SelectMany(q=>q).ToList();double x0=all.Min(q=>q.X),y0=all.Min(q=>q.Y),w=all.Max(q=>q.X)-x0,h=all.Max(q=>q.Y)-y0,k=target/(w>.001?w:h);Need(k>0&&!Double.IsInfinity(k)&&!Double.IsNaN(k),"SVG logo size");
  var paths=input.Select(r=>r.Select(q=>new PointF((float)((q.X-x0)*k),(float)((q.Y-y0)*k))).ToList()).ToList();
  if(mode==0)return paths;
  Need(paths.All(q=>q.Count>=4&&q[0]==q.Last()),"SVG_OPEN_CENTERLINE_ONLY");
  var geom=new M.PathGeometry{FillRule=M.FillRule.EvenOdd};foreach(var r in paths){var f=new M.PathFigure{StartPoint=new W.Point(r[0].X,r[0].Y),IsClosed=true,IsFilled=true};foreach(var q in r.Skip(1).Take(r.Count-2))f.Segments.Add(new M.LineSegment(new W.Point(q.X,q.Y),true));geom.Figures.Add(f);}
  var outline=geom.GetOutlinedPathGeometry(.005,M.ToleranceType.Absolute);string topology=FreeCamKernel.Topology(FreeCamKernel.Rings(outline));
  var border=outline.GetWidenedPathGeometry(new M.Pen(M.Brushes.Black,diameter){LineJoin=M.PenLineJoin.Round},.005,M.ToleranceType.Absolute);
  var offsetGeom=M.Geometry.Combine(outline,border,mode==1?M.GeometryCombineMode.Exclude:M.GeometryCombineMode.Union,null,.005,M.ToleranceType.Absolute);
  Need(FreeCamKernel.Topology(FreeCamKernel.Rings(offsetGeom))==topology,"SVG_OFFSET_TOPOLOGY");var result=Rings(offsetGeom);Need(result.Count>0&&result.Count==paths.Count,"SVG_OFFSET_TOPOLOGY");
  return result.OrderByDescending(r=>result.Count(q=>q!=r&&ContainsPoint(q,r[0]))).ToList();
 }
 void Contour(){FreeAutoStart(3);ResetPath();if(shape.SelectedIndex==2){
  if(svgLogo==null){stat.Text=L("Carica un logo SVG. Le tracce aperte usano Centro linea.","Load an SVG logo. Open paths use Centerline.");return;}
  try{var all=svgLogo.SelectMany(r=>r).ToList();double w=all.Max(q=>q.X)-all.Min(q=>q.X),h=all.Max(q=>q.Y)-all.Min(q=>q.Y),k=(double)width.Value/(w>.001?w:h);Generate(LogoPaths(svgLogo,(double)width.Value,offset.SelectedIndex,FreeEffective()),w*k,h*k);}catch(Exception ex){throw new FormatException(ex.Message=="SVG_OPEN_CENTERLINE_ONLY"?L("Tracce aperte: scegli Centro linea. Per interno/esterno usa solo contorni chiusi.","Open paths: choose Centerline. Inside/outside requires closed contours."):ex.Message=="SVG_OFFSET_TOPOLOGY"?L("La compensazione modifica i bordi: riduci il diametro o ingrandisci il logo.","Offset alters the boundaries: reduce cutter diameter or enlarge the logo."):ex.Message);}return;
 }float a=(float)width.Value,b=shape.SelectedIndex==0?(float)high.Value:a;
 float d=(float)FreeEffective()/2*(offset.SelectedIndex==1?-1:offset.SelectedIndex==2?1:0);
 Need(a+2*d>0&&b+2*d>0,L("Fresa troppo grande","Tool too large"));
 var path=new List<PointF>();
 if(shape.SelectedIndex==0)path.AddRange(new[]{new PointF(-d,-d),new PointF(a+d,-d),new PointF(a+d,b+d),new PointF(-d,b+d),new PointF(-d,-d)});
 else{int segments=Math.Max(120,(int)Math.Ceiling(Math.PI*Math.Sqrt((a/2+d)/.01)));for(int i=0;i<segments;i++){double t=i*Math.PI*2/segments;path.Add(new PointF(a/2+(a/2+d)*(float)Math.Cos(t),a/2+(a/2+d)*(float)Math.Sin(t)));}path.Add(path[0]);}
 Generate(new List<List<PointF>>{path},a,b);}


 ComboBox strategy=new NightBox(),loops=new NightBox();
 CheckBox lockAspect;NumericUpDown engravingHeight;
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
 bar.Controls.Add(play);
 footprint.Text=L("Impronta fresa","Tool width");rapids.Text=L("Rapidi","Rapids");rapids.Checked=true;
 foreach(var c in new[]{footprint,rapids}){c.AutoSize=true;c.Margin=new Padding(8,10,6,0);c.CheckedChanged+=(o,e)=>canvas.Invalidate();bar.Controls.Add(c);}
 bar.Controls.Add(Btn(L("Controllo ingombro","Check envelope"),JobCheck,false));
 bar.Controls.Add(Btn(L("Scheda lavoro","Job sheet"),JobSheet,false));
 bar.Controls.Add(Btn(L("Riepilogo","Summary"),()=>{if(pts.Count<2)return;MessageBox.Show(summary+"\n\n"+L("Limiti del centro utensile, inclusi i rapidi. Origine iniziale presunta a zero. La stima XY esclude accelerazioni, rapidi e Z. Verifica quote, fissaggio e origine prima dell’esportazione.","Tool center bounds including rapids. Assumes zero start. XY estimate excludes acceleration, rapids and Z. Check clearance, clamps and origin before export."),Text);},false));
 report.Dock=DockStyle.Bottom;report.Height=44;report.ForeColor=mint;report.TextAlign=ContentAlignment.MiddleLeft;
 mid.Controls.Add(report);mid.Controls.Add(bar);
 }
 static bool InEnvelope(IEnumerable<Pt> path,double[] limits){
 return limits.Length==6&&limits[0]<=limits[1]&&limits[2]<=limits[3]&&limits[4]<=limits[5]&&
 path.All(p=>p.x>=limits[0]&&p.x<=limits[1]&&p.y>=limits[2]&&p.y<=limits[3]&&p.z>=limits[4]&&p.z<=limits[5]);
 }
 void JobCheck(){
 if(pts.Count<2){MessageBox.Show(L("Genera o apri prima un percorso.","Generate or open a path first."),Text);return;}
 using(var f=new Form{Text=L("Controllo ingombro XYZ","XYZ envelope check"),Size=new Size(650,520),StartPosition=FormStartPosition.CenterParent,BackColor=navy,ForeColor=white,Font=Font}){
 var p=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false};f.Controls.Add(p);
 p.Controls.Add(new Label{Width=575,Height=88,Text=L("Inserisci i limiti consentiti in coordinate di lavoro G54 (mm). Non sono i limiti macchina assoluti. Usa i valori misurati per il tuo zero pezzo; nessuna verifica di collisioni o fissaggi.","Enter allowed limits in G54 work coordinates (mm), not absolute machine limits. Use measurements for your work zero; no collision or clamp verification.")});
 var boxes=new TextBox[6];string[] labels={"X min","X max","Y min","Y max","Z min","Z max"};
 for(int i=0;i<6;i++){var line=new FlowLayoutPanel{Width=580,Height=32,WrapContents=false};line.Controls.Add(new Label{Text=labels[i],Width=110,Height=26});boxes[i]=new TextBox{Width=210,BackColor=ink,ForeColor=white};line.Controls.Add(boxes[i]);p.Controls.Add(line);}
 var result=new Label{Width=575,Height=82,ForeColor=mint,Text=L("Non verificato. Inserisci sei limiti misurati.","Not checked. Enter six measured limits.")};var actual=new[]{pts.Min(q=>q.x),pts.Max(q=>q.x),pts.Min(q=>q.y),pts.Max(q=>q.y),pts.Min(q=>q.z),pts.Max(q=>q.z)};p.Controls.Add(new Label{Width=575,Height=32,ForeColor=mint,Text="X "+F(actual[0])+" … "+F(actual[1])+"   Y "+F(actual[2])+" … "+F(actual[3])+"   Z "+F(actual[4])+" … "+F(actual[5])+" mm"});foreach(var box in boxes)box.TextChanged+=(o,e)=>{result.Text=L("Non verificato · premi Verifica.","Not checked · press Check.");result.ForeColor=mint;};p.Controls.Add(Btn(L("Esempio da ingombro","Example from envelope"),()=>{for(int j=0;j<6;j++)boxes[j].Text=F(j%2==0?Math.Floor(actual[j]-1):Math.Ceiling(actual[j]+1));result.Text=L("Solo esempio geometrico: sostituisci con limiti misurati.","Geometry example only: replace with measured limits.");result.ForeColor=Color.Orange;},false));p.Controls.Add(Btn(L("Verifica","Check"),()=>{
 double[] lim;try{lim=boxes.Select(b=>N(b.Text.Trim().Replace(',','.'))).ToArray();}catch{result.Text=L("Inserisci sei numeri validi.","Enter six valid numbers.");result.ForeColor=Color.Orange;return;}
 Need(lim[0]<=lim[1]&&lim[2]<=lim[3]&&lim[4]<=lim[5],L("Il minimo deve essere minore o uguale al massimo.","Minimum must not exceed maximum."));
 bool ok=InEnvelope(pts,lim);result.ForeColor=ok?Color.FromArgb(52,199,123):Color.Orange;
 result.Text=ok?L("Percorso entro i limiti inseriti. Non è un controllo collisioni.","Path inside entered limits. This is not a collision check."):L("ATTENZIONE: il percorso esce dai limiti inseriti.","WARNING: path exceeds the entered limits.");
 result.Text+="\n"+summary;},true));p.Controls.Add(result);f.ShowDialog(this);}
 }
 string JobReport(){
 string baseText="MyMiniCNC Studio "+InstalledVersion.ToString(3)+"\n"+summary+"\n";
 if(output!="")baseText+=L("Lavorazione: ","Operation: ")+operation.Text+"\n"+L("Materiale: ","Material: ")+MaterialLabel(MaterialKey(records[SelectedRecord()][1]))+"\n"+
 L("Utensile: ","Tool: ")+records[SelectedRecord()][0]+"\nØ "+F(FreeDrawWidth())+" mm · "+rpm.Value+" RPM · "+teeth.Value+" Z · "+chip.Value+" mm/Z\n"+
 "XY "+feed.Value+" mm/min · Z "+plunge.Value+" mm/min\n"+
 L("Profondità / passata / Z libera: ","Depth / step / clearance: ")+depth.Value+" / "+step.Value+" / "+safe.Value+" mm\n"+
 (cut.Checked?"CUT":"DRY RUN")+"\n";
 return baseText+L("Verifica indipendente obbligatoria prima di eseguire il file. Nessuna verifica collisioni.","Independently verify before running the file. No collision checks.");
 }
 void JobSheet(){if(pts.Count<2){MessageBox.Show(L("Genera o apri prima un percorso.","Generate or open a path first."),Text);return;}
 using(var d=new SaveFileDialog{Filter=L("Scheda lavoro|*.txt","Job sheet|*.txt"),FileName="MyMiniCNC-job.txt"})if(d.ShowDialog(this)==DialogResult.OK)File.WriteAllText(d.FileName,JobReport(),Encoding.UTF8);}
 void StopPlay(){animate.Stop();if(play!=null)play.Text="▶ Play";}
 void ReportPath(){
 double len=0;int starts=0;bool running=false;
 for(int i=1;i<pts.Count;i++){Pt a=pts[i-1],b=pts[i];if(b.rapid){running=false;continue;}
 double d=Math.Sqrt(Math.Pow(b.x-a.x,2)+Math.Pow(b.y-a.y,2));if(d==0)continue;
 if(!running)starts++;running=true;len+=d;}
 string bounds="X ["+F(x0)+", "+F(x1)+"]    Y ["+F(y0)+", "+F(y1)+"]    Z ["+F(pts.Min(p=>p.z))+", "+F(pts.Max(p=>p.z))+"] mm";
 string metric=starts+L(" percorsi"," paths")+"   ·   "+len.ToString("0.0")+" mm XY";
 if(output!=""&&rpm.Value>0&&chip.Value>0)metric+="   ·   ~"+Math.Ceiling(60*len/(double)feed.Value)+L(" s solo XY"," s XY only");
 if(output!="")metric+="   ·   "+L("Passate previste: ","Planned passes: ")+(FreeMultiOn()?decimal.Ceiling(depth.Value/step.Value):1);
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
 using(var family=SelectedFontFamily())using(var gp=new GraphicsPath(FillMode.Winding)){
 gp.AddString(words.Text,family,(int)FontStyle.Regular,1024,PointF.Empty,StringFormat.GenericTypographic);
 var box=gp.GetBounds();Need(box.Width>0&&box.Height>0,"Font?");
 float k=(float)width.Value/box.Width;float ky=lockAspect==null||lockAspect.Checked?k:(float)engravingHeight.Value/box.Height;
 using(var tr=new Matrix(k,0,0,-ky,-box.Left*k,box.Bottom*ky))gp.Flatten(tr,.008f);
 var geometry=new System.Windows.Media.StreamGeometry{FillRule=System.Windows.Media.FillRule.Nonzero};
 var coords=gp.PathPoints;var types=gp.PathTypes;
 using(var c=geometry.Open()){
 for(int i=0;i<coords.Length;i++){
 var p=new System.Windows.Point(coords[i].X,coords[i].Y);
 if((types[i]&7)==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}}
 var geom=geometry.GetOutlinedPathGeometry(.005,System.Windows.Media.ToleranceType.Absolute);FreeTextCheck(geom);
 var paths=Rings(geom);
 if(strategy.SelectedIndex==1||strategy.SelectedIndex==2){
 var pen=new System.Windows.Media.Pen(System.Windows.Media.Brushes.Black,FreeEffective()){LineJoin=System.Windows.Media.PenLineJoin.Round};
 var border=geom.GetWidenedPathGeometry(pen,.005,System.Windows.Media.ToleranceType.Absolute);
 var changed=System.Windows.Media.Geometry.Combine(geom,border,strategy.SelectedIndex==1?System.Windows.Media.GeometryCombineMode.Exclude:System.Windows.Media.GeometryCombineMode.Union,null,.005,System.Windows.Media.ToleranceType.Absolute);
 var result=Rings(changed);
 Need(result.Count==paths.Count&&result.Count>0&&FreeCamKernel.Topology(FreeCamKernel.Rings(changed))==FreeCamKernel.Topology(FreeCamKernel.Rings(geom)),L("La compensazione cambia sagome o fori. Riduci il diametro effettivo o ingrandisci la scritta.","Offset changes outlines or holes. Try a smaller effective diameter or larger lettering."));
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
 lastLoops=resultPaths.Count;Generate(resultPaths,(double)width.Value,box.Height*ky);}}

 bool en;
 string L(string a,string b){return en?b:a;}
 FlowLayoutPanel side=new FlowLayoutPanel();
 CanvasView canvas=new CanvasView();
 PreviewCamera previewCamera=new PreviewCamera();bool freePreviewXYZ;List<List<Pt>> freePlannedDepths=new List<List<Pt>>();List<List<W.Point>> freeCopperRings=new List<List<W.Point>>(),freeGapRings=new List<List<W.Point>>();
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
 var b=new Button{Text=s,AutoSize=true,Height=36,MinimumSize=new Size(0,36),Padding=new Padding(8,3,8,3),BackColor=bright?mint:Color.FromArgb(37,50,74),ForeColor=bright?ink:white,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>{try{action();}catch(Exception ex){MessageBox.Show(ex.Message,"MyMiniCNC Studio");}};return b;}
 Label Title(string s){var a=new Label{Text=s,Width=270,Height=26,ForeColor=mint,TextAlign=ContentAlignment.MiddleLeft};side.Controls.Add(a);return a;}
 NumericUpDown Field(string s,decimal value,decimal lo,decimal hi,int digits){
 var p=new Panel{Width=273,Height=28,Margin=new Padding(3,1,3,1)};
 var n=new NumericUpDown{Minimum=lo,Maximum=hi,DecimalPlaces=digits,Increment=digits==0?1M:0.01M,Value=value,Width=102,Dock=DockStyle.Right,BackColor=ink,ForeColor=white};
 p.Controls.Add(new Label{Text=s,Width=169,Height=26,TextAlign=ContentAlignment.MiddleLeft});n.Controls[0].Paint+=(o,e)=>{var c=(Control)o;e.Graphics.Clear(navy);int x=c.Width/2;foreach(int k in new[]{-1,1}){int y=c.Height/2+k*c.Height/4;using(var arrow=new SolidBrush(Color.FromArgb(245,172,69)))e.Graphics.FillPolygon(arrow,new[]{new Point(x-3,y-k),new Point(x+3,y-k),new Point(x,y+2*k)});}};p.Controls.Add(n);side.Controls.Add(p);n.ValueChanged+=(o,e)=>ResetPath();return n;}
 CheckBox freeVbit,freeMulti,freeMirror;
 NumericUpDown freeTip,freeAngle,freeBody,freeMargin,freeCopper,freeZTol;
 Label freeDiameter;
 Timer freeRegen=new Timer{Interval=350};
 bool freeGenerating;
 int freeAutoKind=-1;
 string freeAutoData;
 List<List<PointF>> freeExternalPaths;
 bool FreeVOn(){return freeVbit!=null&&freeVbit.Checked;}
 bool FreeMultiOn(){return freeMulti==null||freeMulti.Checked;}
 decimal FreeZTol(){return freeZTol==null?0:freeZTol.Value;}
 decimal FreeCopper(){return freeCopper==null?.035M:freeCopper.Value;}
 double FreeMargin(){return freeMargin==null?5:(double)freeMargin.Value;}
 double FreeEffective(){
  if(!FreeVOn())return (double)diam.Value;
  return FreeCamKernel.Width((double)freeTip.Value,(double)freeAngle.Value,(double)(depth.Value+(operation.SelectedIndex==2?FreeZTol():0)),(double)freeBody.Value);
 }
 double FreeDrawWidth(){try{return FreeEffective();}catch{return (double)diam.Value;}}
 void FreeTextCheck(M.Geometry geometry){
  if(!FreeVOn())return;
  double d=FreeEffective();string before=FreeCamKernel.Topology(FreeCamKernel.Rings(geometry));
  var expanded=FreeCamKernel.Expand(geometry,d/2+FreeCamKernel.Guard);
  Need(FreeCamKernel.Topology(FreeCamKernel.Rings(expanded))==before,L("Fresa troppo larga alla profondità scelta: dettagli della scritta si uniscono o scompaiono.","Cutter too wide at this depth: lettering details merge or disappear."));
  var pen=new M.Pen(M.Brushes.Black,d+2*FreeCamKernel.Guard){LineJoin=M.PenLineJoin.Round};
  var contracted=M.Geometry.Combine(geometry,geometry.GetWidenedPathGeometry(pen,FreeCamKernel.Tol,M.ToleranceType.Absolute),M.GeometryCombineMode.Exclude,null,FreeCamKernel.Tol,M.ToleranceType.Absolute);
  Need(FreeCamKernel.Topology(FreeCamKernel.Rings(contracted))==before,L("Riduci il diametro effettivo o ingrandisci la scritta.","Reduce effective diameter or enlarge lettering."));
 }
 void FreeAutoStart(int kind,string data=null){freeAutoKind=kind;freeExternalPaths=null;if(data!=null)freeAutoData=data;}
 void FreeAutoExternal(List<List<PointF>> paths,double w=-1,double h=-1){FreeAutoStop();freeAutoKind=4;externalOriginWidth=w;externalOriginHeight=h;freeExternalPaths=paths.Select(v=>new List<PointF>(v)).ToList();}
 bool FreeAutoMatches(){return operation.SelectedIndex==freeAutoKind||(freeAutoKind==4&&operation.SelectedIndex==3);}
 void FreePreviewNow(bool explicitClick){
  freeRegen.Stop();
  if(!FreeAutoMatches()){
   if(!explicitClick||output!=""){canvas.Invalidate();return;}
   if(operation.SelectedIndex==0)FreeAutoStart(0);
   else if(operation.SelectedIndex==3)FreeAutoStart(3);
   else{if(operation.SelectedIndex==1)ImagePath();else Gerber();return;}
  }
  freeGenerating=true;
  try{
   if(freeAutoKind==0)TextPath();
   else if(freeAutoKind==1&&imageSource!=null){ResetPath();RebuildImage();}
   else if(freeAutoKind==2&&freeAutoData!=null)Board(freeAutoData);
   else if(freeAutoKind==3)Contour();
   else if(freeAutoKind==4&&freeExternalPaths!=null){cut.Checked=false;approved.Checked=false;ResetPath();Generate(freeExternalPaths,externalOriginWidth,externalOriginHeight);}
  }catch(Exception ex){ResetPath();stat.Text=L("Percorso bloccato: ","Path blocked: ")+ex.Message;}
  finally{freeGenerating=false;freeRegen.Stop();}
 }
 void FreeAutoStop(){freeHolding=new Holding2D();freeHoldingHit=freeHoldingFrame=false;ClearImage();previewCamera.Reset();freeAutoKind=-1;freeAutoData=null;freeExternalPaths=null;freeRegen.Stop();}
 void FreeSchedule(){if(freeGenerating||testing||!IsHandleCreated||freeAutoKind<0||!FreeAutoMatches())return;freeRegen.Stop();freeRegen.Start();}
 void FreeGeometryUI(){
  Title(L("04   GEOMETRIA FRESA / PCB","04   CUTTER GEOMETRY / PCB"));
  freeVbit=new CheckBox{Text=L("Fresa conica V-bit","Conical V-bit"),AutoSize=true,ForeColor=mint};side.Controls.Add(freeVbit);
  freeTip=Field(L("Ø punta mm","Tip Ø mm"),.1M,0,10,3);freeAngle=Field(L("Angolo incluso °","Included angle °"),30,1,179,1);freeBody=Field(L("Ø corpo tagliente mm","Cutting body Ø mm"),3.175M,.05M,25,3);
  freeCopper=Field(L("Spessore rame mm","Copper thickness mm"),.035M,.005M,.5M,3);freeZTol=Field(L("Tolleranza planarità Z","Z flatness tolerance"),.01M,0,.5M,3);freeMargin=Field(L("Margine percorso PCB","PCB path margin"),5,.5M,100,2);
  freeMirror=new CheckBox{Text=L("Specchia X (verifica lato rame)","Mirror X (verify copper side)"),AutoSize=true,ForeColor=white};side.Controls.Add(freeMirror);freeDiameter=Title("");freeDiameter.Height=46;freeMulti=new CheckBox{Text=L("Profondità multiple","Multiple depths"),AutoSize=true,Checked=true};side.Controls.Add(freeMulti);
  Action display=()=>{bool show=freeVbit.Checked;freeTip.Parent.Visible=freeAngle.Parent.Visible=freeBody.Parent.Visible=show;freeMirror.Visible=freeCopper.Parent.Visible=freeZTol.Parent.Visible=freeMargin.Parent.Visible=operation.SelectedIndex==2;try{freeDiameter.Text=L("Ø effettivo massimo: ","Maximum effective Ø: ")+F(FreeEffective())+" mm";freeDiameter.ForeColor=mint;}catch(Exception ex){freeDiameter.Text=ex.Message;freeDiameter.ForeColor=Color.Orange;}};
  Action changed=()=>{InvalidateApproval();ResetPath();display();};freeVbit.CheckedChanged+=(o,e)=>changed();freeMulti.CheckedChanged+=(o,e)=>changed();freeMirror.CheckedChanged+=(o,e)=>changed();
  foreach(var n in new[]{freeTip,freeAngle,freeBody,freeCopper,freeZTol,freeMargin})n.ValueChanged+=(o,e)=>changed();
  depth.ValueChanged+=(o,e)=>display();diam.ValueChanged+=(o,e)=>display();operation.SelectedIndexChanged+=(o,e)=>display();
  freeRegen.Tick+=(o,e)=>FreePreviewNow(false);
  FormClosed+=(o,e)=>freeRegen.Dispose();display();
 }
 void ResetPath(){freePlannedDepths.Clear();freeCopperRings.Clear();freeGapRings.Clear();StopPlay();FreeSchedule();report.Text="";output="";pts.Clear();save.Enabled=false;stat.Text=L("Genera o apri un percorso","Generate or open a path");seek.Maximum=0;canvas.Invalidate();}
 // Update notifications only: no updater, download, install, restart or telemetry.
 static readonly Version InstalledVersion=new Version(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
 static bool IsProEdition{get{return Application.ProductName.EndsWith(" PRO",StringComparison.Ordinal);}}
 static string EditionKey{get{return IsProEdition?"PRO":"FREE";}}
 string UpdatePreference{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),IsProEdition?"MyMiniCNC-Pro":"MyMiniCNC","update-check-v1.txt");}}
 static bool AutoCheckEnabled(string path){try{return !File.Exists(path)||File.ReadAllText(path).Trim()!="off";}catch{return true;}}
 static void SaveAutoCheck(string path,bool enabled){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,enabled?"on":"off");}
 static Version ParseUpdateManifest(string text,string edition){
  if(text==null||text.Length>2048||!(edition=="FREE"||edition=="PRO"))throw new FormatException("Invalid update manifest");
  var lines=text.Replace("\r","").Trim().Split('\n');
  if(lines.Length!=3||lines[0]!="MYMINICNC-STUDIO-VERSIONS-1")throw new FormatException("Invalid update manifest");
  var versions=new Dictionary<string,Version>(StringComparer.Ordinal);
  foreach(var line in lines.Skip(1)){
   var m=Regex.Match(line,@"\A(FREE|PRO)=([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3})\z");
   Version v;if(!m.Success||!Version.TryParse(m.Groups[2].Value,out v)||versions.ContainsKey(m.Groups[1].Value))throw new FormatException("Invalid update manifest");
   versions.Add(m.Groups[1].Value,v);
  }
  if(versions.Count!=2)throw new FormatException("Invalid update manifest");
  return versions[edition];
 }
 static string FetchUpdateText(string path,int limit){
  // Both files contain text only, from fixed HTTPS paths. No remote URLs are trusted.
  System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
  var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://myminicnc.it/"+path);
  request.Method="GET";request.AllowAutoRedirect=false;request.Timeout=5000;request.ReadWriteTimeout=5000;
  request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
  request.UserAgent="MyMiniCNC-Studio-Updates";request.Accept="text/plain";
  using(var response=(System.Net.HttpWebResponse)request.GetResponse()){
   if(response.StatusCode!=System.Net.HttpStatusCode.OK||response.ContentLength>limit)throw new IOException("Update information unavailable");
   using(var stream=response.GetResponseStream())using(var bytes=new MemoryStream()){
    byte[] buffer=new byte[512];int read;
    while((read=stream.Read(buffer,0,buffer.Length))>0){if(bytes.Length+read>limit)throw new IOException("Update information too large");bytes.Write(buffer,0,read);}
    return new UTF8Encoding(false,true).GetString(bytes.ToArray());
   }
  }
 }
 static string ParseUpdateNotes(string text,string edition,Version latest,bool english){
  if(text==null||text.Length>4096||!(edition=="FREE"||edition=="PRO"))throw new FormatException("Invalid update notes");
  var lines=text.Replace("\r","").Trim().Split('\n');
  if(lines.Length!=7||lines[0]!="MYMINICNC-STUDIO-NOTES-1")throw new FormatException("Invalid update notes");
  var entries=new Dictionary<string,string>(StringComparer.Ordinal);
  foreach(var line in lines.Skip(1)){
   int pos=line.IndexOf('=');if(pos<1)throw new FormatException("Invalid update notes");
   string k=line.Substring(0,pos),v=line.Substring(pos+1);
   if(!Regex.IsMatch(k,@"\A(FREE|PRO)(_(IT|EN))?\z")||v.Length==0||v.Length>320||v.Any(c=>Char.IsControl(c))||entries.ContainsKey(k))throw new FormatException("Invalid update notes");
   entries.Add(k,v);
  }
  if(entries[edition]!=latest.ToString(3))throw new FormatException("Notes do not match version");
  return entries[edition+(english?"_EN":"_IT")].Replace(" | ","\n• ");
 }
 string SkipPreference{get{return Path.Combine(Path.GetDirectoryName(UpdatePreference),"skip-version-v1.txt");}}
 static bool SkippedVersion(string path,Version v){try{return v!=null&&File.Exists(path)&&File.ReadAllText(path).Trim()==v.ToString(3);}catch{return false;}}
 static void SaveSkippedVersion(string path,Version v){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,v.ToString(3));}
 FlowLayoutPanel headerCommands;
 NightScrollBar sideScroll;
 Button versionButton,updateCheck,updateDownload,updateDismiss;
 Label updateStatus,updateNotes;
 Panel updateBanner;
 Version offeredVersion;
 bool updateBusy;
 string OfficialUpdatePage{get{return "https://myminicnc.it/"+(IsProEdition?"studio-pro":"studio-guide")+(en?"-en":"")+".php";}}
 void ShowUpdateOptions(){
  using(var form=new Form{Text=L("Versione e aggiornamenti","Version and updates"),StartPosition=FormStartPosition.CenterParent,Size=new Size(490,240),MinimumSize=new Size(455,220),BackColor=navy,ForeColor=white,Font=Font,MinimizeBox=false,MaximizeBox=false}){
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};form.Controls.Add(p);
   p.Controls.Add(new Label{Width=420,Height=32,ForeColor=mint,Text=L("Versione installata: ","Installed version: ")+InstalledVersion.ToString(3)+" · "+EditionKey});
   var pref=new CheckBox{AutoSize=true,Text=L("Verifica la disponibilità all’avvio","Check for new versions at startup"),Checked=AutoCheckEnabled(UpdatePreference)};
   p.Controls.Add(pref);p.Controls.Add(new Label{Width=425,Height=52,Text=L("La verifica legge solo il numero di versione e le novità dal sito ufficiale. Nessuna installazione automatica.","The check only reads version information and release notes from the official website. Nothing is installed automatically.")});
   p.Controls.Add(Btn(L("Salva e chiudi","Save and close"),()=>{SaveAutoCheck(UpdatePreference,pref.Checked);form.Close();},true));
   form.ShowDialog(this);
  }
 }
 void SetUpdateStatus(Version latest,string notes,bool manual,bool failed){
  bool newer=latest!=null&&latest.CompareTo(InstalledVersion)>0&&(manual||!SkippedVersion(SkipPreference,latest));
  offeredVersion=newer?latest:null;
  updateStatus.Text=newer?L("Nuova versione disponibile: ","New version available: ")+latest.ToString(3):"";
  updateNotes.Text=newer?(String.IsNullOrWhiteSpace(notes)?L("Consulta le novità nella pagina di download ufficiale.","See what is new on the official download page."):"• "+notes):"";
  updateBanner.Visible=newer;
  updateStatus.AccessibleName=updateStatus.Text;
  if(manual&&!newer&&!testing)MessageBox.Show(failed?L("Impossibile verificare gli aggiornamenti. Puoi continuare a lavorare offline.","Could not check for updates. You can continue working offline."):L("Hai già la versione più recente.","You already have the latest version."),L("Aggiornamenti","Updates"),MessageBoxButtons.OK,MessageBoxIcon.Information);
 }
 void CheckUpdates(bool manual){
  if(updateBusy||testing)return;
  updateBusy=true;updateCheck.Enabled=false;updateCheck.Text="…";
  bool english=en;
  System.Threading.ThreadPool.QueueUserWorkItem(_=>{
   Version latest=null;string notes=null;try{
    latest=ParseUpdateManifest(FetchUpdateText("studio-versions.txt",2048),EditionKey);
    if(latest.CompareTo(InstalledVersion)>0&&(manual||!SkippedVersion(SkipPreference,latest))){
     try{notes=ParseUpdateNotes(FetchUpdateText("studio-update-notes.txt",4096),EditionKey,latest,english);}catch{}
    }
   }catch{}
   try{if(IsDisposed||Disposing||!IsHandleCreated)return;
    BeginInvoke((Action)(()=>{updateBusy=false;updateCheck.Text="↻";updateCheck.Enabled=true;SetUpdateStatus(latest,notes,manual,latest==null);}));
   }catch(InvalidOperationException){}
  });
 }
 FlowLayoutPanel CreateUpdateControls(){
  var bar=new FlowLayoutPanel{Dock=DockStyle.Right,Width=191,BackColor=navy,Padding=new Padding(6,8,2,0),WrapContents=false,AutoScroll=false};
  var v=Btn("v"+InstalledVersion.ToString(3)+" · "+EditionKey,ShowUpdateOptions,false);versionButton=v;v.AutoSize=false;v.Size=new Size(126,36);v.Margin=new Padding(3);v.AccessibleName=L("Versione e preferenze aggiornamenti","Version and update preferences");
  updateCheck=Btn("↻",()=>CheckUpdates(true),false);updateCheck.AccessibleName=L("Verifica aggiornamenti","Check for updates");updateCheck.Font=new Font(Font.FontFamily,15,FontStyle.Bold);updateCheck.AutoSize=false;updateCheck.Padding=new Padding(0);updateCheck.Size=new Size(42,36);updateCheck.Margin=new Padding(3);
  var tooltip=new ToolTip();tooltip.SetToolTip(updateCheck,L("Verifica aggiornamenti","Check for updates"));tooltip.SetToolTip(v,L("Versione e preferenze","Version and preferences"));bar.Disposed+=(o,e)=>tooltip.Dispose();
  bar.Controls.Add(v);bar.Controls.Add(updateCheck);return bar;
 }
 Panel CreateUpdateBanner(){
  updateBanner=new Panel{Dock=DockStyle.Top,Height=120,BackColor=Color.FromArgb(43,41,43),Padding=new Padding(15,9,10,9),Visible=false};
  var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),Padding=new Padding(0)};
  layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,205));
  var left=new Panel{Dock=DockStyle.Fill,Padding=new Padding(0,0,8,0)};
  updateStatus=new Label{Dock=DockStyle.Top,Height=31,ForeColor=mint,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font.FontFamily,12,FontStyle.Bold)};
  updateNotes=new Label{Dock=DockStyle.Fill,ForeColor=white,AutoEllipsis=true,TextAlign=ContentAlignment.TopLeft,Padding=new Padding(0,3,0,0)};
  left.Controls.Add(updateNotes);left.Controls.Add(updateStatus);
  var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(0),Margin=new Padding(3),AutoScroll=false};
  updateDownload=Btn(L("Scarica aggiornamento","Download update"),()=>Process.Start(OfficialUpdatePage),true);updateDownload.AutoSize=false;updateDownload.Width=191;
  updateDismiss=Btn(L("Salta questa versione","Skip this version"),()=>{if(offeredVersion!=null)SaveSkippedVersion(SkipPreference,offeredVersion);updateBanner.Visible=false;},false);updateDismiss.AutoSize=false;updateDismiss.Width=191;
  actions.Controls.Add(updateDownload);actions.Controls.Add(updateDismiss);
  layout.Controls.Add(left,0,0);layout.Controls.Add(actions,1,0);updateBanner.Controls.Add(layout);
  return updateBanner;
 }
 static void UpdateTests(Studio app){
  const string manifest="MYMINICNC-STUDIO-VERSIONS-1\nFREE=0.5.10\nPRO=0.1.1\n";
  const string notes="MYMINICNC-STUDIO-NOTES-1\nFREE=0.5.10\nFREE_IT=Novità | Migliorie\nFREE_EN=New | Improvements\nPRO=0.1.1\nPRO_IT=Licenza\nPRO_EN=License\n";
  Need(ParseUpdateManifest(manifest,"FREE").CompareTo(new Version("0.5.9"))>0,"numeric version compare");
  Need(ParseUpdateManifest(manifest,"PRO").ToString(3)=="0.1.1","edition separation");
  Need(ParseUpdateNotes(notes,"FREE",new Version("0.5.10"),false).Contains("Migliorie"),"localized change notes");
  Need(ParseUpdateNotes(notes,"PRO",new Version("0.1.1"),true)=="License","PRO change notes");
  bool refused=false;try{ParseUpdateNotes(notes,"PRO",new Version("0.1.2"),true);}catch(FormatException){refused=true;}Need(refused,"mismatched notes refused");
  refused=false;try{ParseUpdateManifest(manifest.Replace("PRO=0.1.1","PRO=https://example.com"),"PRO");}catch(FormatException){refused=true;}Need(refused,"invalid manifest refused");
  refused=false;try{ParseUpdateManifest(manifest.Replace("PRO=","FREE="),"FREE");}catch(FormatException){refused=true;}Need(refused,"duplicate manifest refused");
  var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"updates.txt");Need(AutoCheckEnabled(path),"default startup check");SaveAutoCheck(path,false);Need(!AutoCheckEnabled(path),"opt-out persists");File.Delete(path);
  var next=new Version(InstalledVersion.Major,InstalledVersion.Minor,InstalledVersion.Build+1);
  SaveSkippedVersion(path,next);Need(SkippedVersion(path,next)&&!SkippedVersion(path,new Version(next.Major,next.Minor,next.Build+1)),"skip specific version only");File.Delete(path);Directory.Delete(Path.GetDirectoryName(path));
  app.SetUpdateStatus(next,"Sample changelog",true,false);Need(app.updateStatus.Text.Contains(next.ToString(3))&&app.updateNotes.Text.Contains("Sample changelog"),"new version + changelog banner");
  app.SetUpdateStatus(null,null,false,true);Need(app.updateStatus.Text=="","offline startup silent");
 }
 public Studio(bool english){
 en=english;Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);Text="MyMiniCNC Studio FREE   /   0.5.18   •   Windows";Font=new Font("Segoe UI",10);MinimumSize=new Size(880,600);Size=new Size(1200,820);StartPosition=FormStartPosition.CenterScreen;BackColor=ink;ForeColor=white;
 var top=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=navy,Padding=new Padding(9,3,0,0),AutoScroll=false,WrapContents=true};headerCommands=top;workspaceButton=Btn(L("Area CNC","CNC workspace"),()=>OpenWorkspaceArea(PcbWorkspace?0:1),true);
 var brand=new Label{Text="MyMiniCNC Studio FREE",Font=new Font("Segoe UI",12,FontStyle.Bold),ForeColor=mint,Width=272,Dock=DockStyle.Left,Padding=new Padding(12,0,0,0),TextAlign=ContentAlignment.MiddleLeft};
 top.Controls.Add(Btn(L("Apri G-code","Open G-code"),OpenCode,false));top.Controls.Add(Btn(L("Calcolatore","Calculator"),Calc,false));top.Controls.Add(Btn(L("Aiuto e progetto","Help & project"),HelpDesk,false));
 top.Controls.Add(Btn(L("Primi passi","Getting started"),ShowWizard,false));
 if(!IsProEdition)top.Controls.Add(Btn(L("Scopri PRO","Explore PRO"),()=>Process.Start("https://myminicnc.it/studio-pro"+(en?"-en":"")+".php"),false));
 top.Controls.Add(Btn(en?"IT":"EN",()=>{if(MessageBox.Show(L("Riavviare in inglese? Salva prima i percorsi.","Restart in Italian? Save your paths first."),Text,MessageBoxButtons.YesNo)==DialogResult.Yes){SaveLanguage(!en);Process.Start(Application.ExecutablePath,en?"it":"en");Close();}},false));
 var previewMain=Btn(L("Anteprima percorso","Preview toolpath"),()=>FreePreviewNow(true),false);
 save=Btn(L("Genera file…","Generate file…"),Export,true);
 var sideHost=new Panel{Dock=DockStyle.Left,Width=318,BackColor=navy};
 var sideViewport=new Panel{Dock=DockStyle.Fill,BackColor=navy};
 side.Dock=DockStyle.None;side.Location=Point.Empty;side.Padding=new Padding(12,5,0,12);side.BackColor=navy;side.FlowDirection=FlowDirection.TopDown;side.WrapContents=false;side.AutoScroll=true;
 sideScroll=new NightScrollBar(side,L("Scorri parametri lavorazione","Scroll machining settings"));
 sideViewport.Controls.Add(side);sideHost.Controls.Add(sideViewport);sideHost.Controls.Add(sideScroll);
 Action fitSide=()=>{side.Size=new Size(sideViewport.ClientSize.Width+SystemInformation.VerticalScrollBarWidth,sideViewport.ClientSize.Height);};sideViewport.SizeChanged+=(o,e)=>fitSide();fitSide();
 InitTools();Dark(words);Dark(fonts);words.Width=272;words.Text="MyMiniCNC";words.MaxLength=50;side.Controls.Add(words);
 fonts.Width=272;fonts.DropDownStyle=ComboBoxStyle.DropDownList;foreach(var f in FontFamily.Families)if(f.IsStyleAvailable(FontStyle.Regular))fonts.Items.Add(f.Name);fonts.SelectedItem="Arial";if(fonts.SelectedIndex<0)fonts.SelectedIndex=0;side.Controls.Add(fonts);var customFont=Btn(L("Carica font TTF / OTF…","Load TTF / OTF font…"),LoadPersonalFont,false);customFont.Width=272;side.Controls.Add(customFont);FormClosed+=(o,e)=>{if(importedFonts!=null){importedFonts.Dispose();importedFonts=null;}};
 width=Field(L("Larghezza mm","Width mm"),80,1,1000,1);
 lockAspect=new CheckBox{Text=L("Mantieni proporzioni","Keep aspect ratio"),AutoSize=true,Checked=true,ForeColor=white};side.Controls.Add(lockAspect);
 engravingHeight=Field(L("Altezza testo/immagine mm","Text/image height mm"),40,1,1000,1);
 lockAspect.CheckedChanged+=(o,e)=>{engravingHeight.Parent.Visible=!lockAspect.Checked&&(operation.SelectedIndex==0||operation.SelectedIndex==1);InvalidateApproval();ResetPath();};engravingHeight.ValueChanged+=(o,e)=>{InvalidateApproval();ResetPath();};
 spacing=Field(L("Passo righe mm","Line pitch mm"),0.25M,0.02M,5,2);threshold=Field(L("Soglia","Threshold"),150,1,254,0);SetupImageTrace();
 
 SelectBox(shape,L("Rettangolo","Rectangle"),L("Cerchio · larghezza = Ø","Circle · width = Ø"),L("Logo SVG / tracce","SVG logo / paths"));SelectBox(offset,L("Centro linea","Centerline"),L("Interno","Inside"),L("Esterno","Outside"));high=Field(L("Altezza mm","Height mm"),40,1,1000,1);
 var pcb=new FlowLayoutPanel{Width=280,Height=46};pcb.Controls.Add(Btn("Gerber…",Gerber,false));pcb.Controls.Add(Btn(L("Esempio","Example"),()=>{ResetPath();Board(Example);},false));side.Controls.Add(pcb);
 Title(L("03   LAVORAZIONE","03   MACHINING"));var stockButton=Btn(L("Grezzo e fissaggi…","Stock and holding…"),()=>{var next=EditHolding2D(this,freeHolding);if(next==freeHolding)return;freeHolding=next;InvalidateApproval();ResetPath();FreePreviewNow(true);},false);stockButton.Width=272;side.Controls.Add(stockButton);side.Controls.Add(new Label{Width=272,Height=24,Text=L("Zero pezzo G54 · Z0 in superficie","G54 work zero · Z0 on top"),ForeColor=mint});SelectBox(workOrigin,OriginFrame.Names(en));workOrigin.Width=272;workOrigin.SelectedIndexChanged+=(o,e)=>{InvalidateApproval();ResetPath();};step=Field(L("Max per passata","Max per pass"),.1M,.01M,5,2);safe=Field(L("Z libera mm","Clearance mm"),5,5M,100,2);depth=Field(L("Profondità mm","Depth mm"),0.1M,0.001M,5,3);feed=Field("XY mm/min",300,1,10000,0);plunge=Field("Z mm/min",60,1,2000,0);
 approved.Text=L("Dati utensile/macchina verificati","Tool/machine data verified");approved.AutoSize=true;approved.ForeColor=mint;side.Controls.Add(approved);
 approved.CheckedChanged+=(o,e)=>{cut.Enabled=approved.Checked&&SelectedRecord()>=builtInCount;if(!cut.Enabled)cut.Checked=false;ResetPath();};
 cut.Text=L("Abilita taglio reale","Enable real cutting");cut.AutoSize=true;cut.ForeColor=Color.Orange;side.Controls.Add(cut);
 side.Controls.Add(new Label{Width=270,Height=90,Text=L("Predefinito: prova a vuoto a Z libera. Valori di esempio. Taglio reale: M3, attesa 10 s, risalita e M5, senza ritorno XY. Anteprima aggiornata dopo le modifiche.","Default: dry run at clearance. Sample values. Real cut: M3, 10 s dwell, retract and M5, no XY return. Preview updates after changes.")});
 cut.CheckedChanged+=(o,e)=>ResetPath();
 foreach(var n in Params())n.ValueChanged+=(o,e)=>InvalidateApproval();words.TextChanged+=(o,e)=>ResetPath();fonts.SelectedIndexChanged+=(o,e)=>ResetPath();
 var mid=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16)};
 stat.Dock=DockStyle.Bottom;stat.Height=58;stat.TextAlign=ContentAlignment.MiddleLeft;seek.Dock=DockStyle.Bottom;seek.TickStyle=TickStyle.None;seek.ValueChanged+=(o,e)=>canvas.Invalidate();
 var cap=new Label{Dock=DockStyle.Top,Height=38,Text=L("VISTA XY    /    Verde  ·  percorso      Blu-grigio  ·  rapido      Bianco  ·  posizione","XY VIEW    /    Green  ·  toolpath      Blue-gray  ·  rapid      White  ·  position"),ForeColor=mint};
 canvas.Dock=DockStyle.Fill;previewCamera.Attach(canvas,()=>freePreviewXYZ);canvas.Paint+=(o,e)=>Draw(e.Graphics);mid.Controls.Add(canvas);mid.Controls.Add(cap);mid.Controls.Add(seek);mid.Controls.Add(stat);
 var viewActions=new FlowLayoutPanel{Dock=DockStyle.Top,Height=49,WrapContents=false,Padding=new Padding(0,3,0,0),BackColor=navy};viewActions.Controls.Add(previewMain);viewActions.Controls.Add(save);
 foreach(var pair in new[]{new KeyValuePair<string,Action>("+",()=>{previewCamera.ZoomAt(1.25,new PointF(canvas.Width/2f,canvas.Height/2f),canvas.ClientSize);canvas.Invalidate();}),new KeyValuePair<string,Action>("−",()=>{previewCamera.ZoomAt(.8,new PointF(canvas.Width/2f,canvas.Height/2f),canvas.ClientSize);canvas.Invalidate();}),new KeyValuePair<string,Action>(L("Adatta","Fit"),()=>{previewCamera.Reset();canvas.Invalidate();})}){
  var zoomBtn=Btn(pair.Key,pair.Value,false);zoomBtn.AutoSize=false;zoomBtn.Width=pair.Key.Length==1?34:66;zoomBtn.Padding=new Padding(0);viewActions.Controls.Add(zoomBtn);
 }
 var xyzToggle=Btn("XYZ",()=>{freePreviewXYZ=!freePreviewXYZ;previewCamera.Reset();canvas.Invalidate();cap.Text=freePreviewXYZ?L("VISTA XYZ · rotazione sinistra · spostamento destra","XYZ VIEW · left drag rotates · right drag pans"):L("VISTA XY · rotella zoom · trascina per spostare","XY VIEW · wheel zoom · drag to pan");},false);xyzToggle.AutoSize=false;xyzToggle.Width=52;xyzToggle.Padding=new Padding(0);viewActions.Controls.Add(xyzToggle);
 mid.Controls.Add(viewActions);
 
 var go=Btn("",()=>{if(operation.SelectedIndex==0)TextPath();else if(operation.SelectedIndex==1)ImagePath();else if(shape.SelectedIndex==2)LoadLogo();else Contour();},true);
 side.Controls.Add(go);side.Controls.SetChildIndex(go,side.Controls.GetChildIndex(cncOperation)+1);side.Controls.SetChildIndex(pcb,side.Controls.GetChildIndex(go)+1);
 SetupVector(mid);side.Controls.SetChildIndex(customFont,side.Controls.GetChildIndex(fonts)+1); Action show=()=>{int i=operation.SelectedIndex;side.SuspendLayout();SyncWorkspace();words.Visible=fonts.Visible=customFont.Visible=i==0;width.Parent.Visible=i!=2;lockAspect.Visible=i==0||i==1;engravingHeight.Parent.Visible=(i==0||i==1)&&!lockAspect.Checked;strategy.Visible=i==0;loops.Visible=i==0&&strategy.SelectedIndex!=3;TraceVisibility();
 pcb.Visible=i==2;go.Visible=i!=2;go.Text=i==0?L("Genera testo","Generate text"):i==1?L("Carica immagine","Load image"):shape.SelectedIndex==2?L("Carica logo SVG","Load SVG logo"):L("Genera contorno","Generate contour");
 shape.Visible=offset.Visible=i==3;high.Parent.Visible=i==3&&shape.SelectedIndex==0;
 InvalidateApproval();ResetPath();side.ResumeLayout();};
 operation.SelectedIndexChanged+=(o,e)=>{FreeAutoStop();show();if(operation.SelectedIndex==2)SelectRecord(0);else if(MaterialKey(records[Math.Max(0,SelectedRecord())][1])=="PCB")SelectRecord(1);if(!testing&&IsHandleCreated&&(operation.SelectedIndex==0||operation.SelectedIndex==3)){FreeAutoStart(operation.SelectedIndex);FreeSchedule();}};
 shape.SelectedIndexChanged+=(o,e)=>show();offset.SelectedIndexChanged+=(o,e)=>ResetPath();
 tools.SelectedIndexChanged+=(o,e)=>ApplyTool();materials.SelectedIndexChanged+=(o,e)=>ChangeMaterial();RefreshTools(1);show();
 var support=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=51,BackColor=navy,Padding=new Padding(8,3,0,0),WrapContents=false,AutoScroll=true};
 support.Controls.Add(new Label{Text=L("Sostieni MyMiniCNC","Support MyMiniCNC"),ForeColor=mint,Width=170,Height=39,TextAlign=ContentAlignment.MiddleLeft});
 support.Controls.Add(Btn(L("Dona al progetto · PayPal","Donate · PayPal"),()=>Process.Start("https://myminicnc.it/dona.php"),true));
 support.Controls.Add(Btn(L("Acquista i file STL · Cults3D","Buy STL files · Cults3D"),()=>Process.Start("https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed"),false));
 support.Controls.Add(Btn(L("Tutorial","Tutorial"),()=>Process.Start("https://myminicnc.it/studio-guide"+(en?"-en":"")+".php"),false));
 var headerBar=new Panel{Dock=DockStyle.Top,Height=151,BackColor=navy};
 var titleBar=new Panel{Dock=DockStyle.Top,Height=50,BackColor=navy};titleBar.Controls.Add(brand);titleBar.Controls.Add(CreateUpdateControls());headerBar.Controls.Add(top);headerBar.Controls.Add(BuildWorkspaceNavigation());headerBar.Controls.Add(titleBar);
 Action fitHeader=()=>{int available=Math.Max(200,headerBar.ClientSize.Width-top.Padding.Horizontal),used=0,rowHeight=0,total=top.Padding.Vertical;foreach(Control c in top.Controls){var preferred=c.GetPreferredSize(Size.Empty);int w=Math.Max(c.Width,preferred.Width)+c.Margin.Horizontal,hc=Math.Max(c.Height,preferred.Height)+c.Margin.Vertical;if(used>0&&used+w>available){total+=rowHeight;used=0;rowHeight=0;}used+=w;rowHeight=Math.Max(rowHeight,hc);}total+=rowHeight;int h=96+Math.Max(55,total+8);if(headerBar.Height!=h)headerBar.Height=h;};
 headerBar.ClientSizeChanged+=(o,e)=>fitHeader();top.Layout+=(o,e)=>fitHeader();
 workspaceBasic=new Panel{Dock=DockStyle.Fill,BackColor=ink};workspaceBasic.Controls.Add(mid);workspaceBasic.Controls.Add(sideHost);workspaceOverlay=new Panel{Dock=DockStyle.Fill,BackColor=ink,Visible=false};var workHost=new Panel{Dock=DockStyle.Fill,BackColor=ink};workHost.Controls.Add(workspaceBasic);workHost.Controls.Add(workspaceOverlay);Controls.Add(workHost);Controls.Add(CreateUpdateBanner());Controls.Add(headerBar);Controls.Add(support);FreeGeometryUI();ResetPath();TextPath();RefreshWorkspaceNavigation();
 Shown+=(o,e)=>{if(!testing&&AutoCheckEnabled(UpdatePreference))CheckUpdates(false);};}
 // The XYZ camera is strictly view-only. A dry-run file remains at safe Z;
 // the optional dashed projection represents the proposed depth series only.
 Color PreviewCutColor(){return Color.FromArgb(65,216,128);}
 void DrawFreeXYZ(Graphics g,int w,int h){
  if(w<80||h<80)return;g.SmoothingMode=SmoothingMode.AntiAlias;
  double loZ=pts.Min(p=>p.z),hiZ=pts.Max(p=>p.z);if(freePlannedDepths.Count>0)loZ=Math.Min(loZ,freePlannedDepths.Min(r=>r.Min(p=>p.z)));
  double lx=Math.Min(0,x0),rx=Math.Max(0,x1),ly=Math.Min(0,y0),ry=Math.Max(0,y1);
  W.Rect stock=W.Rect.Empty;if(freeHoldingFrame)try{stock=FreeHoldingFrame();var bounds=freeHolding.Bounds(stock);lx=Math.Min(lx,bounds.Left);rx=Math.Max(rx,bounds.Right);ly=Math.Min(ly,bounds.Top);ry=Math.Max(ry,bounds.Bottom);if(freeHolding.Boxes.Count>0)hiZ=Math.Max(hiZ,freeHolding.Boxes.Max(b=>(double)b[5]));}catch{stock=W.Rect.Empty;}
  var corners=new List<PointF>();foreach(double x in new[]{lx,rx})foreach(double y in new[]{ly,ry})foreach(double z in new[]{loZ,hiZ})corners.Add(previewCamera.Project(x,y,z));
  float ax=corners.Min(q=>q.X),bx=corners.Max(q=>q.X),ay=corners.Min(q=>q.Y),by=corners.Max(q=>q.Y);double scale=Math.Min(Math.Max(1,w-100)/Math.Max(.1,bx-ax),Math.Max(1,h-128)/Math.Max(.1,by-ay));
  Func<double,double,double,PointF> map=(x,y,z)=>{var q=previewCamera.Project(x,y,z);return previewCamera.Map(new PointF((float)(w/2+(q.X-(ax+bx)/2)*scale),(float)(h/2+(q.Y-(ay+by)/2)*scale)),canvas.ClientSize);};
  Func<Pt,PointF> to=p=>map(p.x,p.y,p.z);
  if(!stock.IsEmpty)freeHolding.Draw(g,stock,q=>map(q.X,q.Y,0),freeHoldingHit);
  using(var plane=new Pen(Color.FromArgb(110,132,151,179),1){DashStyle=DashStyle.Dash})g.DrawPolygon(plane,new[]{map(lx,ly,0),map(rx,ly,0),map(rx,ry,0),map(lx,ry,0)});
  using(var planPen=new Pen(PreviewCutColor(),1.6f))foreach(var path in freePlannedDepths)if(path.Count>1)g.DrawLines(planPen,path.Select(to).ToArray());
  using(var cutPen=new Pen(PreviewCutColor(),1.5f))using(var rapidPen=new Pen(Color.FromArgb(115,132,151,179),1){DashStyle=DashStyle.Dash})using(var zp=new Pen(Color.Orange,1.3f)){
   for(int i=1;i<=seek.Value&&i<pts.Count;i++){var a=pts[i-1];var b=pts[i];if(freePlannedDepths.Count>0)continue;if(b.rapid&&!rapids.Checked)continue;g.DrawLine(b.rapid||!cut.Checked&&output!=""?rapidPen:a.z!=b.z?zp:cutPen,to(a),to(b));}
  }
  G54Axes.Draw(g,Font,map(0,0,0),map(1,0,0),map(0,1,0),map(0,0,1));
  using(var bg=new SolidBrush(ink))g.FillRectangle(bg,0,0,w,48);
  using(var b=new SolidBrush(white)){g.DrawString(freePlannedDepths.Count>0?(freeCopperRings.Count>0?L("Verde: percorso di isolamento alle quote previste","Green: isolation at planned depths"):L("Verde: percorso alle quote previste","Green: toolpath at planned depths")):(freeCopperRings.Count>0?L("Verde: isolamento · ambra: Z · grigio: rapido","Green: isolation · amber: Z · grey: rapid"):L("Verde: percorso · ambra: movimento Z · grigio: rapido","Green: path · amber: Z motion · grey: rapid")),Font,b,10,8);
  g.DrawString(L("Z prevista: ","Planned Z: ")+F(freePlannedDepths.Count>0?loZ:pts.Skip(1).Min(p=>p.z))+" mm",Font,b,10,28);}
 }
 void Draw(Graphics g){
 int w=canvas.Width,h=canvas.Height;g.Clear(ink);if(freePreviewXYZ&&pts.Count>=2){DrawFreeXYZ(g,w,h);return;}
 using(var grid=new Pen(navy)){for(int i=0;i<w;i+=28)g.DrawLine(grid,i,0,i,h);for(int j=0;j<h;j+=28)g.DrawLine(grid,0,j,w,j);}
 bool traceView=Tracing()&&!traceImported&&traceMask!=null&&!freeRegen.Enabled;
 if((pts.Count<2&&freeCopperRings.Count==0&&!traceView&&!freeHoldingFrame)||w<60||h<60)return;
 double lx=pts.Count>=2?x0:Double.PositiveInfinity,rx=pts.Count>=2?x1:Double.NegativeInfinity,ly=pts.Count>=2?y0:Double.PositiveInfinity,ry=pts.Count>=2?y1:Double.NegativeInfinity;
 // A blocked isolation has no program: fit the diagnostic geometry, not distant G54.
 if(pts.Count>=2){lx=Math.Min(lx,0);rx=Math.Max(rx,0);ly=Math.Min(ly,0);ry=Math.Max(ry,0);}
 foreach(var q in freeCopperRings.Concat(freeGapRings).SelectMany(r=>r)){lx=Math.Min(lx,q.X);rx=Math.Max(rx,q.X);ly=Math.Min(ly,q.Y);ry=Math.Max(ry,q.Y);}
 var traceOrigin=traceView?OriginFrame.Anchor(workOrigin.SelectedIndex,traceWidth,traceHeight):new W.Point();
 if(traceView){lx=Math.Min(lx,-traceOrigin.X);rx=Math.Max(rx,traceWidth-traceOrigin.X);ly=Math.Min(ly,-traceOrigin.Y);ry=Math.Max(ry,traceHeight-traceOrigin.Y);}
 W.Rect stock=W.Rect.Empty;if(freeHoldingFrame&&!traceView)try{stock=FreeHoldingFrame();var bounds=freeHolding.Bounds(stock);lx=Math.Min(lx,bounds.Left);rx=Math.Max(rx,bounds.Right);ly=Math.Min(ly,bounds.Top);ry=Math.Max(ry,bounds.Bottom);}catch{stock=W.Rect.Empty;}
 if(Double.IsInfinity(lx)||Double.IsInfinity(rx))return;
 double centerY=pts.Count>=2||traceView?(h+48)/2.0:h/2.0;double k=Math.Min(Math.Max(1,w-100)/Math.Max(.001,rx-lx),Math.Max(1,h-(pts.Count>=2||traceView?128:92))/Math.Max(.001,ry-ly));
 Func<double,double,PointF> map=(x,y)=>previewCamera.Map(new PointF((float)(w/2+(x-(rx+lx)/2)*k),(float)(centerY-(y-(ry+ly)/2)*k)),canvas.ClientSize);
 Func<Pt,PointF> to=p=>map(p.x,p.y);
 if(!stock.IsEmpty)freeHolding.Draw(g,stock,q=>map(q.X,q.Y),freeHoldingHit);
 if(traceView){
  var tl=map(-traceOrigin.X,traceHeight-traceOrigin.Y);var br=map(traceWidth-traceOrigin.X,-traceOrigin.Y);
  var dest=RectangleF.FromLTRB(tl.X,tl.Y,br.X,br.Y);
  if(traceBackground.SelectedIndex!=2){g.FillRectangle(Brushes.White,dest);var oldInterpolation=g.InterpolationMode;var oldOffset=g.PixelOffsetMode;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;var img=traceBackground.SelectedIndex==0?traceMask:imageSource;g.DrawImage(img,dest,new RectangleF(0,0,img.Width,img.Height),GraphicsUnit.Pixel);g.PixelOffsetMode=oldOffset;g.InterpolationMode=oldInterpolation;}
  using(var pen=new Pen(Color.FromArgb(120,132,151,179),1))g.DrawRectangle(pen,dest.X,dest.Y,dest.Width,dest.Height);
  if(traceOverlay.Checked&&traceOutline!=null){using(var pen=new Pen(Color.FromArgb(65,216,128),1.2f)){pen.DashStyle=DashStyle.Dash;foreach(var r in traceOutline)g.DrawLines(pen,r.Select(q=>map(q.X-traceOrigin.X,q.Y-traceOrigin.Y)).ToArray());}}
 }
 using(var copperPath=new GraphicsPath(FillMode.Alternate)){foreach(var ring in freeCopperRings)if(ring.Count>3)copperPath.AddPolygon(ring.Select(q=>map(q.X,q.Y)).ToArray());using(var brush=new SolidBrush(Color.FromArgb(181,131,64)))g.FillPath(brush,copperPath);}
 using(var brush=new SolidBrush(Color.FromArgb(220,244,65,68)))using(var red=new Pen(Color.FromArgb(255,87,87),3.5f))foreach(var ring in freeGapRings)if(ring.Count>3){var a=ring.Select(q=>map(q.X,q.Y)).ToArray();g.FillPolygon(brush,a);g.DrawPolygon(red,a);float xlo=a.Min(q=>q.X),xhi=a.Max(q=>q.X),ylo=a.Min(q=>q.Y),yhi=a.Max(q=>q.Y);float mw=Math.Max(12,xhi-xlo+4),mh=Math.Max(12,yhi-ylo+4);g.DrawEllipse(red,(xlo+xhi-mw)/2,(ylo+yhi-mh)/2,mw,mh);}
 using(var labelBack=new SolidBrush(ink))g.FillRectangle(labelBack,0,0,w,48);
 using(var brush=new SolidBrush(white))g.DrawString(L("Rotella: zoom · trascina: sposta · doppio clic: adatta","Wheel: zoom · drag: pan · double-click: fit"),Font,brush,10,8);
 if(pts.Count>=2)using(var brush=new SolidBrush(PreviewCutColor()))g.DrawString(traceView?L("Tratteggiato: ricalco · linea: percorso","Dashed: trace · solid: toolpath"):freeCopperRings.Count>0?L("Verde: isolamento · non verifica collisioni","Green: isolation · not collision verification"):L("Verde: percorso calcolato · non verifica collisioni","Green: calculated path · not collision verification"),Font,brush,10,28);
 var zero=map(0,0);if(zero.X>=0&&zero.X<=w&&zero.Y>=48&&zero.Y<=h)G54Axes.Plan(g,Font,zero);
 if(pts.Count<2){if(traceView&&traceOutline!=null){g.DrawString(L("Importa vettori per iniziare la lavorazione","Import vectors to start machining"),Font,Brushes.White,10,28);return;}using(var brush=new SolidBrush(Color.OrangeRed))g.DrawString(freeGapRings.Count>0?L("Rosso: passaggio insufficiente · esportazione bloccata","Red: insufficient clearance · export blocked"):L("Percorso bloccato · nessuna zona localizzata","Path blocked · no localized region"),Font,brush,10,28);return;}
 double drawScale=k*previewCamera.Zoom;
 g.SmoothingMode=SmoothingMode.AntiAlias;
 if(footprint.Checked&&output!=""){using(var pen=new Pen(Color.FromArgb(36,245,172,69),(float)Math.Min(2000,drawScale*FreeDrawWidth()))){pen.StartCap=pen.EndCap=LineCap.Round;for(int j=1;j<=seek.Value;j++)if(!pts[j].rapid)g.DrawLine(pen,to(pts[j-1]),to(pts[j]));}} using(var a=new Pen(PreviewCutColor(),1.5f))using(var b=new Pen(Color.FromArgb(115,132,151,179),1)){
 b.DashStyle=DashStyle.Dash;for(int i=1;i<=seek.Value;i++)if(!pts[i].rapid||rapids.Checked)g.DrawLine(pts[i].rapid?b:a,to(pts[i-1]),to(pts[i]));}
 Pt last=pts[seek.Value];PointF m=to(last);g.FillEllipse(Brushes.White,m.X-4,m.Y-4,8,8);
 stat.Text="XY   "+F(x1-x0)+" × "+F(y1-y0)+" mm      |      "+seek.Value+" / "+(pts.Count-1)+"     X "+F(last.x)+"   Y "+F(last.y)+"   Z "+F(last.z)+"\n"+(output==""?L("Anteprima del file · origine iniziale presunta a zero","File preview · assumes zero start"):cut.Checked?L("INCISIONE · G54 · mandrino CNC","CUT · G54 · CNC spindle"):L("PERCORSO CALCOLATO · G54 (export a vuoto)","TOOLPATH CALCULATED · G54 (dry-run export)"));}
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
 void OpenCode(){freePlannedDepths.Clear();FreeAutoStop();string f=Pick("G-code|*.nc;*.tap;*.gcode;*.txt");if(f==null)return;ResetPath();Parse(File.ReadAllText(f));ReportPath();}
 void Generate(List<List<PointF>> paths,double nominalWidth=-1,double nominalHeight=-1){
 Need(paths.Count>0,L("Nessun percorso","No path"));
 lastOriginWidth=nominalWidth>=0?nominalWidth:Math.Max(0,paths.SelectMany(r=>r).Max(q=>q.X));lastOriginHeight=nominalHeight>=0?nominalHeight:Math.Max(0,paths.SelectMany(r=>r).Max(q=>q.Y));
 freeHoldingHit=false;freeHoldingFrame=freeHolding.Active;var origin=OriginFrame.Anchor(workOrigin.SelectedIndex,lastOriginWidth,lastOriginHeight);string z=F((double)safe.Value);
 StringBuilder b=new StringBuilder("G21 G90 G17 G94 G54\nM5\nG0 Z"+z+"\n");
 decimal rate=decimal.Round(rpm.Value*teeth.Value*chip.Value,0);
 if(cut.Checked){Need(safe.Value>=5M,L("Z di sicurezza almeno 5 mm per taglio reale.","Real cutting requires clearance Z of at least 5 mm."));Need(rpm.Value>0,L("Imposta gli RPM del mandrino CNC.","Set CNC spindle RPM."));Need(ToolRealXY(ToolType(records[SelectedRecord()])),L("Geometria non supportata per il taglio XY reale.","Geometry not supported for real XY cutting."));Need(approved.Checked&&SelectedRecord()>=builtInCount,L("Salva un profilo personale e verifica i dati reali di utensile e macchina prima del taglio.","Save a personal profile and verify actual tool and machine data before cutting."));Need(feed.Value==rate&&rate>=1&&rate<=10000,L("Completa RPM e mm/dente. XY valido da 1 a 10000 mm/min.","Set RPM and chip load. XY must be 1 to 10000 mm/min."));
 Need(operation.SelectedIndex!=2||FreeEffective()>0,L("Controlla la geometria della fresa.","Check cutter geometry."));b.AppendLine("M3 S"+rpm.Value.ToString("0",ci)+"\nG4 P10");}
 int count=cut.Checked&&FreeMultiOn()?(int)decimal.Ceiling(depth.Value/step.Value):1;
 Need(paths.Sum(v=>(long)v.Count+2)*count<119990,"Max 120000");
 for(int pass=1;pass<=count;pass++)foreach(var path in paths){
 for(int i=0;i<path.Count;i++){
 b.AppendLine((i==0?"G0":"G1")+" X"+F(path[i].X-origin.X)+" Y"+F(path[i].Y-origin.Y)+(i==0?"":" F"+feed.Value));
 if(i==0&&cut.Checked)b.AppendLine("G1 Z-"+F((double)(FreeMultiOn()?Math.Min(depth.Value,step.Value*pass):depth.Value))+" F"+plunge.Value);}
 b.AppendLine("G0 Z"+z);Need(b.Length<3000000,L("Troppi segmenti","Too many segments"));}
 b.AppendLine("M5\nM30");string code=b.ToString();Need(VerifyCycle(code,cut.Checked,z,rpm.Value),"Invalid spindle cycle");if(freeHoldingFrame){freeHoldingHit=freeHolding.Hits(code,FreeHoldingFrame(),FreeEffective()/2+.01,(double)safe.Value);Need(!freeHoldingHit,L("Interferenza possibile con fissaggio dichiarato.","Possible collision with declared fixture."));}freePlannedDepths.Clear();
 if(!cut.Checked){int levels=FreeMultiOn()?(int)decimal.Ceiling(depth.Value/step.Value):1;Need(levels<=200&&paths.Sum(v=>(long)v.Count)*levels<119990,"Planned depth preview complexity");for(int pass=1;pass<=levels;pass++){double dz=-(double)(FreeMultiOn()?Math.Min(depth.Value,step.Value*pass):depth.Value);foreach(var path in paths)freePlannedDepths.Add(path.Select(q=>new Pt(q.X-origin.X,q.Y-origin.Y,dz,false)).ToList());}}
 freeRegen.Stop();Parse(code);output=code;save.Enabled=true;ReportPath();}
 static bool VerifyCycle(string code,bool real,string safeZ,decimal spindleRpm){return CncSpindleCycle.Verify(code,real,safeZ,spindleRpm);}

 void Export(){if(freeRegen.Enabled||output=="")return;if(cut.Checked&&freeHolding.Active&&MessageBox.Show(L("Confermi fissaggi reali, ingombro portautensile, posizione iniziale e quote Z? Il controllo riguarda solo gli ingombri dichiarati.","Confirm actual holding, holder clearance, starting position and Z? Screening covers declared envelopes only."),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;Need(VerifyCycle(output,cut.Checked,F((double)safe.Value),rpm.Value),"Invalid spindle cycle");
 if(MessageBox.Show(L("Salvare il percorso utensile?","Save toolpath?"),cut.Checked?"CUT":"DRY RUN",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
 if(operation.SelectedIndex!=2){using(var d=new SaveFileDialog{Filter="G-code|*.nc",FileName=cut.Checked?"studio-cut.nc":"studio-dry.nc",OverwritePrompt=true})if(d.ShowDialog(this)==DialogResult.OK){File.WriteAllText(d.FileName,output,Encoding.ASCII);MessageBox.Show(L("Programma generato: ","Program generated: ")+d.FileName,Text);}return;}
 using(var d=new FolderBrowserDialog{Description=L("Scegli cartella per il programma CNC","Choose CNC program folder")})if(d.ShowDialog(this)==DialogResult.OK){
 var name=Path.Combine(d.SelectedPath,cut.Checked?"studio-cut.nc":"studio-dry.nc");
 if(File.Exists(name)&&MessageBox.Show(L("Sovrascrivere il programma esistente?","Overwrite existing program?"),Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 File.WriteAllText(name,output,Encoding.ASCII);MessageBox.Show(L("Programma generato: ","Program generated: ")+name,Text);
 }}
 void TextPath(){FreeAutoStart(0);ResetPath();if(FreeVOn()){double vd=FreeEffective();Need(strategy.SelectedIndex!=3,L("Per V-bit usa i profili vettoriali.","For V-bit use vector profiles."));}Need(words.Text.Trim().Length>0,"Text?");
 if(strategy.SelectedIndex!=3){VectorText();return;}using(var family=SelectedFontFamily())using(var font=new Font(family,120,FontStyle.Regular,GraphicsUnit.Pixel))
 using(var tmp=new Bitmap(1,1))using(var gm=Graphics.FromImage(tmp)){
 var sz=gm.MeasureString(words.Text,font);
 using(var b=new Bitmap((int)Math.Ceiling(sz.Width)+8,(int)Math.Ceiling(sz.Height)+8)){
 using(var g=Graphics.FromImage(b)){g.Clear(Color.White);g.DrawString(words.Text,font,Brushes.Black,4,4);}Raster(b);}}}
 void ImagePath(){string f=Pick("Image|*.png;*.jpg;*.jpeg;*.bmp");if(f==null)return;
  FreeAutoStop();InvalidateApproval();ResetPath();
  try{imageSource=ImageTraceKernel.Load(f);traceImported=false;traceBackground.SelectedIndex=0;TraceVisibility();FreeAutoStart(1);FreePreviewNow(true);side.ScrollControlIntoView(traceImport);}
  catch(Exception ex){ResetPath();throw new FormatException(TraceError(ex.Message),ex);}
 }
 void Raster(Bitmap b){
 double heightMm=lockAspect==null||lockAspect.Checked?(double)width.Value*b.Height/b.Width:(double)engravingHeight.Value;
 int w=Math.Min(2400,Math.Max(200,b.Width)),h=(int)Math.Ceiling(heightMm/(double)spacing.Value);
 Need(h>0&&h<=2500,L("Modifica passo o larghezza","Adjust pitch or width"));
 var paths=new List<List<PointF>>();
 using(var r=new Bitmap(w,h)){
 using(var g=Graphics.FromImage(r)){g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,0,0,w,h);}
 for(int y=0;y<h;y++){int start=-1;
 for(int x=0;x<=w;x++){
 if(x<w&&r.GetPixel(x,y).GetBrightness()*255<(float)threshold.Value){if(start<0)start=x;}
 else if(start>=0){float py=(float)((h-y-.5)*heightMm/h);
 var p=new List<PointF>{new PointF(start*(float)width.Value/w,py),new PointF(x*(float)width.Value/w,py)};
 if(y%2==1)p.Reverse();paths.Add(p);Need(paths.Count<26000,"Max 26000");start=-1;}}}}
 Generate(paths,(double)width.Value,heightMm);}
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
 void Gerber(){string f=Pick("Gerber|*.gbr;*.gtl;*.gbl;*.ger;*.pho");if(f==null)return;previewCamera.Reset();ResetPath();Board(File.ReadAllText(f));}
 void Board(string src){
  FreeAutoStart(2,src);ResetPath();
  Need(depth.Value-FreeZTol()>=FreeCopper(),L("Profondità insufficiente rispetto allo spessore rame e alla tolleranza Z.","Depth insufficient for copper thickness and Z tolerance."));
  var b=FreeCamKernel.Setup(FreeCamKernel.ReadGerber(src),FreeMargin());b.Mirror=freeMirror!=null&&freeMirror.Checked;
  double frameWidth=b.Bounds.Width,frameHeight=b.Bounds.Height;
  var frameOrigin=OriginFrame.Anchor(workOrigin.SelectedIndex,frameWidth,frameHeight)+new W.Vector(b.Margin,b.Margin);
  Func<List<List<W.Point>>,List<List<W.Point>>> shifted=rings=>rings.Select(r=>r.Select(q=>new W.Point(q.X-frameOrigin.X,q.Y-frameOrigin.Y)).ToList()).ToList();
  freeCopperRings=shifted(FreeCamKernel.Rings(FreeCamKernel.Copper(b)));
  List<List<PointF>> paths;
  try{paths=FreeCamKernel.Isolate(b,FreeEffective(),1,0).Select(r=>r.Select(q=>new PointF((float)(q.X-b.Margin),(float)(q.Y-b.Margin))).ToList()).ToList();}
  catch(FormatException ex){
   try{freeGapRings=shifted(FreeCamKernel.GapRegions(b,FreeEffective(),1,0));}catch(FormatException){}
   stat.Text=freeGapRings.Count>0?L("Passaggio insufficiente · riduci diametro/profondità o modifica piste e reimporta.","Insufficient clearance · reduce diameter/depth or edit traces and reimport."):L("Percorso bloccato: ","Path blocked: ")+ex.Message;canvas.Invalidate();return;
  }
  Generate(paths,frameWidth,frameHeight);
 }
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
 link(L("Tutorial Studio","Studio tutorial"),"https://myminicnc.it/studio-guide"+suffix+".php");
 link(L("Guide","Guides"),"https://myminicnc.it/guide"+suffix+".php");
 link("KiCad","https://myminicnc.it/kicad"+suffix+".php");
 link("EMI","https://myminicnc.it/emi"+suffix+".php");
 link(L("Strumenti","Tools"),"https://myminicnc.it/strumenti"+suffix+".php");
 link("GitHub","https://github.com/Swisusto/MyMiniCNC_Studio");
 link(L("Aggiornamenti","Updates"),"https://myminicnc.it/index"+suffix+".php#studio");
 link(L("Segnala un problema","Report issue"),"https://github.com/Swisusto/MyMiniCNC_Studio/issues");
 link("info@myminicnc.it","mailto:info@myminicnc.it");link("PayPal","https://myminicnc.it/dona.php");
 f.Controls.Add(t);f.Controls.Add(p);f.ShowDialog(this);}}
 const string Italian=@"MYMINICNC STUDIO   /   BETA 0.5   /   MIT

L’app gratuita funziona offline. I pulsanti qui sotto aprono risorse online. Per costruire la fresatrice apri Progetto CNC, acquista il pacchetto digitale e scaricalo dai tuoi acquisti su Cults3D. Componenti fisici esclusi.

PRIMI PASSI
Al primo avvio, il wizard ti guida nella scelta della lavorazione, dell’utensile e di un esempio a Z libera. Puoi riaprirlo con Primi passi. Annulla non cambia i dati; Salta evita di mostrarlo automaticamente.

UTENSILI E CONTORNI
Scegli una lavorazione e un profilo. Scegli il materiale: alluminio, plastica, legno tenero, legno duro, PCB o altro. I profili DEMO sono solo per anteprima. I valori cambiano con la coppia utensile/materiale, ma non sono consigli di taglio. Crea un profilo personale, verifica i dati reali dell’utensile e della macchina, quindi abilita il taglio. Imposta il diametro effettivo alla profondità di lavoro, taglienti, RPM e mm/dente secondo il produttore per il materiale. XY = RPM × taglienti × mm/dente. Imposta separatamente affondo Z, profondità e passata. Gestisci utensili salva i valori correnti per materiale. Il programma non imposta i giri del mandrino.
Per i contorni usa frese cilindriche. Origine nell’angolo inferiore sinistro della figura nominale. L’esterno usa anche coordinate negative. Cerchi approssimati con segmenti. Nessun ponte di tenuta. Il passo righe è indipendente dal diametro.

01   TESTO E IMMAGINI
Scegli un font installato o un’immagine PNG, JPEG o BMP. Il testo segue i bordi vettoriali del font. Seleziona sagome, fori o entrambi. Interno sposta la fresa nel pieno delle lettere, esterno nel vuoto, di mezzo diametro. La compensazione esterna può generare coordinate negative. I fori vengono prima delle sagome. Il riempimento a righe resta opzionale per il testo. Per le immagini regola soglia e filtro nella preparazione, poi Importa vettori; la vista lavorazione mostra solo il percorso selezionato. La larghezza del testo vettoriale esclude i margini. Verifica gli spazi con Impronta fresa. Play mostra la sequenza, non il tempo reale. Cambia soglia o passo e rigenera. Salva prima di cambiare sorgente o lingua.

02   PCB
Importa un solo strato di rame Gerber a polarità positiva, con coordinate firmate e modali. Lo zero viene normalizzato al bordo del rame più il margine, senza ridimensionare. Linee rette con aperture circolari e piazzole circolari o rettangolari; geometrie non supportate vengono rifiutate. La V-bit usa angolo, punta e profondità. Il percorso viene bloccato se i contorni si fondono o scompaiono. Controlla specchiatura e isolamento in KiCad.

03   ANTEPRIMA
Apri un .nc con G21 G90 espliciti e movimenti lineari G0/G1. Il cursore mostra i passi da un’origine iniziale presunta X0 Y0 Z0. Le dimensioni includono i rapidi. Nessuna simulazione di urti, asportazione o mandrino. Controllo ingombro confronta i movimenti XYZ con limiti G54 forniti dall’utente; Scheda lavoro salva un riepilogo TXT.

04   ESPORTAZIONE
Prima prova a vuoto a quota libera. G54, Z0 sulla superficie. Testo e immagini partono dal bordo inferiore sinistro del riquadro. Nel PCB FREE lo zero si riferisce all’ingombro nominale del Gerber rame (non è importato il contorno scheda); il margine non sposta G54. Riazzerare e rigenerare i vecchi programmi PCB. Profondità singola o multipla. Prova a vuoto con mandrino spento; taglio reale M3 con RPM configurati e G4 P10. Risalita a Z libera (almeno 5 mm per taglio reale), M5 e arresto in posizione (nessun movimento XY finale). Verifica quote, limiti, staffaggi, utensile e avanzamenti con simulazione indipendente e prova a vuoto sorvegliata. Nessun comando inviato alla macchina.";
 const string English=@"MYMINICNC STUDIO   /   BETA 0.5   /   MIT

The free app runs offline. Links below open online resources. To build the CNC, open CNC plans and download the digital project from your Cults3D purchases after checkout. Hardware sold separately.

GETTING STARTED
On first launch the wizard helps you choose an operation, tool and dry-run example. Reopen it from Getting started. Cancel leaves the workspace unchanged; Skip suppresses automatic display.

TOOLS AND CONTOURS
Choose operation and profile. Choose the material: aluminum, plastic, softwood, hardwood, PCB or other. DEMO profiles are preview only; values differ per tool/material but are not cutting recommendations. Save a personal profile and verify actual tool and machine data before enabling cutting. Set effective diameter, flutes, RPM and chip load from manufacturer data for your material. XY = RPM × flutes × chip load. Set plunge, depth and step separately. Manage tools saves current values by material. The spindle is commanded by the selected real-cut mode; dry run keeps it off.
Use cylindrical cutters for contours. Origin at nominal lower left. Outside offsets use negative coordinates. Segmented circles. No tabs. Raster pitch is independent of diameter.

01   TEXT AND IMAGES
Choose an installed font or PNG, JPEG or BMP. Vector text follows font edges, holes first. Choose outer shapes, holes or both. Inside offsets into the solid letter and outside into the surrounding space by the tool radius. Outside can produce negative coordinates. Raster fill is optional for text. For images adjust thresholds and filter in preparation, then Import vectors; machining view shows only the selected toolpath. Vector width excludes margins. Check spacing with Tool width. Play shows order, not actual speed. Change threshold or pitch and regenerate. Save before changing source or language.

02   PCB
Single positive-polarity copper Gerber layer, signed and modal coordinates. Work zero uses nominal copper bounds without margin or scaling. Straight and multi-quadrant arc tracks, supported aperture macros and closed filled regions; unsupported geometry is rejected. V-bit uses angle, tip and depth. Paths are blocked if boundaries merge or disappear. Independently check mirroring and isolation in KiCad.

03   PREVIEW
Open .nc files with explicit G21 G90 and G0/G1 moves. Slider starts at assumed X0 Y0 Z0. Bounds include rapids. No collision, material removal or spindle simulation. Check envelope compares XYZ moves with user-supplied G54 bounds; Job sheet saves a TXT report.

04   EXPORT
Dry run first at clearance height. G54, Z0 on stock surface. Lower left frame origin for images and text. FREE PCB uses nominal copper Gerber bounds (the board outline is not imported); margin does not shift G54. Reset work zero and regenerate older PCB programs. Single or multiple depths. Dry run with spindle off; real cut M3 with configured RPM and G4 P10. Retract to clearance (at least 5 mm for real cutting), M5 and stop in place (no final XY motion). Check offsets, clamps, limits, cutter and feeds in independent simulation and supervised dry run. No machine commands sent.";
 [STAThread] static int Main(string[] args){
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 bool test=testing=args.Contains("--test");
 bool language=EnglishFor(args);if(!test&&(args.Contains("en")||args.Contains("it")))SaveLanguage(language);
 try{using(var app=new Studio(language)){
 if(test){
 UpdateTests(app);
 Need(app.output.Contains("G0 Z5")&&!app.output.Contains("Z-"),"dry");
 Need(InEnvelope(new[]{new Pt(0,0,0,true),new Pt(2,3,4,false)},new double[]{0,2,0,3,0,4}),"envelope fits");Need(!InEnvelope(new[]{new Pt(-1,0,0,true)},new double[]{0,2,0,3,0,4}),"envelope rejects");
 Need(app.JobReport().Contains("DRY RUN"),"job report");
 string label=args.Contains("en")?"en":"it";
 string marker=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"wizard.txt");
 Need(!WizardSeen(marker),"wizard first launch");RememberWizard(marker);Need(WizardSeen(marker),"wizard persisted");
 File.Delete(marker);Directory.Delete(Path.GetDirectoryName(marker));
 using(var wiz=new WizardDialog(app)){
 Need(wiz.Page==0&&wiz.Job==0&&wiz.Demo,"wizard defaults");
 wiz.Show(app);wiz.Refresh();Application.DoEvents();
 using(var shot=new Bitmap(wiz.Width,wiz.Height)){wiz.DrawToBitmap(shot,new Rectangle(Point.Empty,wiz.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wizard-1-"+label+".png"));}
 wiz.MovePage(1);Need(wiz.Page==1,"wizard next");wiz.Refresh();Application.DoEvents();
 using(var shot=new Bitmap(wiz.Width,wiz.Height)){wiz.DrawToBitmap(shot,new Rectangle(Point.Empty,wiz.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wizard-2-"+label+".png"));}
 wiz.MovePage(1);Need(wiz.Page==2,"wizard review");wiz.Refresh();Application.DoEvents();
 using(var shot=new Bitmap(wiz.Width,wiz.Height)){wiz.DrawToBitmap(shot,new Rectangle(Point.Empty,wiz.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wizard-3-"+label+".png"));}
 wiz.MovePage(-1);Need(wiz.Page==1,"wizard back");wiz.Close();}
 app.SetWorkspace(true);Need(app.PcbWorkspace&&app.currentArea==1&&app.workspaceButton.Text==app.L("Area PCB","PCB workspace"),"PCB workspace selection");app.SetWorkspace(false);Need(!app.PcbWorkspace&&app.currentArea==0&&app.workspaceButton.Text==app.L("Area CNC","CNC workspace"),"CNC workspace selection");
 if(!IsProEdition){app.Show();Application.DoEvents();var navSize=app.Size;app.Size=new Size(880,700);app.PerformLayout();Application.DoEvents();app.areaButtons[2].PerformClick();Need(app.currentArea==2&&app.workspaceOverlay.Visible&&!app.workspaceBasic.Visible&&app.areaButtons[2].Text.Contains("STEP"),"FREE STEP inline lock and permanent navigation");foreach(var button in app.areaButtons)Need(app.workspaceNav.ClientRectangle.Contains(button.Bounds),"Persistent menu fits minimum");app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("workspace-nav-lock-"+label+".png");}app.areaButtons[3].PerformClick();Need(app.currentArea==3&&app.workspaceOverlay.Visible,"FREE STL inline lock");app.areaButtons[1].PerformClick();Need(app.currentArea==1&&app.PcbWorkspace&&app.workspaceBasic.Visible&&!app.workspaceOverlay.Visible,"FREE PCB still accessible");app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("workspace-nav-pcb-"+label+".png");}app.areaButtons[0].PerformClick();Need(app.currentArea==0&&!app.PcbWorkspace,"FREE CNC return");app.Size=navSize;app.TextPath();}
 for(int i=0;i<4;i++){app.ApplyWizard(i,i==2?0:1,true);Need(app.operation.SelectedIndex==i&&!app.cut.Checked&&app.output.Contains("G0 Z")&&!app.output.Contains("Z-")&&app.pts.Count>1,"wizard dry demo "+i);}
 app.ApplyWizard(3,1,false);Need(app.output==""&&!app.save.Enabled&&!app.cut.Checked,"wizard blank");
 app.materials.SelectedIndex=app.materialKeys.IndexOf("Aluminum");Need(MaterialKey(app.records[app.SelectedRecord()][1])=="Aluminum"&&app.feed.Value>0&&!app.cut.Enabled,"aluminum");
 FreeCamKernel.Test();var firstStep=app.step.Value;app.materials.SelectedIndex=app.materialKeys.IndexOf("Softwood");Need(MaterialKey(app.records[app.SelectedRecord()][1])=="Softwood"&&app.step.Value!=firstStep,"wood step");
 app.tools.SelectedIndex=1;Need(app.diam.Value==3.175M&&!app.approved.Enabled,"tool selection");
 app.cut.Checked=true;bool blocked=false;try{app.Contour();}catch{blocked=true;}Need(blocked,"demo cannot cut");app.cut.Checked=false;
 app.ApplyWizard(0,1,true);app.width.Value=80;app.TextPath();
 app.Show();app.Refresh();Application.DoEvents();var originalSize=app.Size;app.Size=new Size(880,700);app.PerformLayout();Application.DoEvents();foreach(Control cmd in app.headerCommands.Controls)Need(app.headerCommands.ClientRectangle.Contains(cmd.Bounds),"toolbar command fits: "+cmd.Text);Need(app.save.Parent.Controls.Cast<Control>().All(c=>app.save.Parent.ClientRectangle.Contains(c.Bounds)),"preview and file generation controls fit");Need(app.versionButton.Height==app.updateCheck.Height&&app.versionButton.Top==app.updateCheck.Top,"matching update button heights and alignment");Need(app.sideScroll.MaximumOffset>0,"scrolling available");app.sideScroll.ScrollTo(app.sideScroll.MaximumOffset);Application.DoEvents();Need(app.sideScroll.Offset>0&&Math.Abs(app.sideScroll.Offset-app.sideScroll.MaximumOffset)<=2,"dark scrollbar reaches bottom");app.sideScroll.ScrollTo(0);Application.DoEvents();Need(app.sideScroll.Offset==0,"dark scrollbar returns to top");app.Size=originalSize;app.PerformLayout();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-"+label+".png"));}
 app.SetUpdateStatus(new Version(InstalledVersion.Major,InstalledVersion.Minor,InstalledVersion.Build+1),app.L("Novità di esempio\n• Miglioramenti al controllo versioni","Example release notes\n• Improved version checks"),true,false);app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"updates-"+label+".png"));}app.SetUpdateStatus(null,null,false,true);
  app.words.Text="B";app.width.Value=60;app.TextPath();Need(app.lastLoops==3,"B rings "+app.lastLoops);
 string fontPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"arial.ttf");if(File.Exists(fontPath)){app.UsePersonalFont(fontPath);app.TextPath();Need(app.output!=""&&app.fonts.Text.StartsWith("File · "),"Private TTF font generates toolpath");app.fonts.SelectedItem="Arial";app.TextPath();}

 if(args.Contains("--sample"))File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"B-dry.nc"),app.output);app.loops.SelectedIndex=2;app.TextPath();Need(app.lastLoops==2,"B holes");
 app.loops.SelectedIndex=1;app.TextPath();Need(app.lastLoops==1,"B outer");
 app.words.Text="O";app.diam.Value=1;app.strategy.SelectedIndex=1;app.TextPath();Need(Math.Abs(app.x1-59.5)<.05,"inside O "+app.x1);
 app.strategy.SelectedIndex=2;app.TextPath();Need(Math.Abs(app.x0+.5)<.05,"outside O "+app.x0);
 app.strategy.SelectedIndex=3;app.TextPath();Need(app.pts.Count>100,"raster");app.strategy.SelectedIndex=0;app.loops.SelectedIndex=0;app.words.Text="MyMiniCNC";app.width.Value=80;app.TextPath();
 app.library=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"profile-test.tsv");
 app.records.Add(new[]{"Test","Demo","2","2","10000","0.02","55","0.23","0.1","0.3","5"});
 app.StoreRecords();app.StoreRecords();var saved=File.ReadAllLines(app.library);Need(saved.Length==1,"save");
 File.Delete(app.library);Directory.Delete(Path.GetDirectoryName(app.library));app.records[app.builtInCount]=saved[0].Split('\t');app.RefreshTools(app.builtInCount);Need(app.feed.Value==400&&app.diam.Value==2&&app.plunge.Value==55,"load");app.SelectRecord(1);
 var typed=ToolRecord("V bit test","PCB",new[]{3.175M,1M,10000M,.01M,50M,.12M,.05M,.25M,5M},app.NextToolId(),"Vbit",3.175M,.12M,15M);
 Need(ValidToolRecord(typed)&&ToolType(typed)=="Vbit"&&ToolId(typed)>0&&ToolNumber(typed,14)==.12M,"typed tool record");
 var ball=ToolRecord("Ball test","Other",new[]{2M,2M,10000M,.01M,50M,.1M,.1M,.25M,5M},app.NextToolId(),"Ball",2M,0,90,3.175M,1M);Need(ball.Length==18&&ValidToolRecord(ball)&&ToolNumber(ball,16)==3.175M&&!ToolRealXY(ToolType(ball)),"v3 ball geometry and cut gate");var badBall=(string[])ball.Clone();badBall[17]="0.1";Need(!ValidToolRecord(badBall),"wrong ball radius rejected");
 ball[11]=(ToolId(typed)+1).ToString(ci);app.records.Add(typed);app.records.Add(ball);Directory.CreateDirectory(Path.GetDirectoryName(app.library));string previousFile=Path.Combine(Path.GetDirectoryName(app.library),"tools-v2.tsv");File.WriteAllText(previousFile,string.Join("\t",typed));app.StoreRecords();var data=File.ReadAllLines(app.library);Need(data.Length==3&&data[1].Split('\t').SequenceEqual(typed)&&data[2].Split('\t').SequenceEqual(ball),"v3 persisted with legacy and v2");Need(File.ReadAllText(previousFile)==string.Join("\t",typed),"migration preserves legacy file");app.SelectRecord(app.records.Count-1);Need(!app.approved.Enabled&&!app.cut.Enabled,"unsupported ball geometry does not enable cutting");app.records.RemoveAt(app.records.Count-1);File.Delete(previousFile);File.Delete(app.library);Directory.Delete(Path.GetDirectoryName(app.library));app.SelectRecord(app.records.Count-1);Need(app.freeVbit.Checked&&app.freeTip.Value==.12M&&app.freeAngle.Value==15M&&app.freeBody.Value==3.175M,"V-bit geometry restored");app.records.RemoveAt(app.records.Count-1);app.SelectRecord(1);
 app.words.Text="O";app.strategy.SelectedIndex=0;app.loops.SelectedIndex=0;app.width.Value=80;app.lockAspect.Checked=false;app.engravingHeight.Value=20;app.TextPath();Need(Math.Abs(app.x1-80)<.05&&Math.Abs(app.y1-20)<.05,"independent engraving dimensions");app.lockAspect.Checked=true;app.Manage();
 app.SelectRecord(0);app.ResetPath();app.Board(Example);Need(app.pts.Count>15,"pcb");
 app.operation.SelectedIndex=2;app.cut.Checked=false;app.workOrigin.SelectedIndex=0;app.Board(Example);var boardZero=app.output;var oldMargin=app.freeMargin.Value;app.freeMargin.Value=oldMargin+2;app.Board(Example);Need(app.output==boardZero,"FREE PCB nominal zero independent of path margin");app.freeMargin.Value=oldMargin;app.workOrigin.SelectedIndex=6;app.Board(Example);Need(app.output!=boardZero&&app.lastOriginWidth>0&&app.lastOriginHeight>0,"FREE PCB geometric centre");app.workOrigin.SelectedIndex=0;
 app.operation.SelectedIndex=2;app.freeVbit.Checked=false;app.diam.Value=.3M;app.depth.Value=.1M;
 app.Board("%FSLAX46Y46*%%MOMM*%%LPD*%%ADD10C,1*%D10*%TO.N,A*%X0Y-2000000D03*%TO.N,B*%X1200000D03*M02*");
 Need(app.freeGapRings.Count>0&&app.pts.Count==0&&app.output==""&&!app.save.Enabled,"blocked free gap retained for preview");
 app.previewCamera.ZoomAt(4,new PointF(app.canvas.Width/2f,app.canvas.Height/2f),app.canvas.ClientSize);app.Refresh();Application.DoEvents();
 using(var plot=new Bitmap(app.canvas.Width,app.canvas.Height)){app.canvas.DrawToBitmap(plot,new Rectangle(Point.Empty,plot.Size));bool redVisible=false;for(int yy=48;yy<plot.Height&&!redVisible;yy++)for(int xx=0;xx<plot.Width;xx++){var c=plot.GetPixel(xx,yy);if(c.R>180&&c.G<110&&c.B<120){redVisible=true;break;}}Need(redVisible,"Red clearance region visible after zoom");}
 using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-pcb-gap-"+label+".png"));}
 app.diam.Value=.08M;app.FreePreviewNow(true);Need(app.freeGapRings.Count==0&&app.save.Enabled,"smaller cutter clears red gap");Need(app.PreviewCutColor().ToArgb()==Color.FromArgb(65,216,128).ToArgb(),"PCB path color is green");
 app.operation.SelectedIndex=3;app.offset.SelectedIndex=1;app.Contour();Need(app.x1==79.5,"inside");app.offset.SelectedIndex=2;app.Contour();Need(app.x0==-.5,"outside");
 app.shape.SelectedIndex=1;app.Contour();Need(app.pts.Count>100,"circle");
 string logo="<svg xmlns='http://www.w3.org/2000/svg' width='40mm' height='20mm' viewBox='0 0 40 20'><path d='M1 2 L20 2 L20 12'/><circle cx='30' cy='10' r='5'/></svg>";
 var logoPaths=SimpleSvg.Svg(logo);Need(logoPaths.Count==2&&logoPaths[0].First()!=logoPaths[0].Last()&&logoPaths[1].First()==logoPaths[1].Last(),"SVG open and closed paths preserved");
 app.shape.SelectedIndex=2;app.svgLogo=logoPaths;app.width.Value=40;app.offset.SelectedIndex=0;app.Contour();Need(app.output!=""&&app.pts.Count>4,"SVG logo centerline generated");
 bool blockedLogo=false;try{LogoPaths(logoPaths,40,1,1);}catch{blockedLogo=true;}Need(blockedLogo,"SVG offsets reject open and mixed paths");
 var closedLogo=logoPaths.Skip(1).ToList();var inLogo=LogoPaths(closedLogo,10,1,1);var outLogo=LogoPaths(closedLogo,10,2,1);Need(inLogo[0].Min(q=>q.X)>.4&&outLogo[0].Min(q=>q.X)<-.4,"SVG closed inside/outside offset");app.shape.SelectedIndex=1;app.offset.SelectedIndex=0;app.Contour();
 app.width.Value=70;Need(app.output==""&&!app.save.Enabled,"edit immediately invalidates previous file");app.FreePreviewNow(true);Need(app.output!=""&&app.save.Enabled,"manual contour preview");
 app.shape.SelectedIndex=0;app.offset.SelectedIndex=2;app.width.Value=20;app.high.Value=10;app.diam.Value=1;app.freeVbit.Checked=false;
 for(int oi=0;oi<7;oi++){app.workOrigin.SelectedIndex=oi;app.Contour();var anchor=OriginFrame.Anchor(oi,20,10);Need(Math.Abs(app.x0-(-.5-anchor.X))<.002&&Math.Abs(app.y0-(-.5-anchor.Y))<.002&&Math.Abs(app.x1-(20.5-anchor.X))<.002&&Math.Abs(app.y1-(10.5-anchor.Y))<.002&&app.output.Replace("\r\n","\n").EndsWith("M5\nM30\n"),"Seven G54 origins with uncompensated nominal rectangle");}
 app.workOrigin.SelectedIndex=0;app.FreeAutoExternal(new List<List<PointF>>{new List<PointF>{new PointF(1,2),new PointF(6,7)}});app.FreePreviewNow(true);Need(app.x1==6&&app.y1==7&&app.output.Contains("G1 X6 Y7"),"cached vector preview");
 app.depth.Value=.2M;app.FreePreviewNow(false);Need(app.x1==6&&app.output!=""&&!app.output.Contains("Z-"),"cached external geometry remains dry on parameter change");
 ImageTraceKernel.SelfTest();Holding2D.SelfTest();
 app.operation.SelectedIndex=1;app.width.Value=40;app.diam.Value=1;app.lockAspect.Checked=true;
 app.imageSource=new Bitmap(40,20,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
 using(var gg=Graphics.FromImage(app.imageSource)){gg.Clear(Color.White);gg.FillRectangle(Brushes.Black,5,3,20,14);gg.FillRectangle(Brushes.White,10,7,10,6);}
 app.FreeAutoStart(1);app.TraceVisibility();app.FreePreviewNow(true);Need(app.output==""&&!app.save.Enabled&&app.traceMask!=null&&app.traceOutline.Count==2,"Trace preparation cannot export");app.ImportTrace();Need(app.traceImported&&app.traceMask==null&&app.output!=""&&app.traceOutline.Count==2&&app.lastOriginWidth==40&&app.lastOriginHeight==20,"image vector trace nominal frame");
 for(int oi=0;oi<7;oi++){app.workOrigin.SelectedIndex=oi;app.FreePreviewNow(true);var anchor=OriginFrame.Anchor(oi,40,20);Need(app.output.Contains("G54")&&Math.Abs(app.lastOriginWidth-40)<.001&&app.pts.Any(p=>Math.Abs(p.x-(5-anchor.X))<.002),"trace G54 nominal image");}
 app.EditTrace();Need(app.output==""&&!app.save.Enabled&&app.traceMask!=null,"edit reopens artwork without export");app.traceHigh.Value=100;Need(app.output==""&&!app.save.Enabled,"trace edit invalidates export");
 app.FreePreviewNow(true);Need(!app.save.Enabled,"Trace still requires explicit import");app.ImportTrace();Need(app.save.Enabled&&app.traceMask==null&&!app.output.Contains("M3 S"),"imported trace dry run only vectors");
 app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("preview-trace-"+label+".png");}
 var traceSize=app.Size;app.Size=new Size(880,700);app.PerformLayout();Application.DoEvents();
 app.EditTrace();app.side.ScrollControlIntoView(app.traceInfo);Application.DoEvents();app.Refresh();
 using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("preview-trace-controls-"+label+".png");}
 app.ImportTrace();app.sideScroll.ScrollTo(0);app.Size=traceSize;app.PerformLayout();Application.DoEvents();
 app.freeHolding=new Holding2D{Mode=4};app.freeHolding.Boxes.Add(new[]{0M,0M,20M,8M,4M,6M});app.ResetPath();app.FreePreviewNow(true);Need(!app.save.Enabled&&app.freeHoldingHit,"Declared clamp blocks image vector toolpath");app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("preview-holding-"+label+".png");}app.freeHolding=new Holding2D();app.FreePreviewNow(true);Need(app.save.Enabled,"Removing explicit envelope regenerates trace");
 app.SelectRecord(app.builtInCount);app.depth.Value=.23M;app.step.Value=.1M;app.approved.Checked=true;app.cut.Checked=true;app.FreePreviewNow(true);
 Need(app.output.Contains("Z-0.1")&&app.output.Contains("Z-0.23")&&VerifyCycle(app.output,true,F((double)app.safe.Value),app.rpm.Value),"trace real cut verified spindle cycle and pass depths");
 app.cut.Checked=false;app.approved.Checked=false;app.traceFilter.SelectedIndex=1;app.FreePreviewNow(true);Need(app.output!=""&&app.traceMask==null&&app.traceImported,"filtered imported path without preparation overlay");app.workOrigin.SelectedIndex=0;
 app.ClearImage();app.imageSource=new Bitmap(80,80,System.Drawing.Imaging.PixelFormat.Format32bppArgb);using(var gg=Graphics.FromImage(app.imageSource))gg.Clear(Color.White);for(int yy=4;yy<65;yy++){int inset=yy<25?0:(yy-25)/2;for(int xx=20+inset;xx<60-inset;xx++)app.imageSource.SetPixel(xx,yy,Color.Black);}
 app.width.Value=20;app.traceFilter.SelectedIndex=0;app.TraceVisibility();app.FreeAutoStart(1);app.ImportTrace();Need(app.save.Enabled&&app.pts.Zip(app.pts.Skip(1),(a1,b1)=>!b1.rapid&&Math.Abs(a1.x-b1.x)>.5&&Math.Abs(a1.y-b1.y)>.5).Any(v=>v),"Smoothed logo toolpath has real diagonal moves");app.Refresh();Application.DoEvents();using(var shot=new Bitmap(app.Width,app.Height)){app.DrawToBitmap(shot,new Rectangle(Point.Empty,app.Size));shot.Save("preview-trace-diagonal-"+label+".png");}
 app.FreeAutoStop();app.width.Value=80;
 app.operation.SelectedIndex=0;app.SelectRecord(app.builtInCount);app.rpm.Value=10000;app.chip.Value=.02M;Need(app.feed.Value==400,"rate");app.depth.Value=.23M;app.approved.Checked=true;app.cut.Checked=true;app.TextPath();Need(app.output.Contains("Z-0.23"),"passes");Need(app.output.Contains("Z-0.1"),"cut");
 Need(app.output.Replace("\r\n","\n").Contains("G0 Z5\nM3 S10000\nG4 P10\n")&&app.output.Replace("\r\n","\n").EndsWith("G0 Z5\nM5\nM30\n"),"real spindle cycle");
 Need(!VerifyCycle(app.output.Replace("G4 P10","G4 P2"),true,"5",10000M),"short spindle dwell rejected");
 Need(!VerifyCycle(app.output.Replace("G0 Z5","G0 Z4"),true,"5",10000M),"wrong clearance rejected");
 Need(!VerifyCycle(app.output.Replace("M5\nM30","M5\nG0 X0 Y0\nM30").Replace("M5\r\nM30","M5\r\nG0 X0 Y0\r\nM30"),true,"5",10000M),"movement after spindle stop rejected");
 app.cut.Checked=false;app.TextPath();Need(app.freePlannedDepths.Count>0&&app.freePlannedDepths.SelectMany(q=>q).Min(q=>q.z)<0,"Dry file and theoretical depth preview separate");app.freePreviewXYZ=true;app.canvas.Invalidate();Application.DoEvents();app.freePreviewXYZ=false;Need(!app.output.Contains("M3 S")&&!app.output.Contains("G4 P")&&!app.output.Contains("Z-")&&app.output.Replace("\r\n","\n").EndsWith("M5\nM30\n"),"dry spindle off and stop in place");
 bool reject=false;try{app.Parse("G21 G90\nG2 X1");}catch{reject=true;}Need(reject,"arc");
 app.Parse("G21 G90\nG0 X2 Y3\nG1 X50 Y20");Need(app.x1==50&&app.y1==20,"bounds");
 return 0;}
 Application.Run(app);return 0;}}
 catch(Exception ex){if(test)File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-error.txt"),ex.ToString());else MessageBox.Show(ex.Message);return 1;}}
}



