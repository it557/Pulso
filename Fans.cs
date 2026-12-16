using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Collections.Generic;
using Microsoft.Win32;

partial class Pulso {
    static readonly int[] standard={30,45,53,58,62};
    static readonly string board=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","BaseBoardProduct",""));
    const string legacy="HP Pavilion 17-ab240nd", slotA="Pulso 87B2 A",slotB="Pulso 87B2 B";
    static string ConfigPath(string name){return Path.Combine(Path.GetDirectoryName(nb),"Configs",name+".xml");}
    static XElement Baseline(){
        if(board!="87B2" || model!="HP Pavilion Gaming Laptop 15-ec1xxx" || nb==null)
            throw new Exception("Sin adaptador validado para esta placa.");
        byte[] raw=File.ReadAllBytes(ConfigPath(legacy));
        using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(raw)).Replace("-","")!="5263BB78A40852E32C94132498AF53D7018C7BE64D008F0D2B11A1E4FCDD0188")
                throw new Exception("Configuración de origen desconocida.");
        return XElement.Load(new MemoryStream(raw));
    }
    static bool ValidPoints(int[] t){
        return t.Length==5 && t[0]>=20 && t[4]<=62 && Enumerable.Range(1,4).All(i=>t[i]-t[i-1]>=3);
    }
    static XElement MakeCurve(XElement xml,int[] t,int[] v){
        if(!ValidPoints(t)||v.Length!=5||v.Any(x=>x<0||x>100)||v[4]!=100||!v.SequenceEqual(v.OrderBy(x=>x)))
            throw new Exception("Revisa la curva.");
        var list=xml.Descendants("TemperatureThresholds").Single();
        var original=list.Elements().Select(x=>new[]{(int)x.Element("UpThreshold"),(int)x.Element("DownThreshold"),(int)x.Element("FanSpeed")}).OrderBy(x=>x[0]).ToArray();
        list.RemoveNodes();
        // Keep the installed minimum at each step and retain its cooling hysteresis.
        int last=-1,previousDown=-1;
        foreach(int up in original.Select(x=>x[0]).Concat(t).Concat(new[]{62}).Distinct().OrderBy(x=>x)){
            var floor=original.Last(x=>x[0]<=up);
            int speed=Math.Max(floor[2],Enumerable.Range(0,5).Where(i=>t[i]<=up).Select(i=>v[i]).DefaultIfEmpty(0).Max());
            if(up==62)speed=100;
            if(speed==last)continue;
            int down=up==0?0:Math.Min(up-4,original.First(x=>x[0]>=up)[1]);
            if(floor[0]==up)down=Math.Min(down,floor[1]);
            down=Math.Max(0,Math.Max(previousDown+1,down));
            list.Add(new XElement("TemperatureThreshold",new XElement("UpThreshold",up),new XElement("DownThreshold",down),new XElement("FanSpeed",speed)));
            previousDown=down;last=speed;
            if(speed==100)break;
        }
        int upper=100;
        foreach(var point in list.Elements().Reverse()){
            var down=point.Element("DownThreshold");
            int up=(int)point.Element("UpThreshold");
            int ceiling=original.First(x=>x[0]>=up)[1];
            upper=Math.Min(upper-1,Math.Min(ceiling,(int)down));
            down.Value=upper.ToString();
        }
        xml.SetElementValue("Author","Pulso 87B2 · experimental");
        return xml;
    }
    static string Part(string s,string key){
        return Regex.Match(s,@"(?im)^"+Regex.Escape(key)+@"[ \t]*:[ \t]*([^\r\n]+)").Groups[1].Value.Trim();
    }
    static string Live(){return Run(nb,"status -a");}
    static string Current(string s){return Part(s,"Selected config name");}
    static bool Ours(string name){return name==slotA||name==slotB;}
    static bool Ready(string s){
        return Part(s,"Service enabled")=="True" && Part(s,"Read-only")=="False" &&
            Part(s,"Auto control enabled")=="True" && Part(s,"Critical mode enabled")=="False" &&
            Part(s,"Fan speed steps")=="32" && Regex.Matches(s,"Fan display name").Count==1;
    }
    static bool OwnedFile(string name){
        var file=ConfigPath(name);
        if(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
        var xml=XElement.Load(file);
        if((string)xml.Element("Author")!="Pulso 87B2 · experimental")return false;
        var reference=Baseline();reference.SetElementValue("Author",(string)xml.Element("Author"));
        xml.Descendants("TemperatureThresholds").Single().ReplaceWith(new XElement(reference.Descendants("TemperatureThresholds").Single()));
        return XNode.DeepEquals(xml,reference);
    }
    static void SwitchFan(string name){
        if(name!=legacy&&!Ours(name))throw new Exception("Nombre de perfil desconocido.");
        Run(nb,"config -a \""+name+"\"");
        for(int i=0;i<5;i++){
            System.Threading.Thread.Sleep(300);
            string s=Live();
            if(Current(s)==name&&Part(s,"Auto control enabled")=="True"&&Part(s,"Service enabled")=="True"&&Part(s,"Read-only")=="False")return;
        }
        throw new Exception("El servicio no confirmó la curva.");
    }
    static void InstallCurve(int[] t,int[] v){
        var xml=MakeCurve(Baseline(),t,v);
        string s=Live(),before=Current(s);
        if(!Ready(s)||(before!=legacy&&!(Ours(before)&&OwnedFile(before))))throw new Exception("El controlador cambió o no está en automático.");
        string name=before==slotA?slotB:slotA;
        string path=ConfigPath(name);
        if(File.Exists(path)&&!OwnedFile(name))throw new Exception("El archivo de destino ya existe y no pertenece a Pulso.");
        string tmp=path+"."+Guid.NewGuid()+".tmp";
        try{
            xml.Save(tmp);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        if(!XNode.DeepEquals(xml,XElement.Load(path)))throw new Exception("Error al verificar el archivo.");
        try{SwitchFan(name);}
        catch(Exception e){
            try{SwitchFan(before);}catch{throw new Exception("No se pudo confirmar la restauración. Revisa el servicio de ventilación.");}
            throw new Exception(e.Message+" Se recuperó la configuración anterior.");
        }
    }
    static bool Admin(){return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}
    static int Helper(string arg){
        try{
            if(!Admin()||!Regex.IsMatch(arg,@"^--fan=(\d{1,3},){9}\d{1,3}$"))return 1;
            var a=arg.Substring(6).Split(',').Select(int.Parse).ToArray();
            if(MessageBox.Show("Activar la curva experimental en el servicio de este HP 87B2?\n"+
                string.Join("   ",Enumerable.Range(0,5).Select(i=>a[i]+" °C / "+a[i+5]+" %"))+
                "\nSe conserva el mínimo del controlador actual y el 100 % desde 62 °C. El perfil de origen es de otro modelo. La calibración y las RPM no están verificadas. El servicio mantendrá la curva al cerrar Pulso.",
                "Pulso · Confirmar ventilación",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 2;
            InstallCurve(a.Take(5).ToArray(),a.Skip(5).ToArray());return 0;
        }catch(Exception e){MessageBox.Show(e.Message,"Ventilación");return 1;}
    }
    void SendCurve(){
        Store();
        string arg="--fan="+string.Join(",",temps.Concat(Values().Skip(10)));
        int rc;
        if(Admin())rc=Helper(arg);
        else using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,arg){UseShellExecute=true,Verb="runas"})){p.WaitForExit();rc=p.ExitCode;}
        ScanFan();
        if(rc==0)status.Text="Servicio configurado. Comprueba el objetivo y la lectura con Escanear. Las RPM no están verificadas.";
    }
    Button revert,boost;
    void BoostOnce(){
        Baseline();
        if(MessageBox.Show(this,"¿Solicitar 100 % durante 4 segundos y volver al modo automático del servicio? El perfil de referencia es de otro modelo. La lectura no mide RPM.","Prueba breve",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        string s=Live(),name=Current(s);
        if(!Ready(s)||!(name==legacy||(Ours(name)&&OwnedFile(name))))throw new Exception("No se pudo confirmar el modo automático.");
        string peak="";
        info.Text="Prueba de cuatro segundos en curso…";info.Refresh();
        try{
            Run(nb,"set -f 0 -s 100");
            System.Threading.Thread.Sleep(4000);
            peak=Live();
        }finally{
            bool restored=false;
            for(int i=0;i<3&&!restored;i++)try{
                Run(nb,"set -f 0 -a");System.Threading.Thread.Sleep(700);
                restored=Part(Live(),"Auto control enabled")=="True";
            }catch{}
            ScanFan();
            if(!restored)throw new Exception("No se confirmó el retorno a automático. Comprueba el servicio de ventilación.");
        }
        status.Text="Lectura del servicio  ·  Antes "+Part(s,"Current fan speed")+" %   /   Durante "+Part(peak,"Current fan speed")+" %   ·   Automático restaurado";
    }
    void RevertFan(){
        if(MessageBox.Show("¿Restaurar el perfil previo "+legacy+" del servicio? Es un perfil de otro modelo. Esto no devuelve el control a la BIOS.","Pulso",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Baseline();
        if(!Ours(Current(Live())))throw new Exception("La configuración cambió.");
        try{SwitchFan(legacy);}finally{ScanFan();}
    }
    void ScanFan(){
        boost.Enabled=export.Enabled=revert.Enabled=false;
        info.ForeColor=Color.FromArgb(255,195,122);
        info.Text="Solo edición. No se detectó el servicio de ventilación.";
        if(nb==null)return;
        try{
            string s=Live(),name=Current(s);
            if(name=="")return;
            info.Text="Solo edición · "+name;
            Baseline();
            revert.Enabled=Ours(name);
            boost.Enabled=export.Enabled=Ready(s)&&(name==legacy||(Ours(name)&&OwnedFile(name)));
            info.Text=(Ours(name)?"Pulso activo · "+name.Substring(name.Length-1):name)+"   ·   "+Part(s,"Temperature")+" °C\nObjetivo "+Part(s,"Target fan speed")+" %   /   Lectura "+Part(s,"Current fan speed")+" %";
            if(Ours(name)&&export.Enabled)info.ForeColor=mint;
        }catch(Exception e){info.Text="Solo edición · "+e.Message;}
    }

    class Chart : Panel {public Chart(){DoubleBuffered=true;}}
    int drag=-1;
    Label[] marks=new Label[5];
    int X(int t){return 45+(t-20)*(graph.Width-65)/50;}
    int Y(int v){return 13+(100-v)*(graph.Height-42)/100;}
    void DrawFan(object sender,PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var font=new Font("Segoe UI",8))
        using(var pen=new Pen(tabs[profile].BackColor,2)){
            for(int i=0;i<=100;i+=25){
                g.DrawLine(Pens.DarkSlateGray,X(20),Y(i),X(70),Y(i));
                g.DrawString(i+"%",font,Brushes.LightSteelBlue,2,Y(i)-8);
            }
            for(int t=20;t<=70;t+=10)g.DrawString(t+"°",font,Brushes.LightSteelBlue,X(t)-10,Y(0)+4);
            using(var floorPen=new Pen(Color.Orange,1)){
                floorPen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
                g.DrawLine(floorPen,X(62),Y(100),X(62),Y(0));
            }
            int x=X(20),y=Y(0);
            for(int i=0;i<5;i++){
                int next=X(temps[i]),height=Y((int)fans[i].Value);
                g.DrawLine(pen,x,y,next,y);g.DrawLine(pen,next,y,next,height);
                x=next;y=height;
            }
            g.DrawLine(pen,x,y,X(70),y);
            for(int i=0;i<5;i++)g.FillEllipse(i==drag?Brushes.Gold:Brushes.White,X(temps[i])-5,Y((int)fans[i].Value)-5,10,10);
        }
    }
    void MoveFan(int i,int x,int y){
        int lo=i==0?20:temps[i-1]+3,hi=i==4?62:temps[i+1]-3;
        temps[i]=Math.Max(lo,Math.Min(hi,20+(int)Math.Round((x-45)*50.0/(graph.Width-65))));
        marks[i].Text=temps[i]+" °C";
        if(i<4){
            int v=Math.Max(0,Math.Min(100,100-(int)Math.Round((y-13)*100.0/(graph.Height-42))));
            fans[i].Value=v;
            for(int j=0;j<i;j++)fans[j].Value=Math.Min(fans[j].Value,v);
            for(int j=i+1;j<5;j++)fans[j].Value=Math.Max(fans[j].Value,v);
        }
        graph.Invalidate();
    }
    void SetupFan(Panel right){
        L(right,"Ventilación",15,0,180,36,14,true);
        L(right,"Arrastra los puntos  ·  °C / %",193,2,219,32,9);
        graph=new Chart{Bounds=new Rectangle(13,38,388,151),BackColor=bg,Cursor=Cursors.Cross};right.Controls.Add(graph);
        graph.Paint+=DrawFan;
        graph.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            for(int i=0;i<5;i++)if(Math.Abs(e.X-X(temps[i]))<=7 && Math.Abs(e.Y-Y((int)fans[i].Value))<=9){
                graph.Capture=true;drag=i;graph.Invalidate();break;
            }
        };
        graph.MouseMove+=(s,e)=>{if(drag>=0)MoveFan(drag,e.X,e.Y);};
        graph.MouseUp+=(s,e)=>{drag=-1;graph.Capture=false;graph.Invalidate();};
        graph.MouseCaptureChanged+=delegate{if(!graph.Capture)drag=-1;};
        for(int i=0;i<5;i++){
            marks[i]=L(right,"",16+78*i,189,76,23,9);
            fans[i]=N(right,16+78*i,213,100);fans[i].Width=68;
            fans[i].ValueChanged+=delegate{graph.Invalidate();};
        }
        fans[4].Enabled=false;
        L(right,"Objetivo en %  ·  Protección al 100 % desde 62 °C",14,244,392,30,9);
        info=L(right,"",14,272,390,68,9);
        export=B(right,"Aplicar curva",12,348,133,SendCurve);
        boost=B(right,"Probar 4 s",151,348,112,BoostOnce);boost.BackColor=bg;
        revert=B(right,"Restaurar",269,348,133,RevertFan);
        export.BackColor=revert.BackColor=bg;
    }
    Dictionary<int,int[]> live;
    int actual=-1;
    void ComparePlan(){
        if(live==null||status==null)return;
        var a=Values();
        bool same=live.All(x=>x.Value.SequenceEqual(a.Skip(x.Key*2).Take(2)));
        status.ForeColor=same&&profile==actual?mint:Color.FromArgb(255,195,122);
        status.Text=(same&&profile==actual?"CPU verificada":same?"Valores coincidentes · otro plan":"CPU sin aplicar o modificada")+"  ·  Windows (red / batería)   "+
            string.Join("   ",live.Select(x=>new[]{"Mín.","Máx.","Ahorro","Turbo","MHz"}[x.Key]+" "+string.Join("/",x.Value)));
    }
    void TestFan(){
        var t=(int[])temps.Clone();
        MoveFan(2,X(53),Y(64));
        if(temps[2]!=53||Math.Abs(fans[2].Value-64)>1)throw new Exception("Movimiento");
        temps=t;
        if(board=="87B2"&&nb!=null){
            var xml=MakeCurve(Baseline(),standard,new[]{30,45,65,85,100});
            xml.Save("test-curve.xml");
            MakeCurve(Baseline(),standard,new[]{100,100,100,100,100}).Save("test-max.xml");
        }
    }
}


