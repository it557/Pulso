using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Xml.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

partial class Pulso {
    [StructLayout(LayoutKind.Sequential)]
    struct Supply {
        public byte ac, flags, percent, saver;
        public int remaining, total;
    }
    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out Supply s);
    [DllImport("user32.dll")]
    static extern IntPtr RegisterPowerSettingNotification(IntPtr window,ref Guid setting,int flags);
    [DllImport("user32.dll")]
    static extern bool UnregisterPowerSettingNotification(IntPtr registration);
    IntPtr subscription;
    bool running, cached;
    Panel ring;
    int charge=-1;
    string planLabel;
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        var id=new Guid("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");
        subscription=RegisterPowerSettingNotification(Handle,ref id,0);
        if(running)monitor.Enabled=subscription==IntPtr.Zero;
    }
    protected override void OnHandleDestroyed(EventArgs e){
        if(subscription!=IntPtr.Zero)UnregisterPowerSettingNotification(subscription);
        subscription=IntPtr.Zero;
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(running && m.Msg==0x218 && (m.WParam.ToInt32()==0x8013 || m.WParam.ToInt32()==10 || m.WParam.ToInt32()==18))
            UpdateCharge(true);
    }
    void PaintGauge(object sender,PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int n=Math.Max(0,charge);
        using(var track=new Pen(Color.FromArgb(52,68,93),10))
        using(var fill=new Pen(n<20?Color.Salmon:mint,10))
        using(var marker=new Pen(Color.Gold,3)){
            for(int i=0;i<50;i++)g.DrawArc(i*2<n?fill:track,10,10,118,118,136+i*5.4f,4.2f);
            if(enabled){
                double a=(135+limit*2.7)*Math.PI/180;
                g.DrawLine(marker,69+(float)Math.Cos(a)*50,69+(float)Math.Sin(a)*50,69+(float)Math.Cos(a)*67,69+(float)Math.Sin(a)*67);
            }
        }
    }
    Panel battery;
    Label level, source, health, firmware, notice;
    Button batteryButton;
    NumericUpDown threshold;
    CheckBox enabledAlert;
    Timer monitor = new Timer { Interval=15000 };
    bool alerted, loading;
    int limit;
    bool enabled;
    static bool ShouldNotify(bool enabled, int limit, int percent, bool plugged, ref bool sent) {
        if(!enabled || !plugged || percent<limit) sent=false;
        if(!enabled || !plugged || percent<limit || percent>100 || sent) return false;
        sent=true;
        return true;
    }
    void UpdateCharge(bool notify) {
        Supply s;
        bool ok=GetSystemPowerStatus(out s) && (s.flags==255 || (s.flags&128)==0) && s.percent<=100;
        string percent=ok?s.percent+" %":"Sin datos";
        batteryButton.Text="Batería   "+percent;
        int next=ok?s.percent:-1;
        if(next!=charge){charge=next;ring.Invalidate();}
        active.Text=planLabel+"    /    "+(s.ac==1?"Corriente":s.ac==0?"Batería":"Sin datos");
        level.Text=percent;
        source.Text=!ok?"Batería sin datos":s.ac==1?(s.flags!=255 && (s.flags&8)!=0?"Cargando":"Conectado a corriente"):s.ac==0?"En batería":"Alimentación desconocida";
        if(notify && ok && s.ac!=255 && ShouldNotify(enabled,limit,s.percent,s.ac==1,ref alerted)){
            System.Media.SystemSounds.Exclamation.Play();
            MessageBox.Show("Batería al "+percent+". Desconecta el cargador si quieres detener la carga.","Pulso · Aviso de batería",MessageBoxButtons.OK,MessageBoxIcon.Information,MessageBoxDefaultButton.Button1,MessageBoxOptions.DefaultDesktopOnly);
        }
    }
    static string Report(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xml");
        try {
            Power("/batteryreport /xml /output \""+file+"\"");
            var doc=XDocument.Load(file);
            var results=doc.Descendants().Where(x=>x.Name.LocalName=="Battery").Select(x=>{
                Func<string,long> get=k=>{
                    long n;
                    return long.TryParse((string)x.Elements().FirstOrDefault(y=>y.Name.LocalName==k),out n)&&n>=0&&n<uint.MaxValue?n:-1;
                };
                long design=get("DesignCapacity"), full=get("FullChargeCapacity"), cycles=get("CycleCount");
                string unit=get("RelativeCapacity")==0?" mWh":" unidades";
                Func<long,string> fmt=n=>n>0?n.ToString("N0")+unit:"Sin datos";
                return "Diseño     "+fmt(design)+"\nCarga completa     "+fmt(full)+"\nCiclos     "+(cycles>=0?cycles.ToString():"Sin datos")+
                    "\nDesgaste estimado     "+(design>0&&full>0?Math.Max(0,100-100.0*full/design).ToString("F1")+" %":"Sin datos");
            }).ToArray();
            return results.Length==0?"Windows no informa de baterías.":string.Join("\n\n",results);
        } catch {return "Informe de batería no disponible.";}
        finally {try {File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    static string Detect(){
        if(!model.ToUpperInvariant().Contains("HP") && !Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","SystemManufacturer","")).StartsWith("HP"))
            return "Sin detector para esta marca. Consulta las opciones de carga del fabricante.";
        try {
            bool adaptive=false;
            using(var q=new ManagementObjectSearcher(@"root\HP\InstrumentedBIOS","SELECT Name,Value FROM HP_BIOSSetting")){
                q.Options.Timeout=TimeSpan.FromSeconds(6);
                using(var all=q.Get())foreach(ManagementObject row in all){
                    string name=Convert.ToString(row["Name"]).ToLowerInvariant();
                    string value=Convert.ToString(row["Value"]);
                    if(name.Contains("adaptive battery")) adaptive=true;
                    if(name.Contains("battery health manager")||name.Contains("charge limit")||name.Contains("charge threshold"))
                        return "Posible control en BIOS HP · "+row["Name"]+"\n"+value;
                }
            }
            return (adaptive?"Protección adaptativa detectada. ":"")+"No se detectó un límite fijo en la BIOS HP.";
        } catch {return "BIOS HP sin acceso. Para comprobar sus opciones, abre Pulso como administrador.";}
    }
    async void RefreshReport(){
        if(loading)return;
        loading=true;
        health.Text="Consultando Windows…";
        firmware.Text="Consultando firmware…";
        var check=Task.Run(()=>Detect());
        string data=await Task.Run(()=>Report());
        if(!IsDisposed) health.Text=data;
        string result=await check;
        if(!IsDisposed) firmware.Text=result;
        cached=true;loading=false;
    }
    void SetupBattery(){
        batteryButton=B(this,"Batería",553,68,152,()=>Page(1));
        battery=new Panel{Bounds=new Rectangle(28,110,948,575),BackColor=bg,Visible=false};
        Controls.Add(battery);battery.BringToFront();
        var left=new Panel{Bounds=new Rectangle(2,4,451,522),BackColor=panel};
        var right=new Panel{Bounds=new Rectangle(469,4,473,522),BackColor=panel};
        battery.Controls.AddRange(new Control[]{left,right});
        L(left,"Batería",24,16,400,44,18,true);
        ring=new Panel{Bounds=new Rectangle(20,66,140,140)};
        ring.Paint+=PaintGauge;left.Controls.Add(ring);
        level=L(ring,"",19,49,100,42,18,true);level.TextAlign=ContentAlignment.MiddleCenter;
        source=L(left,"",175,92,265,36,14,true);source.ForeColor=mint;
        L(left,"La marca dorada indica el umbral del aviso.",175,132,260,55);
        health=L(left,"",26,214,402,149,13,true);health.AutoEllipsis=true;
        B(left,"Actualizar informe",26,374,200,RefreshReport).BackColor=bg;
        L(left,"Estimación basada en las capacidades que informa Windows. El firmware puede ajustar estos valores.",26,430,395,76);
        L(right,"Aviso de carga",24,16,425,44,18,true);
        enabledAlert=new CheckBox{Text="Avisarme al alcanzar el umbral",Bounds=new Rectangle(26,74,410,36)};
        right.Controls.Add(enabledAlert);
        threshold=N(right,26,125,100);threshold.Minimum=1;
        string saved=LoadText("perfil-alerta");
        int setting;
        if(!int.TryParse(saved,out setting)||setting==0||setting>100||setting< -100)setting=80;
        enabledAlert.Checked=enabled=setting>0;
        threshold.Value=limit=Math.Abs(setting);
        L(right,"%",163,122,42,33,13,true);
        Highlight(B(right,"Guardar aviso",220,117,220,()=>{
            int n=(int)threshold.Value;
            Save("perfil-alerta",(enabledAlert.Checked?n:-n).ToString());
            limit=n;enabled=enabledAlert.Checked;alerted=false;
            SetNotice();ring.Invalidate();UpdateCharge(true);
        }),true);
        notice=L(right,"",26,170,418,45,11,true);notice.ForeColor=mint;SetNotice();
        L(right,"Deja Pulso abierto o minimizado. El aviso te recuerda desconectar el cargador. La carga continúa hasta que lo desconectes.",26,218,413,90,11);
        L(right,"Control de carga del fabricante",26,334,420,38,13,true);
        firmware=L(right,"",26,375,410,123,11);
        L(battery,"Windows informa de los cambios de carga. El informe se conserva hasta que cierres Pulso.",5,532,924,36);
        UpdateCharge(false);
        monitor.Tick+=delegate{UpdateCharge(true);};
        FormClosed+=delegate{monitor.Dispose();};
        if(!Environment.GetCommandLineArgs().Contains("--test"))Shown+=delegate{running=true;monitor.Enabled=subscription==IntPtr.Zero;UpdateCharge(true);};
    }
    void SetNotice(){notice.Text=enabled?"Aviso activo al "+limit+" %":"Aviso desactivado";}
    void TestBattery(){
        bool sent=false;
        if(ShouldNotify(true,80,79,true,ref sent)||!ShouldNotify(true,80,80,true,ref sent)||
           ShouldNotify(true,80,81,true,ref sent)||ShouldNotify(true,80,90,false,ref sent)||
           !ShouldNotify(true,80,85,true,ref sent)||ShouldNotify(false,80,85,true,ref sent))throw new Exception("Aviso");
        if(subscription==IntPtr.Zero)throw new Exception("Registro de batería");
        Page(1,false);health.Text=Report();firmware.Text=Detect();
        File.WriteAllText("battery-test.txt",health.Text+"\n"+firmware.Text);
    }
}





