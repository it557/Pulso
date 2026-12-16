using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Pulso {
    Button[] nav;
    Panel memory,services;
    ListView tasks;
    Label totals,detail,serviceNote;
    Button closeApp,serviceButton;
    Panel bar;
    int use;
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo {
        public uint size,load;
        public ulong total,available,page,freePage,virt,freeVirt,extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);

    void Page(int index,bool refresh=true){
        foreach(Control c in Controls)
            if(c!=battery && c!=memory && c!=services && c.Top>=110)c.Visible=index==0;
        battery.Visible=index==1;memory.Visible=index==2;services.Visible=index==3;
        for(int i=0;i<nav.Length;i++)Highlight(nav[i],index==i);
        UpdateCharge(false);
        if(!refresh)return;
        if(index==1 && !cached)RefreshReport();
        if(index==2){ShowOptimization(false);ReadMemory();}
        if(index==3)ReadService();
    }

    class Row {
        public string name;
        public long bytes,started;
        public int pid,count;
        public bool window;
    }
    static readonly Dictionary<string,string> allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"steam","Valve"},{"EpicGamesLauncher","Epic Games"},{"Battle.net","Blizzard"},{"GalaxyClient","GOG"},{"chrome","Google LLC"},{"firefox","Mozilla Corporation"},{"brave","Brave Software"},
        {"vlc","VideoLAN"},{"Spotify","Spotify"},{"Discord","Discord Inc."},
        {"Telegram","Telegram"},{"opera","Opera Software"},{"Zoom","Zoom Video Communications"}
    };
    static bool Eligible(Process p){
        string vendor;
        using(var current=Process.GetCurrentProcess())if(p.SessionId!=current.SessionId)return false;
        if(!allowed.TryGetValue(p.ProcessName,out vendor) ||
            p.MainWindowHandle==IntPtr.Zero || p.HasExited)return false;
        string file=p.MainModule.FileName;
        if(!Path.GetFileNameWithoutExtension(file).Equals(p.ProcessName,StringComparison.OrdinalIgnoreCase))return false;
        string company=FileVersionInfo.GetVersionInfo(file).CompanyName??"";
        return company.StartsWith(vendor,StringComparison.OrdinalIgnoreCase) &&
            !file.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\",StringComparison.OrdinalIgnoreCase);
    }
    void ReadMemory(){
        var m=new MemoryInfo{size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
        if(!GlobalMemoryStatusEx(ref m))throw new Exception("Windows no pudo leer la memoria.");
        use=(int)m.load;bar.Invalidate();
        totals.Text=string.Format("{0} % en uso      {1:N1} GiB disponibles de {2:N1} GiB",use,m.available/1073741824d,m.total/1073741824d);
        var rows=new Dictionary<string,Row>(StringComparer.OrdinalIgnoreCase);
        int session;
        using(var me=Process.GetCurrentProcess())session=me.SessionId;
        foreach(var p in Process.GetProcesses())using(p){
            try{
                if(p.SessionId!=session || p.WorkingSet64<=0)continue;
                Row r;
                if(!rows.TryGetValue(p.ProcessName,out r)) rows[p.ProcessName]=r=new Row{name=p.ProcessName};
                r.bytes+=p.WorkingSet64;r.count++;
                if(p.MainWindowHandle!=IntPtr.Zero){
                    r.window=true;
                    if(r.pid==0 && Eligible(p)){r.started=p.StartTime.Ticks;r.pid=p.Id;}
                }
            }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}catch(NotSupportedException){}
        }
        tasks.BeginUpdate();
        try{
            tasks.Items.Clear();
            foreach(var r in rows.Values.OrderByDescending(x=>x.pid!=0).ThenByDescending(x=>x.bytes)){
                var item=new ListViewItem(new[]{r.name,(r.bytes/1048576d).ToString("N1"),r.count.ToString(),
                    r.window?"Con ventana":"Sin ventana",r.pid!=0?"Cierre normal":"Solo lectura"});
                item.Tag=r;item.ForeColor=r.pid!=0?mint:muted;tasks.Items.Add(item);
            }
        }finally{tasks.EndUpdate();}
        Selection();
    }
    Row Chosen(){return tasks.SelectedItems.Count==1?(Row)tasks.SelectedItems[0].Tag:null;}
    void Selection(){
        var r=Chosen();closeApp.Enabled=r!=null && r.pid!=0;Highlight(closeApp,closeApp.Enabled);
        detail.Text=closeApp.Enabled?"Se pedirá cerrar una ventana de "+r.name+". Guarda antes tu trabajo.":"Solo las filas en verde admiten cierre. Los procesos sin ventana se gestionan desde su aplicación.";
    }
    void CloseSelected(){
        var r=Chosen();if(r==null||r.pid==0)return;
        if(MessageBox.Show(this,"¿Solicitar el cierre de una ventana de "+r.name+"? Guarda tus cambios y revisa las descargas. La aplicación puede seguir abierta en segundo plano.",
            "Pulso · Cierre normal",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        using(var p=Process.GetProcessById(r.pid)){
            if(p.StartTime.Ticks!=r.started || !Eligible(p) || p.ProcessName!=r.name || !p.CloseMainWindow())
                throw new Exception("No se pudo solicitar el cierre. Actualiza la lista.");
        }
        closeApp.Enabled=false;Highlight(closeApp,false);detail.Text="Solicitud enviada. Revisa la ventana y pulsa Actualizar para comprobar la memoria.";
    }
    const string bonjour="Bonjour Service";
    static bool Apple(){
        var file=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Bonjour Service","ImagePath","")).Trim('"');
        return new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}.Any(
            dir=>string.Equals(file,Path.Combine(Environment.GetFolderPath(dir),"Bonjour","mDNSResponder.exe"),StringComparison.OrdinalIgnoreCase))
            && File.Exists(file) && FileVersionInfo.GetVersionInfo(file).CompanyName=="Apple Inc.";
    }
    static bool CanPause(ServiceController sc){
        if(sc.Status!=ServiceControllerStatus.Running||!sc.CanStop)return false;
        var deps=sc.DependentServices;
        try{return deps.All(d=>d.Status==ServiceControllerStatus.Stopped);}
        finally{foreach(var d in deps)d.Dispose();}
    }
    bool stopping;
    void ReadService(){
        serviceButton.Enabled=false;
        try{
            if(!Apple()){serviceNote.Text="Sin servicios opcionales reconocidos en este equipo.";return;}
            using(var sc=new ServiceController(bonjour)){
                stopping=sc.Status==ServiceControllerStatus.Running;
                serviceButton.Text=stopping?"Detener Bonjour":"Iniciar Bonjour";
                serviceButton.Enabled=stopping?CanPause(sc):sc.Status==ServiceControllerStatus.Stopped;
                serviceNote.Text=serviceButton.Enabled?(stopping?"En ejecución   ·   Apple Inc.":"Detenido   ·   Apple Inc."):"Bloqueado por estado o dependencias.";
            }
        }catch{serviceNote.Text="No se pudo verificar el servicio. Acción bloqueada.";}
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern IntPtr OpenSCManager(string host,string db,int rights);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern IntPtr OpenService(IntPtr manager,string name,int rights);
    [DllImport("advapi32.dll")]static extern bool ControlService(IntPtr service,int code,[Out]int[] status);
    [DllImport("advapi32.dll")]static extern bool CloseServiceHandle(IntPtr handle);
    static void StopOnlyBonjour(){
        // ControlService refuses a stop if another service depends on this one.
        var manager=OpenSCManager(null,null,1);
        var handle=IntPtr.Zero;
        try{
            if(manager!=IntPtr.Zero)handle=OpenService(manager,bonjour,32);
            if(handle==IntPtr.Zero || !ControlService(handle,1,new int[7]))
                throw new Exception("Windows rechazó la parada. Comprueba permisos y dependencias.");
        }finally{
            if(handle!=IntPtr.Zero)CloseServiceHandle(handle);
            if(manager!=IntPtr.Zero)CloseServiceHandle(manager);
        }
    }
    void ChangeService(){
        if(!serviceButton.Enabled)return;
        if(MessageBox.Show(this,stopping?"¿Detener Bonjour? Algunas impresoras y dispositivos de red podrían dejar de detectarse hasta reiniciarlo.":"¿Iniciar Bonjour de Apple?",
            "Pulso · Bonjour",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{
            using(var sc=new ServiceController(bonjour)){
                if(!Apple() || !(stopping?CanPause(sc):sc.Status==ServiceControllerStatus.Stopped))return;
                if(stopping)StopOnlyBonjour();else sc.Start();
                sc.WaitForStatus(stopping?ServiceControllerStatus.Stopped:ServiceControllerStatus.Running,TimeSpan.FromSeconds(3));
            }
        }finally{ReadService();}
    }

    void SetupTabs(){
        active.Width=382;active.AutoEllipsis=true;
        nav=new[]{B(this,"Perfiles",421,68,124,()=>Page(0)),batteryButton,
            B(this,"Memoria",713,68,125,()=>Page(2)),B(this,"Servicios",846,68,126,()=>Page(3))};
        memory=new Panel{Bounds=battery.Bounds,Visible=false};
        services=new Panel{Bounds=battery.Bounds,Visible=false};
        Controls.AddRange(new Control[]{memory,services});
        L(memory,"Memoria RAM",4,6,240,46,17,true);
        totals=L(memory,"",243,8,537,40,12,true);totals.ForeColor=mint;
        B(memory,"Actualizar",794,9,147,ReadMemory);
        bar=new Panel{Bounds=new Rectangle(4,61,936,7),BackColor=panel};
        bar.Paint+=(o,e)=>{using(var b=new SolidBrush(use>=85?Color.Orange:mint))e.Graphics.FillRectangle(b,0,0,bar.Width*use/100,7);};
        memory.Controls.Add(bar);
        tasks=new ListView{Bounds=new Rectangle(4,86,936,308),View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
            BorderStyle=BorderStyle.None,BackColor=panel,ForeColor=muted,HeaderStyle=ColumnHeaderStyle.Nonclickable};
        tasks.Columns.Add("Aplicación",270);tasks.Columns.Add("RAM (MiB)",136);tasks.Columns.Add("Procesos",120);
        tasks.Columns.Add("Ventana principal",183);tasks.Columns.Add("Acceso",185);
        tasks.SelectedIndexChanged+=delegate{Selection();};memory.Controls.Add(tasks);
        detail=L(memory,"",4,398,936,50);
        closeApp=B(memory,"Solicitar cierre",4,456,210,CloseSelected);Highlight(closeApp,true);
        B(memory,"Aplicaciones de inicio",227,456,225,()=>Process.Start("ms-settings:startupapps"));
        B(memory,"Aplicaciones",465,456,176,()=>Process.Start("ms-settings:appsfeatures"));
        Highlight(B(memory,"Optimizar y restaurar",657,456,282,OpenOptimizer),true);
        L(memory,"RAM aproximada por nombre de proceso. Puede contar memoria compartida más de una vez.\nPara reducir actividad futura, revisa el inicio o los permisos de segundo plano en Opciones avanzadas.",4,501,940,69);
        L(services,"Servicios opcionales",4,8,810,50,18,true);B(services,"Actualizar",792,12,148,ReadService);
        var card=new Panel{Bounds=new Rectangle(4,76,936,240),BackColor=panel};services.Controls.Add(card);
        L(card,"Bonjour",26,16,450,50,17,true);
        serviceNote=L(card,"",26,73,845,42,12,true);serviceNote.ForeColor=mint;
        L(card,"Permite descubrir impresoras y otros dispositivos de red. Si los utilizas, déjalo activo.\nDetenerlo puede interrumpir esa detección. Puedes iniciarlo de nuevo aquí.",26,123,878,90,11);
        serviceButton=B(card,"Sin acciones",654,25,253,ChangeService);serviceButton.BackColor=bg;
        L(services,"Qué protege Pulso",6,345,850,42,15,true);
        L(services,"Solo se permite gestionar Bonjour de Apple en su ubicación habitual. Pulso comprueba las dependencias antes de detenerlo y conserva su tipo de inicio. Windows puede requerir permisos de administrador.\n\nLos servicios de Microsoft, antivirus, actualizaciones y controladores quedan fuera de esta lista.",6,393,914,154,11);
        SetupOptimizer();Page(0);
    }
    void TestTabs(){
        if(allowed.ContainsKey("svchost")||allowed.ContainsKey("msedge")||allowed.ContainsKey("explorer"))throw new Exception();
        foreach(int i in new[]{2,3,0}){
            Page(i);
            if(i==2 && (tasks.Items.Count==0||closeApp.Enabled))throw new Exception("RAM");
            if(i==0)continue;
            using(var image=new Bitmap(Width,Height)){
                DrawToBitmap(image,new Rectangle(0,0,Width,Height));
                image.Save(i==2?"memoria.png":"servicios.png");
            }
        }
    }
}



