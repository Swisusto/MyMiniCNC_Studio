using System;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
class Studio {
 [STAThread] static void Main(){
 string doc=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"index.html");
 if(!File.Exists(doc)){MessageBox.Show("Extract the entire ZIP first. Estrarre tutto lo ZIP.");return;}
 foreach(var folder in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.LocalApplicationData}){
 string edge=Path.Combine(Environment.GetFolderPath(folder),@"Microsoft\Edge\Application\msedge.exe");
 if(File.Exists(edge)){Process.Start(edge,"--app=\""+new Uri(doc).AbsoluteUri+"\" --window-size=1320,900");return;}}
 Process.Start(doc);
 }
}