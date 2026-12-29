using System;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

class Scanner : Form {
    // Windows DISPLAYCONFIG_PATH_INFO, without virtual mode awareness.
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    struct PathInfo {
        public long srcAdapter;
        public uint src,srcMode,srcFlags;
        public long dstAdapter;
        public uint dst,dstMode,technology,rotation,scale,num,den,order,available,dstFlags,flags;
    }
    [StructLayout(LayoutKind.Sequential,Pack=4,Size=64)] struct Mode { public long unused; }
    [StructLayout(LayoutKind.Sequential,Pack=4,CharSet=CharSet.Unicode)]
    struct Source {
        public uint type,size; public long adapter; public uint id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
    }
    [StructLayout(LayoutKind.Sequential,Pack=4,CharSet=CharSet.Unicode)]
    struct Target {
        public uint type,size; public long adapter; public uint id,flags,tech;
        public ushort manufacturer,product;
        public uint connector;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string path;
    }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint count,[Out] PathInfo[] paths,ref uint n,[Out] Mode[] modes,IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref Target target);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref Source source);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static string Port(uint t){
        switch(t){
            case 0:return "VGA"; case 4:return "DVI"; case 5:return "HDMI";
            case 10:return "DisplayPort"; case 11:case 13:case 6:case 0x80000000:return "Internal";
            case 12:return "UDI"; case 15:return "Miracast"; case 16:return "Indirect wired";
            case 17:return "Virtual"; case 18:return "DP over USB";
            default:return "Other";
        }
    }
    static string Key(string s){return Regex.Replace(s.ToUpperInvariant(),"[^A-Z0-9]","");}
    static Dictionary<string,HashSet<string>> catalog=new Dictionary<string,HashSet<string>>();
    static void LoadModels(){
        using(var reader=new StreamReader(typeof(Scanner).Assembly.GetManifestResourceStream("models.tsv"))){
            string line;
            while((line=reader.ReadLine())!=null){
                var pair=line.Split('\t');
                if(pair.Length!=2)continue;
                string model=Key(pair[1]);
                if(model.Length<4 || !model.Any(char.IsDigit) || !model.Any(char.IsLetter))continue;
                foreach(string key in new[]{model,Key(pair[0])+model}){
                    if(!catalog.ContainsKey(key))catalog[key]=new HashSet<string>();
                    catalog[key].Add(pair[0]+" "+pair[1]);
                }
            }
        }
    }
    static string Match(string name){
        HashSet<string> hits;
        if(catalog.TryGetValue(Key(name),out hits))
            return hits.Count==1 ? "Possible projector match  /  "+hits.First() : "Multiple projector models share this name";
        return Regex.IsMatch(name,@"projector|\bpj\b",RegexOptions.IgnoreCase) ?
            "Projector name reported, exact model unknown" : "No exact projector match";
    }
    static string Descriptor(byte[] data,int tag){
        if(data!=null && data.Length>=128)
            for(int i=54;i<=108;i+=18)
                if(data[i]==0 && data[i+1]==0 && data[i+3]==tag)
                    return Encoding.ASCII.GetString(data,i+5,13).Trim('\0',' ','\r','\n');
        return "";
    }
    class Device {
        public string port,name,hardware,serial,signal,display,match;
        public Screen screen;
        public string Report(){return string.Join(" | ",port,display,name,hardware,serial,signal,match);}
    }
    static List<Device> Scan(){
        for(int attempt=0;attempt<4;attempt++){
            uint count,n;
            int err=GetDisplayConfigBufferSizes(2,out count,out n);
            if(err!=0)throw new Win32Exception(err);
            var paths=new PathInfo[count];
            err=QueryDisplayConfig(2,ref count,paths,ref n,new Mode[n],IntPtr.Zero);
            if(err==122)continue;
            if(err!=0)throw new Win32Exception(err);
            var list=new List<Device>();
            foreach(var p in paths.Take((int)count)){
                var t=new Target{type=2,size=(uint)Marshal.SizeOf(typeof(Target)),adapter=p.dstAdapter,id=p.dst};
                var s=new Source{type=1,size=(uint)Marshal.SizeOf(typeof(Source)),adapter=p.srcAdapter,id=p.src};
                if(DisplayConfigGetDeviceInfo(ref t)!=0)t=new Target();
                if(DisplayConfigGetDeviceInfo(ref s)!=0)s=new Source();
                var parts=(t.path??"").Split('#');
                byte[] data=null;
                if(parts.Length>=3){
                    try{
                        string key=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\DISPLAY\"+parts[1]+"\\"+parts[2]+@"\Device Parameters";
                        data=Registry.GetValue(key,"EDID",null) as byte[];
                    }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                }
                var d=new Device();
                d.port=Port(p.technology);
                d.hardware=parts.Length>=3?parts[1]:"Unknown";
                d.name=String.IsNullOrWhiteSpace(t.name)?Descriptor(data,252):t.name.Trim();
                if(d.name=="")d.name="Unnamed display";
                d.serial=Descriptor(data,255);
                if(d.serial=="" && data!=null && data.Length>=128 && BitConverter.ToUInt32(data,12)!=0)
                    d.serial=BitConverter.ToUInt32(data,12).ToString();
                if(d.serial=="")d.serial="Unavailable";
                d.match=Match(d.name);
                d.screen=Screen.AllScreens.FirstOrDefault(x=>x.DeviceName==s.name);
                d.display=s.name==null?"Unmapped":s.name.Replace(@"\\.\DISPLAY","Display ");
                d.signal=d.screen==null?"":d.screen.Bounds.Width+" x "+d.screen.Bounds.Height;
                if(p.den!=0)d.signal+="    "+((double)p.num/p.den).ToString("0.##")+" Hz";
                list.Add(d);
            }
            return list.OrderByDescending(d=>d.port=="HDMI").ToList();
        }
        throw new Exception("Displays are changing. Try scanning again.");
    }
    static Color navy=Color.FromArgb(20,36,55), teal=Color.FromArgb(0,113,105);
    Panel body=new Panel();
    Label status;
    Timer refresh=new Timer{Interval=3500};
    string last;
    static Label Caption(Control parent,string value,int x,int y,int w,int h,float size,Color color,bool bold=false){
        var label=new Label{Text=value,Bounds=new Rectangle(x,y,w,h),AutoEllipsis=true,UseMnemonic=false,
            Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),
            ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
        parent.Controls.Add(label);
        return label;
    }
    static Button ActionButton(Control parent,string title,int x,int y,EventHandler click){
        var b=new Button{Text=title,Bounds=new Rectangle(x,y,115,38),BackColor=teal,ForeColor=Color.White,
            FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel),Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;
        b.Click+=click;parent.Controls.Add(b);return b;
    }
    void Identify(Device d){
        var area=d.screen.Bounds;
        var popup=new Form{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,
            BackColor=navy,StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(area.X+(area.Width-420)/2,area.Y+(area.Height-130)/2,420,130)};
        Caption(popup,d.display,22,10,380,66,42,Color.White,true);
        Caption(popup,d.name+"  /  "+d.port,24,76,380,40,21,Color.Turquoise);
        var timer=new Timer{Interval=3000};
        timer.Tick+=delegate{popup.Close();};
        popup.FormClosed+=delegate{timer.Dispose();};
        popup.Show();timer.Start();
    }
    void UpdateList(){
        List<Device> devices;
        try{devices=Scan();}
        catch(Exception ex){status.Text="Scan failed - "+ex.Message;devices=new List<Device>();}
        int hdmi=devices.Count(d=>d.port=="HDMI");
        if(devices.Count>0)status.Text=devices.Count+" active outputs     /     "+hdmi+" HDMI     /     Updated "+DateTime.Now.ToString("HH:mm:ss");
        else if(!status.Text.StartsWith("Scan failed"))status.Text="No active outputs detected";
        string signature=string.Join("\n",devices.Select(d=>d.Report()));
        if(last==signature)return;
        last=signature;
        body.SuspendLayout();
        body.AutoScrollPosition=Point.Empty;
        while(body.Controls.Count>0)body.Controls[0].Dispose();
        int y=0;
        foreach(var d in devices){
            var panel=new Panel{BackColor=Color.White,Bounds=new Rectangle(0,y,726,143)};
            body.Controls.Add(panel);
            Caption(panel,d.port.ToUpperInvariant()+"    /    "+d.display,18,9,520,24,14,teal,true);
            Caption(panel,d.name,18,33,325,38,25,navy,true);
            Caption(panel,d.signal,350,34,240,38,15,navy);
            bool mirrored=d.screen!=null && devices.Count(x=>x.display==d.display)>1;
            Caption(panel,"Hardware ID   "+d.hardware+"       Serial   "+d.serial+(mirrored?"       Mirrored":""),
                18,72,690,25,15,Color.DimGray);
            Caption(panel,d.match,18,100,690,30,16,navy,true);
            ActionButton(panel,"Identify",590,20,delegate{Identify(d);}).Enabled=d.screen!=null;
            y+=155;
        }
        body.ResumeLayout();
    }
    Scanner(){
        Text="Projector Scanner"; ClientSize=new Size(790,520);StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        BackColor=Color.FromArgb(239,244,247);
        var top=new Panel{BackColor=navy,Bounds=new Rectangle(0,0,790,100)};
        Controls.Add(top);
        Caption(top,Text,22,12,540,42,29,Color.White,true);
        status=Caption(top,"",24,55,610,30,15,Color.LightCyan);
        ActionButton(top,"Scan now",633,30,delegate{last=null;UpdateList();});
        body.Bounds=new Rectangle(22,118,760,310);body.AutoScroll=true;Controls.Add(body);
        Caption(this,"Identify shows a label for 3 seconds. Mirrored screens show the same label.\r\nAdapters and splitters may hide the model. For missing outputs, press Win + P and choose Extend.",
            22,438,750,64,15,navy);
        refresh.Tick+=delegate{UpdateList();};
        FormClosed+=delegate{refresh.Dispose();};
        UpdateList();refresh.Start();
    }
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();LoadModels();
        if(args.Length==2 && args[0]=="--report"){
            File.WriteAllLines(args[1],Scan().Select(d=>d.Report()));return;
        }
        Application.Run(new Scanner());
    }
}
