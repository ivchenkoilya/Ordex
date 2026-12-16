using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QRCoder;
using Microsoft.Win32;

namespace Ordex;
sealed partial class Shell:Window
{
    [STAThread] public static void Main(string[] args)
    {
        using var mutex=new Mutex(true,@"Local\OrdexDesktopNexus",out bool primary);
        if(!primary){MessageBox.Show("ORDEX · "+Environment.MachineName+" · system tray");return;}
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var shell=new Shell();app.MainWindow=shell;
        if(!args.Contains("--tray"))shell.Show();
        if(args.Contains("--smoke")){
            shell.Show();
            shell.Dispatcher.InvokeAsync(()=>shell.Smoke(),DispatcherPriority.ApplicationIdle);
        }
        app.Run();
    }
    readonly Dashboard vm=new();
    Store Db=>vm.Db;
    readonly Forms.NotifyIcon tray=new();
    StackPanel content=new();
    Window? badge;
    DispatcherTimer? graphTimer;
    int page;
    bool exiting;
    Brush Bg=>ColorOf(vm.Light?"#F2F3F7":"#0B0C10");
    Brush Surface=>ColorOf(vm.Light?"#FFFFFF":"#15171D");
    Brush Accent=>ColorOf("#3159DC");
    Brush Ink=>ColorOf(vm.Light?"#11141D":"#F5F6FB");
    Brush Faint=>ColorOf(vm.Light?"#515869":"#A2A9BC");
    Brush Tile=>ColorOf(vm.Light?"#E5E8F0":"#22252E");
    static Brush ColorOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    string T(string ru,string en)=>vm.T(ru,en);
    string[] Sections=>vm.English?
        ["Overview","Sorting","Rules","Remote access","Devices","File transfers","Monitoring","History","Settings"]:
        ["Обзор","Сортировка","Правила","Удалённый доступ","Устройства","Передача файлов","Мониторинг","История","Настройки"];
    Shell()
    {
        DataContext=vm; Title="ORDEX    /    NEXUS EDITION";Width=1130;Height=764;MinWidth=860;MinHeight=570;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=new("Segoe UI");FontSize=14;
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application;
        tray.Text="ORDEX";tray.Visible=true;tray.DoubleClick+=(_,_)=>Reveal();
        Closing+=(_,e)=>{if(!exiting){e.Cancel=true;Hide();}};
        Draw();
    }
    void Reveal(){Show();WindowState=WindowState.Normal;Activate();}
    void Smoke()
    {
        try{
            Directory.CreateDirectory("screens");
            for(int i=0;i<Sections.Length;i++){
                Draw(i);UpdateLayout();
                var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                using var output=File.Create($"screens/windows-{i}.png");png.Save(output);
            }
        }finally{exiting=true;tray.Dispose();Application.Current.Shutdown();}
    }
    TextBlock Label(string text,double size=14,Brush? color=null)=>new(){Text=text,Foreground=color??Ink,FontSize=size,
        TextWrapping=TextWrapping.Wrap,Margin=new(0,4,0,6),FontWeight=size>=18?FontWeights.SemiBold:FontWeights.Normal};
    Button Btn(string name,Action action,bool primary=false)
    {
        var b=new Button{Content=name,Padding=new(15,9,15,9),Margin=new(0,4,7,4),Background=primary?Accent:Tile,
            Foreground=primary?Brushes.White:Ink,BorderThickness=new(0),Cursor=System.Windows.Input.Cursors.Hand};
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        border.AppendChild(presenter);b.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
        b.MouseEnter+=(_,_)=>b.Opacity=.76;b.MouseLeave+=(_,_)=>b.Opacity=1;
        b.Click+=(_,_)=>{try{action();}catch(Exception e){vm.Status=e.Message;}};
        return b;
    }
    WrapPanel Line(params UIElement[] children){var p=new WrapPanel();foreach(var child in children)p.Children.Add(child);return p;}
    StackPanel Column(params UIElement[] children){var p=new StackPanel();foreach(var child in children)p.Children.Add(child);return p;}
    TextBox Field(string text,int width=180)=>new(){Text=text,Width=width,Margin=new(0,4,8,4),Foreground=Ink,Background=Tile,CaretBrush=Ink,BorderThickness=new(0),Padding=new(10)};
    CheckBox Check(string text,bool value)=>new(){Content=text,IsChecked=value,Foreground=Ink,Margin=new(2,9,17,9),VerticalContentAlignment=VerticalAlignment.Center};
    void Add(params UIElement[] items){foreach(var item in items)content.Children.Add(item);}
    void Card(params UIElement[] items)=>Add(new Border{Background=Surface,Padding=new(21,15,21,15),CornerRadius=new(8),Margin=new(0,0,0,12),Child=Column(items)});
    bool Ask(string text)=>MessageBox.Show(this,text,"ORDEX",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    async void Safe(Func<Task> action){try{await action();}catch(Exception e){vm.Status=e.Message;}}
    void Draw(int? index=null)
    {
        graphTimer?.Stop();
        if(page==3)vm.Host?.CancelQR();
        page=index??page;
        Background=Bg;Foreground=Ink;
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add(T("Открыть","Open"),null,(_,_)=>Reveal());
        menu.Items.Add(T("Отключить доступ","Stop access"),null,(_,_)=>Safe(Stop));
        menu.Items.Add(T("Выход","Quit"),null,(_,_)=>Safe(async()=>{await Stop();exiting=true;tray.Dispose();Application.Current.Shutdown();}));
        tray.ContextMenuStrip?.Dispose();tray.ContextMenuStrip=menu;
        var body=new DockPanel();
        var side=new StackPanel{Width=218,Background=Surface};
        var mark=new Image{Source=Icon??System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon!.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(40,40)),Width=38,Height=38,Margin=new(0,0,10,0)};
        var logo=Line(mark,Label("ORDEX",24));logo.Margin=new(18,27,0,1);side.Children.Add(logo);
        var sub=Label("N E X U S    /    1.0",11,Faint);sub.Margin=new(23,0,0,31);side.Children.Add(sub);
        string[] icons=["\uE80F","\uE8CB","\uE9D5","\uE7F4","\uE772","\uE8B7","\uE9D9","\uE81C","\uE713"];
        for(int i=0;i<Sections.Length;i++){
            int route=i;var button=Btn("",()=>Draw(route),page==i);
            var icon=Label(icons[i],16,page==i?Brushes.White:Faint);icon.FontFamily=new("Segoe MDL2 Assets");icon.Width=30;
            var line=Line(icon,Label(Sections[i],14,page==i?Brushes.White:Ink));line.Width=164;
            button.Content=line;button.Padding=new(4,6,4,6);button.Margin=new(10,2,10,2);
            if(page!=i)button.Background=Surface;side.Children.Add(button);
        }
        DockPanel.SetDock(side,Dock.Left);body.Children.Add(side);
        var bottom=Label("",13,Faint);bottom.SetBinding(TextBlock.TextProperty,nameof(vm.Status));bottom.Margin=new(34,8,24,16);
        DockPanel.SetDock(bottom,Dock.Bottom);body.Children.Add(bottom);
        content=new StackPanel{Margin=new(34,25,34,10)};
        body.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Content=body;
        Add(Label(Environment.MachineName.ToUpperInvariant()+"    /    "+(vm.Host?.Network?.ToString()??T("ЛОКАЛЬНО","LOCAL")),12,Faint),Label(Sections[page],31),new Border{Height=16});
        switch(page){
            case 0:Overview();break;case 1:Sorting();break;case 2:Rules();break;case 3:Remote();break;
            case 4:Devices();break;case 5:Folders();break;case 6:Monitor();break;case 7:History();break;case 8:Settings();break;
        }
    }
}
