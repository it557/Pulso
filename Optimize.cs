using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Pulso {
    const string privacy=@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy";
    const string diagnostics=@"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    const string keyBg="LetAppsRunInBackground", blocked=keyBg+"_ForceDenyTheseApps";
    const string diag="AllowTelemetry", record=@"SOFTWARE\Pulso\MemoryV1";
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string[] ids={
        "Microsoft.GamingApp_8wekyb3d8bbwe","Microsoft.XboxGamingOverlay_8wekyb3d8bbwe",
        "Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe","Microsoft.YourPhone_8wekyb3d8bbwe",
        "Microsoft.BingWeather_8wekyb3d8bbwe","Microsoft.WindowsMaps_8wekyb3d8bbwe",
        "Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe","Clipchamp.Clipchamp_yxz26nhyzhsrt",
        "Microsoft.ZuneVideo_8wekyb3d8bbwe","Microsoft.ZuneMusic_8wekyb3d8bbwe",
        "Microsoft.BingNews_8wekyb3d8bbwe","MSTeams_8wekyb3d8bbwe"};
    static readonly string[] titles={"Xbox","Xbox Game Bar","Solitaire","Enlace Móvil","El tiempo","Mapas","Centro de opiniones","Clipchamp","Películas y TV","Reproductor multimedia","Noticias","Teams"};
    static readonly string[] startup={"Steam","EpicGamesLauncher","Battle.net","GOG Galaxy","Discord","electron.app.CurseForge","RiotClient","Spotify","Ubisoft Connect","EA Desktop"};
    static object Value(RegistryKey root,string path,string name){
        using(var k=root.OpenSubKey(path))return k==null?null:k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
    }
    static void WriteValue(RegistryKey root,string path,string name,object value){
        using(var k=root.CreateSubKey(path)){
            if(value==null)k.DeleteValue(name,false);
            else k.SetValue(name,value,value is int?RegistryValueKind.DWord:value is string[]?RegistryValueKind.MultiString:RegistryValueKind.String);
            k.Flush();
        }
    }
    static bool PolicyOS(){
        string edition=Convert.ToString(Value(Registry.LocalMachine,@"SOFTWARE\Microsoft\Windows NT\CurrentVersion","EditionID"));
        return new[]{"Professional","Enterprise","Education"}.Any(x=>edition.StartsWith(x,StringComparison.OrdinalIgnoreCase));
    }
    static bool Existing(RegistryKey root,bool bg){
        if(!bg)return Value(root,diagnostics,diag)!=null;
        using(var k=root.OpenSubKey(privacy))return k!=null && k.GetValueNames().Any(x=>x.StartsWith(keyBg,StringComparison.OrdinalIgnoreCase));
    }
    // Only create previously absent policies. The marker is written first for recovery.
    static void Policy(RegistryKey root,bool bg,bool undo,string[] apps){
        string marker=bg?"Apps":"Diagnostics";
        var saved=Value(root,record,marker) as string[];
        if(undo){
            if(saved==null)return;
            object number=Value(root,bg?privacy:diagnostics,bg?keyBg:diag);
            if(number!=null&&!number.Equals(bg?0:1))throw new Exception("Otra herramienta cambió la directiva. Se conserva el cambio externo.");
            if(bg){
                object current=Value(root,privacy,blocked);
                if(current!=null&&(!(current is string[])||!saved.SequenceEqual((string[])current)))
                    throw new Exception("La lista cambió fuera de Pulso. No se sobrescribió.");
                using(var k=root.OpenSubKey(privacy))
                    if(k!=null&&k.GetValueNames().Any(x=>x.StartsWith(keyBg,StringComparison.OrdinalIgnoreCase)&&x!=blocked&&x!=keyBg))
                        throw new Exception("Otra directiva gestiona estas aplicaciones.");
                WriteValue(root,privacy,blocked,null);
            }
            WriteValue(root,bg?privacy:diagnostics,bg?keyBg:diag,null);
            WriteValue(root,record,marker,null);
            return;
        }
        if(saved!=null||Existing(root,bg))throw new Exception("Ya hay una directiva. Restaura primero los cambios de Pulso.");
        if(bg&&(apps.Length==0||apps.Any(x=>!ids.Contains(x))))throw new Exception("Selección no válida.");
        WriteValue(root,record,marker,bg?apps:new[]{"1"});
        try{
            if(bg)WriteValue(root,privacy,blocked,apps);
            WriteValue(root,bg?privacy:diagnostics,bg?keyBg:diag,bg?0:1);
            if(!object.Equals(Value(root,bg?privacy:diagnostics,bg?keyBg:diag),bg?0:1)||
               (bg&&!apps.SequenceEqual((string[])Value(root,privacy,blocked))))throw new Exception("Windows no confirmó la directiva.");
        }catch{Policy(root,bg,true,apps);throw;}
    }
    static int PolicyHelper(string arg){
        try{
            if(!Admin()||!PolicyOS())return 1;
            var parts=arg.Split('=');
            if(parts.Length!=2||!new[]{"--restrict","--restore-policy"}.Contains(parts[0]))return 1;
            bool undo=parts[0]=="--restore-policy",bg=parts[1]!="diagnostic";
            string[] apps=bg&&!undo?parts[1].Split(',').Select(i=>ids[int.Parse(i)]).Distinct().ToArray():new string[0];
            string text=undo?"Restaurar "+(bg?"los permisos de segundo plano":"el diagnóstico")+" al estado anterior a Pulso":
                bg?"Restringir en segundo plano estas aplicaciones compatibles de Windows\n\n"+string.Join(", ",apps.Select(x=>titles[Array.IndexOf(ids,x)]))+
                "\n\nPueden dejar de llegar avisos, sincronizaciones e invitaciones.": "Limitar el diagnóstico de Windows a datos obligatorios. Esta opción no garantiza un ahorro de memoria.";
            if(MessageBox.Show(text+"\n\nAfecta a todos los usuarios del equipo. ¿Continuar?","Pulso · Directiva local",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 2;
            Policy(Registry.LocalMachine,bg,undo,apps);
            return 0;
        }catch(Exception e){MessageBox.Show(e.Message,"Pulso");return 1;}
    }
    static void StartupChange(RegistryKey root,string name,bool undo){
        if(!startup.Contains(name))throw new Exception("Aplicación no admitida.");
        string backup=record+@"\Startup";
        string from=undo?backup:runKey,to=undo?runKey:backup;
        using(var k=root.OpenSubKey(from,true)){
            if(k==null)throw new Exception("Actualiza la lista.");
            var value=k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if(string.IsNullOrWhiteSpace(value))throw new Exception("Entrada no disponible.");
            var kind=k.GetValueKind(name);
            if(kind!=RegistryValueKind.String&&kind!=RegistryValueKind.ExpandString)throw new Exception("Formato desconocido.");
            using(var target=root.CreateSubKey(to)){
                if(target.GetValue(name)!=null)throw new Exception(name+" ya tiene otra entrada. Se conserva para evitar sobrescribirla.");
                target.SetValue(name,value,kind);target.Flush();
                if(!object.Equals(Value(root,to,name),value)||!object.Equals(Value(root,from,name),value))throw new Exception("La entrada cambió durante la operación.");
                k.DeleteValue(name);
            }
        }
    }

    Panel optimizer;
    CheckedListBox appList,startList;
    Label bgState,startState,diagState,result;
    Button restrict,restoreBg,limitDiag,undoDiag;
    string[] installed;
    bool fetching;
    class Option{
        public string id,text;
        public override string ToString(){return text;}
    }
    CheckedListBox Choices(Panel p){
        var box=new CheckedListBox{Bounds=new Rectangle(14,86,418,171),BackColor=bg,ForeColor=Color.White,CheckOnClick=true,BorderStyle=BorderStyle.None,IntegralHeight=false};
        p.Controls.Add(box);return box;
    }
    void ShowOptimization(bool show){
        foreach(Control c in memory.Controls)c.Visible=c==optimizer?show:!show;
    }
    async void OpenOptimizer(){
        ShowOptimization(true);
        if(fetching)return;
        if(installed==null){
            fetching=true;
            bgState.Text="Buscando paquetes instalados…";
            try{
                string data=await System.Threading.Tasks.Task.Run(()=>Run(System.IO.Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -Command \"Get-AppxPackage | Select-Object -ExpandProperty PackageFamilyName\""));
                installed=data.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            }catch{installed=new string[0];}
            finally{fetching=false;}
        }
        if(!IsDisposed)try{RefreshChoices();}catch(Exception e){result.Text=e.Message;}
    }
    void RefreshChoices(){
        bool pro=PolicyOS();
        var machine=Registry.LocalMachine;
        var saved=Value(machine,record,"Apps") as string[];
        appList.Items.Clear();startList.Items.Clear();
        for(int i=0;i<ids.Length;i++)
            if(installed.Contains(ids[i])||(saved!=null&&saved.Contains(ids[i])))
                appList.Items.Add(new Option{id=i.ToString(),text=titles[i]},saved!=null&&saved.Contains(ids[i]));
        restoreBg.Enabled=pro&&saved!=null;
        restrict.Enabled=appList.Enabled=pro&&saved==null&&!Existing(machine,true)&&appList.Items.Count>0;
        bgState.Text=!pro?"Edición sin soporte de directivas.":saved!=null?"Lista guardada por Pulso. Restaura para cambiarla.":Existing(machine,true)?"Directiva existente protegida.":appList.Items.Count==0?"No se detectaron paquetes compatibles.":"Para todos los usuarios. Puede afectar a los avisos.";
        foreach(string name in startup){
            bool paused=Value(Registry.CurrentUser,record+@"\Startup",name)!=null;
            if(paused||Value(Registry.CurrentUser,runKey,name)!=null)
                startList.Items.Add(new Option{id=name,text=(paused?"[Pausado]  ":"")+name.Replace("electron.app.","")});
        }
        startState.Text=startList.Items.Count==0?"Sin entradas de inicio compatibles.":"Solo tu cuenta. Se aplica al próximo inicio de sesión.";
        undoDiag.Enabled=pro&&Value(machine,record,"Diagnostics")!=null;
        limitDiag.Enabled=pro&&!undoDiag.Enabled&&!Existing(machine,false);
        var level=Value(machine,@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection",diag);
        diagState.Text=undoDiag.Enabled?"Pulso ha configurado solo datos obligatorios.":!limitDiag.Enabled?"Directiva existente o edición sin soporte.":object.Equals(level,1)?"Windows ya indica nivel obligatorio. Puedes fijar ese nivel.":"Limita el diagnóstico opcional. Se conservan los datos obligatorios.";
    }
    void SetPolicy(bool bg,bool undo){
        string arg=(undo?"--restore-policy=":"--restrict=")+(bg?(undo?"apps":string.Join(",",appList.CheckedItems.Cast<Option>().Select(x=>x.id))):"diagnostic");
        if(arg.EndsWith("="))throw new Exception("Marca las aplicaciones que quieras restringir.");
        int code;
        if(Admin())code=PolicyHelper(arg);
        else using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,arg){UseShellExecute=true,Verb="runas"})){p.WaitForExit();code=p.ExitCode;}
        result.Text=code==0?"Directiva verificada en el registro. Reinicia las aplicaciones o Windows para que se aplique.":code==2?"Operación cancelada.":"No se pudo completar la operación.";
        RefreshChoices();
    }
    void ChangeStartup(bool undo){
        var names=startList.CheckedItems.Cast<Option>().Select(x=>x.id).Where(x=>(Value(Registry.CurrentUser,record+@"\Startup",x)!=null)==undo).ToArray();
        if(names.Length==0)throw new Exception(undo?"Selecciona entradas pausadas.":"Selecciona entradas activas.");
        if(MessageBox.Show(this,(undo?"¿Restaurar el inicio automático de ":"¿Pausar el inicio automático de ")+string.Join(", ",names)+"?\nLas aplicaciones abiertas seguirán funcionando.","Pulso",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{
            foreach(var n in names)StartupChange(Registry.CurrentUser,n,undo);
            result.Text="Entradas actualizadas para la próxima sesión · "+names.Length;
        }finally{RefreshChoices();}
    }

    void SetupOptimizer(){
        optimizer=new Panel{Bounds=new Rectangle(0,0,948,575),BackColor=bg,Visible=false};
        memory.Controls.Add(optimizer);
        L(optimizer,"Optimizar memoria",4,2,520,50,18,true);
        B(optimizer,"Volver a procesos",724,8,212,()=>{ShowOptimization(false);ReadMemory();});
        var left=new Panel{Bounds=new Rectangle(4,63,454,328),BackColor=panel};
        var right=new Panel{Bounds=new Rectangle(475,63,462,328),BackColor=panel};
        optimizer.Controls.AddRange(new Control[]{left,right});
        L(left,"Segundo plano de Windows",14,6,425,42,14,true);
        L(right,"Inicio de juegos y aplicaciones",14,6,430,42,14,true);
        bgState=L(left,"",14,44,432,38,9);startState=L(right,"",14,44,432,38,9);
        appList=Choices(left);startList=Choices(right);
        restrict=B(left,"Restringir selección",14,272,210,()=>SetPolicy(true,false));
        restoreBg=B(left,"Restaurar lista",235,272,196,()=>SetPolicy(true,true));
        Highlight(restrict,true);restoreBg.BackColor=bg;
        Highlight(B(right,"Pausar inicio",14,272,210,()=>ChangeStartup(false)),true);
        B(right,"Restaurar selección",235,272,199,()=>ChangeStartup(true)).BackColor=bg;
        L(optimizer,"Diagnóstico de Windows",5,404,445,36,13,true);
        diagState=L(optimizer,"",5,440,450,47,9);
        limitDiag=B(optimizer,"Solo obligatorios",477,420,211,()=>SetPolicy(false,false));
        undoDiag=B(optimizer,"Restaurar diagnóstico",702,420,234,()=>SetPolicy(false,true));
        restrict.Enabled=restoreBg.Enabled=limitDiag.Enabled=undoDiag.Enabled=false;
        result=L(optimizer,"Las restricciones no cierran procesos abiertos. Algunas aplicaciones de escritorio gestionan su propio inicio.",5,492,925,72);
        result.ForeColor=mint;
    }

    static void TestPolicies(){
        string path=@"Software\PulsoTest-"+Guid.NewGuid();
        using(var root=Registry.CurrentUser.CreateSubKey(path)){
            try{
                Policy(root,true,false,ids.Take(3).ToArray());
                Policy(root,false,false,new string[0]);
                WriteValue(root,diagnostics,diag,3);
                bool conflict=false;
                try{Policy(root,false,true,null);}catch{conflict=true;}
                if(!conflict||!object.Equals(Value(root,diagnostics,diag),3))throw new Exception("Conflicto");
                WriteValue(root,diagnostics,diag,1);
                Policy(root,true,true,null);Policy(root,false,true,null);
                if(Existing(root,true)||Existing(root,false))throw new Exception("Restauración");
                WriteValue(root,runKey,"Steam","test");
                StartupChange(root,"Steam",false);
                if(Value(root,runKey,"Steam")!=null)throw new Exception("Pausa");
                StartupChange(root,"Steam",true);
                if(!object.Equals(Value(root,runKey,"Steam"),"test"))throw new Exception("Inicio");
            }finally{Registry.CurrentUser.DeleteSubKeyTree(path);}
        }
    }
}


