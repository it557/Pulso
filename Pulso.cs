using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using System.Globalization;
using System.Collections.Generic;

partial class Pulso : Form {
 static string home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Pulso.Datos");
 static string nb=new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles}.Select(x=>Path.Combine(Environment.GetFolderPath(x),"NoteBook FanControl","nbfc.exe")).FirstOrDefault(File.Exists);
 static string model=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","SystemProductName","")).Trim();
 static string cpu=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","")).Trim();
 const string guid=@"[a-fA-F0-9]{8}-(?:[a-fA-F0-9]{4}-){3}[a-fA-F0-9]{12}";
 static string Run(string file,string args){
 using(var p=Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage)})){
 var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
 if(!p.WaitForExit(8000)){p.Kill();throw new Exception("Tiempo agotado al ejecutar "+args);}
 if(p.ExitCode!=0)throw new Exception(args+" "+output.Result+err.Result);
 return output.Result.Trim();
 }}
 static string Power(string args){return Run(Path.Combine(Environment.SystemDirectory,"powercfg.exe"),args);}
 static string Id(string s){var m=Regex.Match(s,guid);if(!m.Success)throw new Exception("Plan desconocido");return m.Value.ToLowerInvariant();}
 static string Active(){return Id(Power("/getactivescheme"));}
 static string[] keys={"PROCTHROTTLEMIN","PROCTHROTTLEMAX","PERFEPP","PERFBOOSTMODE","PROCFREQMAX"};
 static string[] names={"Económico","Equilibrado","Rendimiento"};
 static int[][] defaults={new[]{0,0,70,50,90,100,0,0,0,0},new[]{5,5,100,90,40,65,1,1,0,0},new[]{100,10,100,100,0,30,2,1,0,0}};
 static Dictionary<int,int[]> Read(string id){
 var r=new Dictionary<int,int[]>();var data=Power("/qh "+id+" SUB_PROCESSOR");
 for(int i=0;i<5;i++){
 var m=Regex.Match(data,@"\b"+keys[i]+@"\s*\r?\n((?:(?!"+guid+@")[\s\S])*)");
 var v=Regex.Matches(m.Groups[1].Value,@"0x([0-9a-fA-F]+)").Cast<Match>().Select(x=>Convert.ToInt32(x.Groups[1].Value,16)).ToArray();
 if(v.Length>=2)r[i]=v.Skip(v.Length-2).ToArray();
 }return r;
 }
 static string path(string n){return Path.Combine(home,n.StartsWith("perfil")?n:Environment.MachineName+"-"+n);}
 static string LoadText(string n){return File.Exists(path(n))?File.ReadAllText(path(n)).Trim():"";}
 static void Save(string n,string s){if(LoadText(n)==s)return;Directory.CreateDirectory(home);File.WriteAllText(path(n),s);}
 static void Activate(string id){Power("/setactive "+Id(id));if(Active()!=id)throw new Exception("Windows no confirmó el plan.");}
 static void Apply(int profile,int[] values){
 string before=Active(),prev=LoadText("gestionado"),baseId=before==prev?Id(LoadText("original")):before;
 string copy=Guid.NewGuid().ToString();
 Power("/duplicatescheme "+baseId+" "+copy);
 try{
 Power("/changename "+copy+" \"Pulso - "+names[profile]+"\"");
 var caps=Read(copy);
 if(!caps.ContainsKey(0)||!caps.ContainsKey(1))throw new Exception("Faltan controles de CPU.");
 foreach(int i in caps.Keys)
 for(int j=0;j<2;j++)Power((j==0?"/setacvalueindex ":"/setdcvalueindex ")+copy+" SUB_PROCESSOR "+keys[i]+" "+values[2*i+j]);
 var check=Read(copy);
 foreach(int i in caps.Keys)if(!check[i].SequenceEqual(values.Skip(i*2).Take(2)))throw new Exception("Windows rechazó "+keys[i]);
 if(Active()!=before)throw new Exception("El plan cambió durante la operación.");
 Save("original",baseId);
 Activate(copy);Save("gestionado",copy);
 }catch{
 if(Active()==copy)Activate(before);
 Power("/delete "+copy);throw;
 }
 if(Regex.IsMatch(prev,"^"+guid+"$")&&prev!=baseId&&prev!=copy){
 try{if(Power("/list").Split('\n').Any(x=>x.Contains(prev)&&x.Contains("(Pulso - ")))Power("/delete "+prev);}catch(Exception e){MessageBox.Show("Queda una copia anterior. "+e.Message);}
 }
 }
 static Color bg=Color.FromArgb(15,22,34),panel=Color.FromArgb(28,40,57),mint=Color.FromArgb(89,225,192),muted=Color.FromArgb(174,193,213);
 Label L(Control parent,string s,int x,int y,int w,int h,float size=10,bool bold=false){
 var c=new Label{Text=s,Bounds=new Rectangle(x,y,w,h),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft,ForeColor=bold?Color.White:muted};parent.Controls.Add(c);return c;}
 Button B(Control p,string s,int x,int y,int w,Action action){
 var c=new Button{Text=s,Bounds=new Rectangle(x,y,w,40),BackColor=panel,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};c.FlatAppearance.BorderSize=0;
 c.Click+=delegate{try{UseWaitCursor=true;action();}catch(Exception e){MessageBox.Show(e.Message,"Pulso");}finally{UseWaitCursor=false;}};p.Controls.Add(c);return c;}
 void Highlight(Button c,bool on){c.BackColor=on?mint:panel;c.ForeColor=on?bg:Color.White;}
 NumericUpDown N(Control p,int x,int y,int max){
 var c=new NumericUpDown{Minimum=0,Maximum=max,Bounds=new Rectangle(x,y,128,30),Font=new Font("Segoe UI",12),BackColor=panel,ForeColor=Color.White,BorderStyle=BorderStyle.FixedSingle};p.Controls.Add(c);return c;}
 Button[] tabs=new Button[3];NumericUpDown[] fields=new NumericUpDown[10],fans=new NumericUpDown[5];
 Label active,info,status;Button apply,restore,export;Panel graph;int profile=1;
 int[] temps=(int[])standard.Clone();
 int[] Values(){return fields.Concat(fans).Select(x=>(int)x.Value).ToArray();}
 void SelectMode(int k,bool reset=false){
 profile=k;for(int i=0;i<3;i++)Highlight(tabs[i],i==k);tabs[k].BackColor=new[]{Color.FromArgb(146,228,154),mint,Color.FromArgb(255,182,117)}[k];
 var data=defaults[k].Concat(new[]{30,45,65,85,100}).ToArray();
 var line=LoadText("perfil"+k);
 if(!reset&&Regex.IsMatch(line,@"^\d{1,5}(,\d{1,5}){14}((,\d{1,3}){5})?$"))data=line.Split(',').Select(int.Parse).ToArray();
 temps=ValidPoints(data.Skip(15).ToArray())?data.Skip(15).ToArray():(int[])standard.Clone();
 for(int i=0;i<5;i++)marks[i].Text=temps[i]+" °C";
 graph.Invalidate();int j=0;foreach(var n in fields.Concat(fans))n.Value=Math.Min(n.Maximum,data[j++]);ComparePlan();
 }
 void Store(){
 var a=Values();if(a[0]>a[2]||a[1]>a[3])throw new Exception("El mínimo supera al máximo.");
 if(!a.Skip(10).SequenceEqual(a.Skip(10).OrderBy(x=>x))||a[14]!=100)throw new Exception("La curva debe ser ascendente y terminar en 100 %.");
 Save("perfil"+profile,string.Join(",",a.Concat(temps)));status.Text="Perfil guardado en Pulso.Datos junto al ejecutable.";
 }

 void Scan(){
 apply.Enabled=restore.Enabled=export.Enabled=false;
 string plan=Power("/getactivescheme");var caps=Read(Id(plan));
 active.Text=planLabel="ACTIVO    "+Regex.Replace(plan,@"^.*?"+guid, "").Trim(' ','(',')');
 if(battery!=null)UpdateCharge(false);
 for(int i=0;i<10;i++)fields[i].Enabled=caps.ContainsKey(i/2);
 apply.Enabled=caps.ContainsKey(0)&&caps.ContainsKey(1);
 restore.Enabled=Id(plan)==LoadText("gestionado")&&Regex.IsMatch(LoadText("original"),"^"+guid+"$");
 live=caps;actual=Array.FindIndex(names,n=>plan.IndexOf("Pulso - "+n,StringComparison.OrdinalIgnoreCase)>=0);
 ScanFan();ComparePlan();
 }
 Pulso(){
 Text="Pulso   /   Perfiles de energía";Font=new Font("Segoe UI",10);BackColor=bg;ForeColor=Color.White;ClientSize=new Size(1000,690);StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScroll=true;
 Paint+=delegate(object sender,PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var pen=new Pen(mint,3))g.DrawLines(pen,new[]{new Point(30,41),new Point(40,41),new Point(46,27),new Point(54,54),new Point(60,41),new Point(69,41)});
 };
 L(this,"PULSO",73,16,120,48,21,true).ForeColor=mint;
 L(this,model+"\n"+cpu,200,14,500,54);B(this,"Volver al original",702,22,157,()=>{if(Active()!=LoadText("gestionado"))throw new Exception("El plan cambió.");Activate(LoadText("original"));Scan();}).Name="restore";
 restore=(Button)Controls["restore"];B(this,"Escanear",869,22,103,Scan);
 active=L(this,"",30,71,940,28,11,true);
 for(int i=0;i<3;i++){int k=i;tabs[i]=B(this,names[i],30+i*316,112,308,()=>SelectMode(k));}
 Panel left=new Panel{Bounds=new Rectangle(30,172,510,400),BackColor=panel},right=new Panel{Bounds=new Rectangle(556,172,414,400),BackColor=panel};Controls.AddRange(new Control[]{left,right});
 L(left,"Procesador",20,10,205,44,16,true);L(left,"Corriente",220,17,120,34);L(left,"Batería",365,17,125,34);
 string[] labels={"Estado mínimo  %","Estado máximo  %","Preferencia ahorro  %","Turbo","Tope MHz  ·  0 libre"};
 for(int i=0;i<5;i++){L(left,labels[i],20,62+i*45,198,32,11);for(int j=0;j<2;j++)fields[2*i+j]=N(left,220+j*145,65+i*45,i==3?6:i==4?10000:100);}
 L(left,"Turbo    0 apagado   /   1 activo   /   2 agresivo\n3–6 modos avanzados según el procesador.\nLa CPU decide la frecuencia según carga, potencia y temperatura. Los porcentajes son estados de energía.",20,286,475,105);
 SetupFan(right);
 B(this,"Valores iniciales",30,590,160,()=>SelectMode(profile,true));B(this,"Guardar perfil",200,590,165,Store);
 B(this,"Planes de Windows",375,590,196,()=>Process.Start(Path.Combine(Environment.SystemDirectory,"control.exe"),"powercfg.cpl"));
 apply=B(this,"Aplicar ajustes de CPU",586,590,384,()=>{Store();Apply(profile,Values());Scan();});Highlight(apply,true);
 status=L(this,"",30,636,940,44,9);
 foreach(var f in fields)f.ValueChanged+=delegate{ComparePlan();};
 Scan();SelectMode(actual>=0?actual:1);SetupBattery();SetupTabs();
 }
 [STAThread] static void Main(string[] args){
 Application.EnableVisualStyles();
 if(args.Length==1&&args[0].StartsWith("--fan=")){Environment.ExitCode=Helper(args[0]);return;}
 if(args.Length==1&&(args[0].StartsWith("--restrict=")||args[0].StartsWith("--restore-policy="))){Environment.ExitCode=PolicyHelper(args[0]);return;}
 if(args.Contains("--test")){
 TestPolicies();
 using(var f=new Pulso()){
 var c=Read(Active());if(c.Count<2)throw new Exception();
 for(int i=0;i<3;i++){f.SelectMode(i,true);if(!f.Values().Take(10).SequenceEqual(defaults[i]))throw new Exception();}
 f.TestFan();f.SelectMode(f.actual<0?1:f.actual);
 f.ShowInTaskbar=false;f.Opacity=0;f.Show();using(var shot=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(shot,new Rectangle(0,0,f.Width,f.Height));shot.Save("preview.png");}f.TestTabs();f.Page(2);f.OpenOptimizer();while(f.fetching){Application.DoEvents();System.Threading.Thread.Sleep(30);}using(var shot=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(shot,new Rectangle(0,0,f.Width,f.Height));shot.Save("optimizar.png");}f.TestBattery();Application.DoEvents();using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,f.Width,f.Height));bmp.Save("battery-preview.png");}
 File.WriteAllText("test.txt",model+" "+f.status.Text+" "+f.info.Text);
 }return;}
 try{Application.Run(new Pulso());}catch(Exception e){MessageBox.Show(e.Message,"Pulso");}
 }
}










