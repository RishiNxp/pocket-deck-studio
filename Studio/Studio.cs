using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Path=System.IO.Path;

[assembly: AssemblyTitle("Pocket Deck Studio")]
[assembly: AssemblyProduct("Pocket Deck Studio")]
[assembly: AssemblyDescription("Pocket Deck layout and OLED editor")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

public class Binding { public string Tile,Label; public int Mod,Key; }
public class Profile { public string Title,Footer; public Binding[] Keys; }
public class Preset { public int Contrast,Sleep; public Profile[] Pages; }
class Studio : Window {
    const string ink="#101217",surface="#1B1E26",key="#262A35",white="#F5F5FA",dim="#ADB3C6",accent="#BBA6FF",mint="#68E3BB";
    const string chars="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789<>+- /";
    static string[] glyphs="25755 65656 34443 65556 74647 74644 34553 55755 72227 11152 55655 44447 57755 57775 25552 65644 25573 65655 34216 72222 55557 55552 55775 55255 55222 71247 75557 26227 71247 71217 55711 74617 64757 71122 75757 75713 12421 42124 02720 00700 00000 11244".Split(' ');
    static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=12};
    static string Resource(string n){using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n)))return r.ReadToEnd();}
    static string template=Resource("firmware.py");
    static Preset Defaults(){return json.Deserialize<Preset>(Resource("default.json"));}
    static string Clean(string s,int length){
        return new string((s??"").ToUpperInvariant().Where(c=>chars.Contains(c)).Take(length).ToArray());
    }
    static bool ValidAction(Binding a){
        if(a.Mod==-3||a.Mod==-2)return a.Key==0;
        if(a.Mod==-1)return new[]{181,182,205,226,233,234}.Contains(a.Key);
        return a.Mod>=0&&a.Mod<=15&&((a.Key>=4&&a.Key<=69)||(a.Key>=73&&a.Key<=82));
    }
    static void Check(Preset data){
        if(data==null||data.Pages==null||data.Pages.Length!=3||data.Sleep<10||data.Sleep>600||data.Contrast<1||data.Contrast>255)throw new InvalidDataException("Expected three pages, contrast 1–255 and sleep 10–600 seconds.");
        foreach(var p in data.Pages){
            if(p==null||p.Keys==null||p.Keys.Length!=15||Clean(p.Title,8)!=p.Title||Clean(p.Footer,15)!=p.Footer)throw new InvalidDataException("Invalid page. Check the title, idle message and 15 assignments.");
            foreach(var a in p.Keys)
                if(a==null||Clean(a.Tile,2)!=a.Tile||Clean(a.Label,15)!=a.Label||!ValidAction(a))throw new InvalidDataException("Invalid action or OLED text on page "+p.Title+".");
        }
    }
    static string Generate(Preset data){
        Check(data);
        string value=json.Serialize(data).Replace("\\u003c","<").Replace("\\u003e",">");
        if(value.Contains("'")||value.Contains("\\"))throw new Exception("Unsupported characters.");
        return template.Replace("__CONFIG__",value);
    }
    static Preset Parse(string text){
        if(text.Contains("# Pocket Deck Studio v1")){
            string[] parts=text.Split(new[]{"'''"},StringSplitOptions.None);
            if(parts.Length!=3)throw new Exception("Invalid firmware.");
            text=parts[1];
        }
        var data=json.Deserialize<Preset>(text);
        Check(data); return data;
    }
    static string ReadSmall(string path){
        using(var stream=File.OpenRead(path)){
            if(stream.Length>65536)throw new InvalidDataException("This file is too large to be a Studio preset.");
            using(var reader=new StreamReader(stream))return reader.ReadToEnd();
        }
    }
    static string Identity(string root){
        string boot=ReadSmall(root+"boot_out.txt");
        var lines=boot.Split('\n').Select(l=>l.Trim());
        return lines.Contains("Board ID:waveshare_rp2040_zero")?lines.FirstOrDefault(l=>l.StartsWith("UID:")&&l.Length>5):null;
    }
    static string FindDeck(){
        var drives=new List<string>();
        foreach(var d in DriveInfo.GetDrives()){
            if(d.DriveType!=DriveType.Removable)continue;
            try{
                string root=d.RootDirectory.FullName;
                if(d.IsReady&&Identity(root)!=null)drives.Add(root);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
        }
        return drives.Count==1?drives[0]:null;
    }
    Preset data=Defaults();
    string drive;
    bool dirty,loading;
    readonly System.Windows.Threading.DispatcherTimer refreshTimer=new System.Windows.Threading.DispatcherTimer();
    // Listen for volume changes without replacing edits when the deck is plugged in.
    IntPtr DeviceMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){
        if(msg==0x219){refreshTimer.Stop();refreshTimer.Start();}
        return IntPtr.Zero;
    }
    void ShowConnection(string root){
        drive=root;
        status.Foreground=ColorOf(root==null?dim:mint);
        status.Text=root==null?"○   Offline editor":"●   Connected    "+root;
    }
    int page,slot;
    Profile P {get{return data.Pages[page];}}
    Binding A {get{return P.Keys[slot];}}
    Canvas canvas=new Canvas{Width=1160,Height=762};
    Button[] tabs=new Button[3],tiles=new Button[15];
    TextBlock status,note,selection;
    TextBox title,footer,tile,label;
    ComboBox pick,letter;
    CheckBox[] mods=new CheckBox[4];
    Slider contrast,sleep;
    Image oled;
    List<Binding> actions=new List<Binding>();
    Dictionary<int,string> codes=new Dictionary<int,string>();
    static Dictionary<string,Brush> palette=new Dictionary<string,Brush>();
    static Brush ColorOf(string color){
        if(!palette.ContainsKey(color))palette[color]=(Brush)new BrushConverter().ConvertFromString(color);
        return palette[color];
    }
    T Put<T>(T c,double x,double y,double w,double h) where T:FrameworkElement {
        Canvas.SetLeft(c,x); Canvas.SetTop(c,y); c.Width=w;c.Height=h;canvas.Children.Add(c);return c;
    }
    void Box(double x,double y,double w,double h,string bg,int radius){
        Put(new Border{Background=ColorOf(bg),CornerRadius=new CornerRadius(radius)},x,y,w,h);
    }
    TextBlock Txt(string s,double x,double y,double w,int size,string color){
        return Put(new TextBlock{Text=s,FontSize=size,Foreground=ColorOf(color),FontWeight=FontWeights.SemiBold},x,y,w,size*1.7);
    }
    Button Btn(string s,int x,int y,int w,int h,Action click){
        var b=Put(new Button{Content=s,Background=ColorOf(key),Foreground=ColorOf(white),Cursor=Cursors.Hand,FontWeight=FontWeights.SemiBold,FontSize=14},x,y,w,h);
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
        var child=new FrameworkElementFactory(typeof(ContentPresenter));
        child.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        child.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(child);
        b.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
        b.MouseEnter+=(o,e)=>b.Opacity=.78;b.MouseLeave+=(o,e)=>b.Opacity=1;
        b.Click+=(o,e)=>{try{click();}catch(Exception ex){MessageBox.Show(ex.Message,"Pocket Deck");}};
        return b;
    }
    TextBox Field(int x,int y,int w,int max,Action<string> change){
        var t=Put(new TextBox{Background=ColorOf(ink),Foreground=ColorOf(white),CaretBrush=ColorOf(accent),BorderThickness=new Thickness(0),Padding=new Thickness(10,6,5,0),FontSize=15,MaxLength=max,CharacterCasing=CharacterCasing.Upper},x,y,w,36);
        t.TextChanged+=(o,e)=>{if(loading)return;string clean=Clean(t.Text,max);if(clean!=t.Text){t.Text=clean;t.CaretIndex=clean.Length;}change(clean);Changed();};return t;
    }
    Slider Range(int y,int min,int max,Action<int> change){
        var s=Put(new Slider{Minimum=min,Maximum=max,IsSnapToTickEnabled=true,TickFrequency=min==10?10:1},918,y,176,25);
        s.ValueChanged+=(o,e)=>{if(!loading){change((int)s.Value);Changed();}};return s;
    }
    bool Discard(){return !dirty||MessageBox.Show("Discard unapplied edits?","Pocket Deck",MessageBoxButton.YesNo)==MessageBoxResult.Yes;}
    void LoadData(Preset d,string msg){
        data=d;page=slot=0;dirty=false;note.Text=msg;Refresh();
    }
    void ReadDevice(){
        ShowConnection(FindDeck());
        if(drive==null){note.Text="Connect one RP2040-Zero and click Refresh.";return;}
        string file=drive+"code.py";
        var current=File.Exists(file)?ReadSmall(file):"";
        if(current.Contains("# Pocket Deck Studio v1"))
            LoadData(Parse(current),"Loaded from your deck.");
        else note.Text="No Studio layout found. Apply to install Studio.";
    }
    void Apply(){
        string root=FindDeck();
        if(root==null)throw new Exception("Connect exactly one Waveshare RP2040-Zero in CircuitPython mode.");
        string text=Generate(data),file=root+"code.py",uid=Identity(root);
        if(MessageBox.Show("Replace "+file+" with this layout? The current file will be backed up locally. Use only with the Pocket Deck wiring.","Apply to deck",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PocketDeck","Backups");
        Directory.CreateDirectory(folder);
        string backup=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".py");
        if(uid==null||root!=FindDeck()||uid!=Identity(root))throw new IOException("Deck changed. Reconnect and try again.");
        if(new DriveInfo(root).AvailableFreeSpace<text.Length+8192)throw new IOException("Not enough free space on the deck.");
        if(File.Exists(file))File.Copy(file,backup);
        try{
            using(var f=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.None)){
                byte[] bytes=System.Text.Encoding.ASCII.GetBytes(text);f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            if(File.ReadAllText(file)!=text)throw new IOException("Verification failed.");
        }catch(Exception ex){throw new Exception(ex.Message+"\nBackup location: "+backup);}
        dirty=false;note.Text="Applied and verified on "+root+"   /   Restarting deck";ShowConnection(root);
    }
    void Changed(){dirty=true;note.Text="Edited locally. Apply to send changes to your deck.";PaintDeck();}
    void Build(){
        canvas.Background=ColorOf(ink);Title="Pocket Deck Studio";Background=ColorOf(ink);FontFamily=new FontFamily("Segoe UI");
        Width=Math.Min(1176,SystemParameters.WorkArea.Width);Height=Math.Min(810,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Content=new Viewbox{Child=canvas};
        Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Resource("Theme.xaml"));
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo.png")){
            var logo=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Icon=logo;
            Put(new Image{Source=logo},29,20,52,52);
        }
        SourceInitialized+=(o,e)=>((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)).AddHook(DeviceMessage);
        refreshTimer.Interval=TimeSpan.FromMilliseconds(850);
        refreshTimer.Tick+=(o,e)=>{
            refreshTimer.Stop();
            try{
                string root=FindDeck();
                if(root==drive)return;
                ShowConnection(root);
                note.Text=root==null?"Offline. You can keep editing or save a preset.":"Click Refresh to load the deck, or Apply to send this layout.";
            }catch(IOException){ShowConnection(null);}
        };
        Txt("Pocket Deck",87,22,195,25,white);Txt("STUDIO",89,54,100,10,accent);
        status=Txt("Offline",294,37,220,14,mint);
        Btn("Refresh",558,26,90,40,()=>{if(Discard())ReadDevice();});
        Btn("Open",658,26,85,40,()=>{
            var d=new OpenFileDialog{Filter="Deck presets|*.json;*.py"};
            if(d.ShowDialog()==true&&Discard())LoadData(Parse(ReadSmall(d.FileName)),"Preset loaded. Apply to send it to your deck.");
        });
        Btn("Save as",753,26,102,40,()=>{
            var d=new SaveFileDialog{Filter="Deck preset|*.json",FileName="Pocket Deck.json"};
            if(d.ShowDialog()==true){File.WriteAllText(d.FileName,json.Serialize(data));dirty=false;note.Text="Preset saved locally. Apply to update the board.";}
        });
        Btn("Defaults",865,26,96,40,()=>{if(Discard()){LoadData(Defaults(),"");Changed();}});
        var apply=Btn("Apply to deck  →",971,26,157,40,Apply);apply.Background=ColorOf(accent);apply.Foreground=ColorOf(ink);
        Box(32,88,1096,1,key,0);
        Txt("Control surface",33,112,330,25,white);
        Txt("FRONT VIEW",566,126,116,11,dim);
        for(int i=0;i<3;i++){int j=i;tabs[i]=Btn("",32+i*214,166,204,39,()=>{page=j;Refresh();});}
        Box(32,222,632,328,"#090B10",22);
        for(int i=0;i<15;i++){
            int j=i;
            tiles[i]=i<12?Btn("",46+i%4*153,236+i/4*103,145,94,()=>{slot=j;Refresh();}):
                Btn("",32+(i-12)*214,601,204,72,()=>{slot=j;Refresh();});
        }
        Txt("Rotary encoder",33,562,226,18,white);
        Txt("Hold to switch pages",508,568,175,13,dim);
        note=Txt("",34,704,650,14,mint);
        Box(690,112,438,292,surface,18);
        selection=Txt("",714,130,385,21,white);
        Txt("ACTION",715,173,160,11,dim);
        pick=Put(new ComboBox{FontSize=15,Padding=new Thickness(8,5,0,0)},714,194,390,35);
        foreach(var a in Defaults().Pages.SelectMany(p=>p.Keys)){
            if(!actions.Any(v=>v.Mod==a.Mod&&v.Key==a.Key))actions.Add(a);
        }
        actions.Add(new Binding{Label="DISABLED",Tile="-",Mod=-3});
        foreach(var a in actions)pick.Items.Add(a.Label);
        pick.Items.Add("CUSTOM SHORTCUT");
        for(int i=0;i<26;i++)codes[4+i]=((char)(65+i)).ToString();
        for(int i=0;i<10;i++)codes[30+i]=((i+1)%10).ToString();
        int id=40;
        foreach(string s in new[]{"Enter","Esc","Backspace","Tab","Space","-","=","[","]","\\","#",";","'","Grave","Comma","Period","Slash","Caps Lock"})codes[id++]=s;
        for(int i=0;i<12;i++)codes[58+i]="F"+(i+1);
        id=73;foreach(string s in new[]{"Insert","Home","PgUp","Delete","End","PgDn","Right","Left","Down","Up"})codes[id++]=s;
        for(int i=0;i<4;i++){
            mods[i]=Put(new CheckBox{Content=new[]{"Ctrl","Shift","Alt","Win"}[i],Foreground=ColorOf(white),FontSize=13},715+i*63,250,63,25);
            mods[i].Click+=(o,e)=>Chord();
        }
        letter=Put(new ComboBox{FontSize=14,ItemsSource=codes.Values.ToArray()},967,242,137,31);
        letter.SelectionChanged+=(o,e)=>Chord();
        pick.SelectionChanged+=(o,e)=>{
            if(loading||pick.SelectedIndex<0)return;
            if(pick.SelectedIndex==actions.Count){Chord();return;}
            var a=actions[pick.SelectedIndex];P.Keys[slot]=new Binding{Tile=a.Tile,Label=a.Label,Mod=a.Mod,Key=a.Key};Refresh();Changed();
        };
        Txt("TILE",715,290,85,11,dim);Txt("ON-PRESS MESSAGE",812,290,260,11,dim);
        tile=Field(714,311,82,2,s=>A.Tile=s);label=Field(812,311,292,15,s=>A.Label=s);
        label.GotKeyboardFocus+=(o,e)=>PaintDeck();
        label.LostKeyboardFocus+=(o,e)=>PaintDeck();
        Txt("OLED characters    A–Z   0–9   +   -   <   >   /   space",715,364,390,13,dim);
        Box(690,420,438,316,surface,18);
        Box(710,438,164,280,"#07090C",15);
        oled=Put(new Image(),728,450,128,256);
        RenderOptions.SetBitmapScalingMode(oled,BitmapScalingMode.NearestNeighbor);
        Txt("OLED preview",908,439,195,20,white);
        Txt("PAGE TITLE",909,481,180,11,dim);title=Field(908,500,196,8,s=>P.Title=s);
        Txt("IDLE MESSAGE",909,547,190,11,dim);footer=Field(908,566,196,15,s=>P.Footer=s);
        contrastText=Txt("Contrast",909,611,175,13,dim);contrast=Range(635,1,255,v=>data.Contrast=v);
        sleepText=Txt("",909,665,190,13,dim);sleep=Range(690,10,600,v=>data.Sleep=v);
        Closing+=(o,e)=>{if(!Discard())e.Cancel=true;};
        Refresh();
    }
    TextBlock sleepText,contrastText;

    void Chord(){
        if(loading||letter.SelectedItem==null)return;
        A.Mod=0;for(int i=0;i<4;i++)if(mods[i].IsChecked==true)A.Mod+=1<<i;
        A.Key=codes.First(pair=>pair.Value==(string)letter.SelectedItem).Key;
        A.Label=Clean(string.Join(" ",mods.Where(m=>m.IsChecked==true).Select(m=>m.Content.ToString()).Concat(new[]{codes[A.Key]})),15);
        A.Tile=Clean(codes[A.Key],2);
        if(A.Tile.Trim()=="")A.Tile="K";
        Refresh();Changed();
    }
    void Refresh(){
        loading=true;
        int index=actions.FindIndex(v=>v.Mod==A.Mod&&v.Key==A.Key);
        pick.SelectedIndex=index<0?actions.Count:index;
        letter.SelectedItem=codes[A.Mod>=0&&codes.ContainsKey(A.Key)?A.Key:4];
        for(int i=0;i<4;i++)mods[i].IsChecked=A.Mod>=0&&(A.Mod&(1<<i))!=0;
        title.Text=P.Title;footer.Text=P.Footer;label.Text=A.Label;tile.Text=A.Tile;
        contrast.Value=data.Contrast;sleep.Value=data.Sleep;
        selection.Text=slot<12?"Key "+(slot+1).ToString("00")+"    /    Assignment":"Knob    /    "+gestures[slot-12];
        loading=false;PaintDeck();
    }
    string[] gestures={"Click","Turn left","Turn right"};
    void PaintDeck(){
        contrastText.Text="Contrast    "+data.Contrast+" / 255";
        sleepText.Text="Sleep after "+data.Sleep+" seconds";
        for(int j=0;j<3;j++){
            tabs[j].Content=(j+1).ToString("00")+"     "+data.Pages[j].Title;
            tabs[j].Background=ColorOf(j==page?"#39304F":surface);
            tabs[j].Foreground=ColorOf(j==page?accent:dim);
        }
        for(int j=0;j<15;j++){
            var b=tiles[j];var a=P.Keys[j];bool on=j==slot;
            b.Background=ColorOf(on?accent:key);
            var stack=new StackPanel();
            stack.Children.Add(new TextBlock{Text=j<12?a.Tile:gestures[j-12],FontFamily=new FontFamily(j<12?"Consolas":"Segoe UI"),FontSize=j<12?25:14,Foreground=ColorOf(on?ink:j<12?accent:mint),TextAlignment=TextAlignment.Center});
            stack.Children.Add(new TextBlock{Text=a.Label,FontSize=12,Margin=new Thickness(0,6,0,0),Foreground=ColorOf(on?ink:white),TextAlignment=TextAlignment.Center});
            b.Content=stack;
        }
        pixels=new byte[8192];
        DrawText(P.Title,32,5,2,true);
        for(int i=0;i<3;i++)RectFill(9+16*i,20,14,i==page?3:1,true);
        for(int i=0;i<12;i++){
            int x=1+i%4*16,y=30+i/4*22;
            bool hot=P.Keys[i].Mod==-2||(label.IsKeyboardFocused&&slot==i);
            RectFill(x+1,y,12,19,true);RectFill(x,y+1,14,17,true);
            if(!hot)RectFill(x+1,y+1,12,17,false);
            DrawText(P.Keys[i].Tile,x+7,y+7,1,!hot);
        }
        RectFill(4,116,56,1,true);
        DrawText(label.IsKeyboardFocused&&A.Mod!=-2?A.Label:P.Footer,32,120,1,true);
        oled.Source=BitmapSource.Create(64,128,96,96,PixelFormats.Gray8,null,pixels,64);
    }
    byte[] pixels;
    void RectFill(int x,int y,int w,int h,bool on){
        for(int i=x;i<x+w;i++)for(int j=y;j<y+h;j++)pixels[j*64+i]=(byte)(on?125+data.Contrast/2:0);
    }
    void DrawText(string s,int cx,int y,int size,bool on){
        int x=cx-(s.Length*4-1)*size/2;
        foreach(char c in s){
            string glyph=glyphs[chars.IndexOf(c)];
            for(int i=0;i<5;i++)for(int j=0;j<3;j++)
                if(((glyph[i]-48)&(4>>j))!=0)RectFill(x+j*size,y+i*size,size,size,on);
            x+=4*size;
        }
    }
    void Test(){
        ShowConnection(null);
        note.Text="Connect one RP2040-Zero and click Refresh.";
        string report="Offline test";
        foreach(var broken in new[]{"null","{}", "{\"Pages\":[null,null,null],\"Sleep\":30,\"Contrast\":55}"}){
            try{Parse(broken);throw new Exception("Accepted malformed preset");}catch(InvalidDataException){}
        }
        var bad=Defaults();
        bad.Pages[0].Keys[0].Key=255;
        try{Generate(bad);throw new Exception("Invalid consumer usage");}catch(InvalidDataException){}
        bad.Pages[0].Keys[0].Key=182;
        bad.Pages[0].Keys[0].Tile="???";
        try{Generate(bad);throw new Exception("Invalid tile");}catch(InvalidDataException){}
        var original=Generate(data);
        if(Generate(Parse(original))!=original||Generate(Parse(json.Serialize(data)))!=original)throw new Exception("Round trip");
        File.WriteAllText("release/test.py",original,System.Text.Encoding.ASCII);
        canvas.Measure(new Size(1160,762));canvas.Arrange(new Rect(0,0,1160,762));canvas.UpdateLayout();
        var bitmap=new RenderTargetBitmap(1160,762,96,96,PixelFormats.Pbgra32);bitmap.Render(canvas);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create("release/test.png"))encoder.Save(file);
        for(page=0;page<3;page++)for(slot=0;slot<15;slot++){
            Refresh();pick.SelectedIndex=1;letter.SelectedItem="F1";tile.Text="F1";label.Text="TEST";
            if(A.Key!=58||A.Tile!="F1"||A.Label!="TEST")throw new Exception("Editor "+page+" "+slot+" "+A.Key+" "+A.Tile+" "+A.Label+" "+letter.SelectedItem);
        }
        page=0;slot=0;Refresh();
        title.Text="CODING";footer.Text="BUILD / RUN";contrast.Value=140;sleep.Value=120;
        var saved=Parse(Generate(data));
        if(saved.Pages[0].Title!="CODING"||saved.Pages[0].Footer!="BUILD / RUN"||saved.Contrast!=140||saved.Sleep!=120)throw new Exception("OLED controls");
        if(Parse(Generate(data)).Pages[2].Keys[14].Key!=58)throw new Exception("Edits lost");
        File.WriteAllText("release/result.txt",report+" | PASS 45 controls");
    }
    [STAThread] public static int Main(string[] args){
        bool test=args.Contains("--test");
        try{
            var app=new Application();var w=new Studio();w.Build();
            if(test){w.Test();return 0;}
            try{w.ReadDevice();}catch(Exception ex){w.note.Text=ex.Message;}
            return app.Run(w);
        }catch(Exception ex){if(test)File.WriteAllText("release/result.txt",ex.ToString());else MessageBox.Show(ex.ToString());return 1;}
    }
}
