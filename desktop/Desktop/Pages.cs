using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QRCoder;
using Microsoft.Win32;

namespace Ordex;
sealed partial class Shell
{
    string Mode=>vm.Paused?T("Пауза","Paused"):(vm.English?new[]{"Manual","Automatic","Scheduled"}:new[]{"Вручную","Автоматически","Расписание"})[vm.Mode];
    void Overview()
    {
        var rows=vm.Sorter.History().Where(r=>r.State=="moved").ToArray();
        Card(Label(T("Рабочий стол","Desktop")+"    /    "+Mode,18),Label(vm.Sorter.Root,13,Faint),
            Label(rows.Length+"   "+T("перемещено","moved"),30),Label(string.Join("     ",rows.GroupBy(x=>x.Item.Category).Select(g=>g.Key+"  "+g.Count())),13,Faint),
            Line(Btn(T("Разобрать файлы","Review files"),()=>Draw(1),true),Btn(T("История","History"),()=>Draw(7))));
        Card(Label(T("Удалённый доступ","Remote access"),18),
            Label(vm.Host?.Active??vm.Host?.Network?.ToString()??T("Выключен","Off"),16,Faint),
            Line(Btn(T("Подключить смартфон","Connect phone"),()=>Draw(3),true),Btn(T("Права устройств","Device permissions"),()=>Draw(4))));
        foreach(var entry in Db.Events().Take(3))Add(Label(entry,13,Faint));
    }
    void Sorting()
    {
        var minutes=Field(vm.Interval.ToString(),80);
        void SetMode(int mode){
            if(!int.TryParse(minutes.Text,out int n)||n is <1 or >1440){vm.Status="1 – 1440";return;}
            Db.Save("interval",n);vm.Mode=mode;vm.Paused=false;vm.Queue();Draw();
        }
        Card(Label(Mode,19),Label(vm.Sorter.Root,14,Faint),
            Line(Btn(T("Вручную","Manual"),()=>SetMode(0)),Btn(T("Автоматически","Auto"),()=>SetMode(1)),
            Btn(vm.Paused?T("Продолжить","Resume"):T("Пауза","Pause"),()=>{vm.Paused=!vm.Paused;vm.Queue();Draw();})),
            Line(minutes,Btn(T("По расписанию, мин","Schedule, minutes"),()=>SetMode(2))),
            Label(T("Автоматически пропускаем программы, неизвестные форматы и файлы от 2 ГБ. Проверь список перед ручной сортировкой.",
                "Automatic mode skips programs, unknown types and files of 2 GiB or more. Check the list before moving."),13,Faint));
        var plan=vm.Sorter.Preview();var automatic=vm.Sorter.Preview(true).ToHashSet();
        var boxes=plan.Select(m=>(m,box:Check(Path.GetFileName(m.Source)+"    →    "+Path.GetRelativePath(vm.Sorter.Root,m.Destination),automatic.Contains(m)))).ToList();
        Add(Label(T("Предпросмотр","Preview")+"   /   "+plan.Count,19),
            Line(Btn(T("Переместить выбранные","Move selected"),()=>Safe(async()=>{
                var selected=boxes.Where(x=>x.box.IsChecked==true).Select(x=>x.m).ToList();
                if(selected.Count>0&&Ask(T("Переместить файлов: ","Move files: ")+selected.Count+"?")){await vm.Run(false,selected);Draw(1);}
            }),true),Btn(T("Обновить","Refresh"),()=>Draw())));
        foreach(var item in boxes) Add(item.box);
    }
    void Rules()
    {
        var rules=vm.Sorter.Rules;
        TextBox extensions=Field("dxf dwg"),category=Field("CAD"),folder=Field("CAD"),contains=Field(""),min=Field("0",90);
        var exclude=Check(T("Исключить","Exclude"),false);
        Card(Label(T("Новое правило","New rule"),18),
            Label(T("Расширения через пробел     /     Категория     /     Папка на рабочем столе","Extensions separated by spaces     /     Category     /     Desktop subfolder"),13,Faint),
            Line(extensions,category,folder),Label(T("Имя содержит     /     Минимум КБ","Name contains     /     Minimum KB"),13,Faint),
            Line(contains,min,exclude),Line(Btn(T("Сохранить с высшим приоритетом","Save at top priority"),()=>{
                if(exclude.IsChecked!=true)Fence.CheckName(folder.Text);
                if(!long.TryParse(min.Text,out long kb)||kb<0||string.IsNullOrWhiteSpace(extensions.Text)||string.IsNullOrWhiteSpace(category.Text)){vm.Status=T("Проверь поля","Check fields");return;}
                rules.Insert(0,new(extensions.Text,category.Text,folder.Text,contains.Text,kb,exclude.IsChecked==true));Db.Save("rules",rules);Draw();
            },true)));
        foreach(var r in rules)Add(Line(Btn("×",()=>{rules.Remove(r);Db.Save("rules",rules);Draw();}),Label($"{r.Extensions}   →   {(r.Exclude?T("Исключение","Excluded"):r.Category+" / "+r.Folder)}     {r.Contains}  ≥ {r.MinKb} KB")));
        Add(Label(T("Стандартные категории","Default categories"),18));
        foreach(var r in Sorter.Defaults)Add(Label((vm.English?r.Folder:r.Category)+"    /    "+r.Extensions,14,Faint));
    }
    void History()
    {
        foreach(var e in vm.Sorter.History().Take(500)){
            var line=Line(Label(e.Time+"    "+e.State,13,Faint));
            if(e.State!="restored")line.Children.Add(Btn(T("Вернуть","Restore"),()=>Safe(async()=>{await vm.Restore(e.Id);Draw(7);})));
            Card(line,Label(e.Item.Source+"    →    "+e.Item.Destination));
        }
        foreach(var s in Db.Events())Add(Label(s,13,Faint));
    }
    async Task Stop()
    {
        var h=vm.Host;vm.Host=null;
        if(h!=null)await h.Stop();
        Indicate(null);Draw();
    }
    void Indicate(string? name)
    {
        Dispatcher.Invoke(()=>{
            var old=badge;badge=null;old?.Close();
            tray.Text=name==null?"ORDEX":"ORDEX · "+name;
            if(name==null)return;
            Draw(3);
            var b=Btn(T("Отключить","Disconnect"),()=>Safe(Stop),true);
            badge=new Window{Topmost=true,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                SizeToContent=SizeToContent.WidthAndHeight,Background=Surface,ShowInTaskbar=true,Title="ORDEX · "+name,
                Content=new Border{Padding=new(12,5,6,5),BorderThickness=new(2),BorderBrush=Accent,Child=Line(Label("ORDEX  /  "+name+"     "),b)},
                Left=SystemParameters.WorkArea.Left+12,Top=SystemParameters.WorkArea.Top+12};
            var current=badge;
            current.Closing+=(_,e)=>{if(vm.Host?.Active!=null&&badge==current){e.Cancel=true;Dispatcher.InvokeAsync(()=>Safe(Stop));}};
            current.Show();
        });
    }
    void Remote()
    {
        if(vm.Host?.Network==null){
            var adapters=Adapter.All();
            Card(Label(T("Только локальная сеть","Local network only"),20),Label(T("Выбери адрес частной сети. Доступ отключается при выходе из ORDEX.","Choose a private address. Quitting ORDEX stops all access."),14,Faint));
            if(adapters.Length==0)Add(Label(T("Подключи Wi-Fi или Ethernet","Connect Wi-Fi or Ethernet")));
            foreach(var a in adapters)Add(Line(Btn(T("Включить  /  ","Enable  /  ")+a,()=>Safe(async()=>{
                if(vm.Host!=null)return;
                var h=new Host(Db,peer=>Dispatcher.Invoke(()=>{Reveal();return Ask(T("Разрешить просмотр экрана?","Allow screen viewing?")+"\n"+peer);}),Indicate);
                vm.Host=h;
                try{await h.Start(a);Draw(3);}catch{vm.Host=null;await h.Stop();throw;}
            }),true)));
            return;
        }
        Card(Label(vm.Host.Active??T("Ожидание устройства","Waiting for phone"),20),
            Line(Btn(T("Отключить доступ","Stop access"),()=>Safe(Stop),true),Btn(T("Права","Permissions"),()=>Draw(4))));
        if(vm.Host.Active!=null)return;
        var qr=new Image{Width=280,Height=280,HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,12,0,12)};
        var note=Label("",13,Faint);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(120)};
        timer.Tick+=(_,_)=>{timer.Stop();qr.Source=null;note.Text=T("Код истёк","Expired");};
        Add(Line(Btn(T("Показать одноразовый QR","Show single-use QR"),()=>{
            timer.Stop();
            var bytes=PngByteQRCodeHelper.GetQRCode(vm.Host.QR(),QRCodeGenerator.ECCLevel.M,9);
            using var stream=new MemoryStream(bytes);
            var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();qr.Source=image;
            note.Text=T("Открой ORDEX на телефоне. Код действует 2 минуты.","Open ORDEX on your phone. The code expires in two minutes.");
            timer.Start();
        })),note,qr);
    }
    void Devices()
    {
        var devices=Db.Get("devices",new List<Device>());
        Add(Label(T("Изменение прав прерывает текущий сеанс. Ввод даёт полный контроль обычного рабочего стола.","Changing permissions ends the session. Input gives full control of the interactive desktop."),14,Faint));
        if(devices.Count==0)Add(Btn(T("Подключить устройство","Pair a device"),()=>Draw(3)));
        foreach(var d in devices){
            var name=Field(d.Name,245);
            var labels=vm.English?new[]{"View","Input","Files","Write","Delete","System actions","Metrics","Clipboard"}:
                new[]{"Экран","Ввод","Файлы","Запись","Удаление","Действия системы","Показатели","Буфер обмена"};
            var options=Enum.GetValues<Access>().Select((a,i)=>(a,c:Check(labels[i],d.Rights.HasFlag(a)))).ToArray();
            void Save(){
                if(vm.Host!=null)vm.Host.DevicesChanged(devices);else Db.Save("devices",devices);
                Draw();
            }
            Card(name,Line(options.Select(x=>x.c).ToArray()),Line(Btn(T("Сохранить","Save"),()=>{
                var allowed=options.Where(x=>x.c.IsChecked==true).Aggregate((Access)0,(r,x)=>r|x.a);
                devices[devices.IndexOf(d)]=d with {Name=name.Text[..Math.Min(40,name.Text.Length)],Rights=allowed};Save();
            },true),Btn(T("Отозвать доступ","Revoke"),()=>{if(Ask(d.Name+"?")){devices.Remove(d);Save();}})));
        }
    }
    void Folders()
    {
        void List(string key,string title,bool exe){
            var entries=Db.Get(key,new List<string>());
            void Save(){Db.Save(key,entries);Safe(Stop);}
            Add(Label(title,18),Line(Btn(T("Добавить","Add"),()=>{
                string path;
                if(exe){var dialog=new OpenFileDialog{Filter="Applications|*.exe"};if(dialog.ShowDialog()!=true)return;path=dialog.FileName;}
                else{
                    var dialog=new OpenFolderDialog();if(dialog.ShowDialog()!=true)return;path=dialog.FolderName;
                    if(Path.GetPathRoot(path)==path||path.StartsWith(@"\\")||!Sorter.SafeItem(new DirectoryInfo(path)))throw new UnauthorizedAccessException();
                }
                if(!entries.Contains(path,StringComparer.OrdinalIgnoreCase)&&Ask(title+"\n"+path+"?")){entries.Add(path);Save();}
            },true)));
            foreach(var p in entries)Add(Line(Btn("×",()=>{entries.Remove(p);Save();}),Label(p)));
        }
        Add(Label(T("Изменение списка выключает удалённый доступ. Открывай только отдельные папки с данными.","Changing these lists stops remote access. Share dedicated data folders only."),14,Faint));
        List("roots",T("Доступные папки","Shared folders"),false);
        List("programs",T("Разрешённые приложения","Approved apps"),true);
        Add(Label(T("Передачи","Transfers"),18));
        foreach(var item in Db.Events().Where(x=>x.Contains("Upload ·")||x.Contains("Download ·")))Add(Label(item,13,Faint));
    }
    void Monitor()
    {
        var values=Label("",16);var disks=Label("",14,Faint);
        var chart=new System.Windows.Shapes.Polyline{Stroke=Accent,StrokeThickness=3,Stretch=Stretch.None};
        var canvas=new Canvas{Background=Tile,Height=145,ClipToBounds=true};
        canvas.Children.Add(chart);
        var series=new List<double>();
        canvas.MouseMove+=(_,e)=>{if(series.Count>0)canvas.ToolTip=$"CPU  {series[Math.Clamp((int)(e.GetPosition(canvas).X*60/canvas.ActualWidth),0,series.Count-1)]:F1}%";};
        Card(Label("CPU   /   120 s",18),canvas,values,disks);
        var timer=graphTimer=new(){Interval=TimeSpan.FromSeconds(2)};
        bool busy=false;
        async void Tick(){
            if(busy)return;busy=true;
            try{
                var s=await Task.Run(vm.Metrics.Read);
                string N(double? n)=>n==null?"—":n.Value.ToString("F1");
                if(s.Cpu!=null){series.Add(s.Cpu.Value);if(series.Count>60)series.RemoveAt(0);}
                chart.Points=new PointCollection(series.Select((v,i)=>new Point(i*canvas.ActualWidth/60,142-1.4*v)));
                values.Text=$"CPU    {N(s.Cpu)} %   ·   {s.MHz?.ToString()??"—"} MHz   ·   {N(s.CpuTemp)} °C\nGPU 3D    {N(s.Gpu)} %   ·   {N(s.VramMB)} MiB   ·   {N(s.GpuTemp)} °C\nRAM    {s.UsedGB:F1} / {s.TotalGB:F1} GiB\nLAN    {N(s.NetworkKB)} KiB/s   ·   {TimeSpan.FromSeconds(s.Uptime):g}";
                disks.Text=T("Свободно   ","Free   ")+string.Join("    ",s.Disks.Select(x=>{var j=JsonSerializer.SerializeToElement(x);return j.Str("name")+" "+j.GetProperty("free").GetDouble().ToString("F1")+" GiB";}))+"\n"+T("—  нет данных","—  unavailable");
            }catch(Exception e){vm.Status=e.Message;}finally{busy=false;}
        }
        timer.Tick+=(_,_)=>Tick();timer.Start();Tick();
    }
    void Settings()
    {
        Card(Label(T("Внешний вид","Appearance"),18),Line(Btn(vm.Light?T("Тёмная тема","Dark theme"):T("Светлая тема","Light theme"),()=>{Db.Save("light",vm.Light=!vm.Light);Draw();}),
            Btn(vm.English?"Русский":"English",()=>{Db.Save("en",vm.English=!vm.English);Draw();})));
        const string key=@"Software\Microsoft\Windows\CurrentVersion\Run";
        using var reg=Registry.CurrentUser.OpenSubKey(key);
        bool auto=reg?.GetValue("ORDEX")!=null;
        Card(Label(T("Запуск при входе в Windows","Start at sign-in"),18),Line(Btn(auto?T("Отключить","Disable"):T("Включить","Enable"),()=>{
            using var value=Registry.CurrentUser.CreateSubKey(key);
            if(auto)value.DeleteValue("ORDEX",false);else value.SetValue("ORDEX","\""+Environment.ProcessPath+"\" --tray");Draw();
        })));
        Card(Label("NVIDIA NVENC  /  FFmpeg",18),Label(Db.Get("encoder",T("JPEG по умолчанию","JPEG by default")),14,Faint),
            Line(Btn(T("Выбрать ffmpeg.exe","Select ffmpeg.exe"),()=>{
                var dialog=new OpenFileDialog{Filter="FFmpeg|ffmpeg.exe"};
                if(dialog.ShowDialog()==true&&Path.GetFileName(dialog.FileName).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase)&&Ask(T("Запускать доверенный кодировщик?","Run trusted encoder?")+"\n"+dialog.FileName)){
                    Db.Save("encoder",dialog.FileName);Draw();
                }
            }),Btn("JPEG",()=>{Db.Save("encoder","");Draw();})));
    }
}
