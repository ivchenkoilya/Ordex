using System.ComponentModel;
using System.Windows.Threading;
namespace Ordex;

sealed class Dashboard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public readonly Store Db=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Ordex"));
    public readonly Sorter Sorter;
    public readonly Metrics Metrics=new();
    public bool English,Light;
    public Host? Host;
    public string T(string ru,string en)=>English?en:ru;
    public int Mode {get=>Db.Get("mode",0);set{Db.Save("mode",value);next=DateTime.Now.AddMinutes(Interval);}}
    public bool Paused {get=>Db.Get("pause",false);set=>Db.Save("pause",value);}
    public int Interval=>Db.Get("interval",30);
    string status="";
    public string Status {get=>status;set{status=value;PropertyChanged?.Invoke(this,new(nameof(Status)));}}
    DateTime next;
    long queued;
    bool running;
    readonly FileSystemWatcher? watcher;
    public Dashboard()
    {
        English=Db.Get("en",false);Light=Db.Get("light",false);
        var path=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if(string.IsNullOrEmpty(path))throw new DirectoryNotFoundException("Desktop");
        Sorter=new(path,Db);
        next=DateTime.Now.AddMinutes(Interval);
        if(Directory.Exists(path)){
            watcher=new(path){IncludeSubdirectories=false,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
            watcher.Created+=Changed;watcher.Changed+=Changed;watcher.Renamed+=Changed;watcher.Error+=(_,_)=>Queue();watcher.EnableRaisingEvents=true;
        }
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        timer.Tick+=async (_,_)=>{
            if(running||Paused)return;
            var due=Interlocked.Read(ref queued);
            if(Mode==1&&due!=0&&Environment.TickCount64>=due||Mode==2&&DateTime.Now>=next){
                Interlocked.CompareExchange(ref queued,0,due);
                next=DateTime.Now.AddMinutes(Interval);await Run(true,null);
            }
        };
        timer.Start();Queue();
    }
    void Changed(object sender,FileSystemEventArgs e)=>Queue();
    public void Queue()=>Interlocked.Exchange(ref queued,Environment.TickCount64+2500);
    public async Task Run(bool auto,List<Move>? selected){
        if(running)return;
        running=true;
        try{
            Status=T("Проверка файлов…","Checking files…");
            var result=await Task.Run(()=>Sorter.Apply(auto,selected));
            Status=T($"Перемещено {result.Moved}   ·   Пропущено {result.Skipped}",$"Moved {result.Moved}   ·   Skipped {result.Skipped}");
        }catch(Exception e){Status=e.Message;}
        finally{running=false;}
    }
    public async Task Restore(long id)
    {
        Paused=true;
        bool ok=await Task.Run(()=>Sorter.Undo(id));
        Status=ok?T("Восстановлено. Автосортировка на паузе.","Restored. Automatic sorting paused."):T("Конфликт или файл изменён. Сортировка на паузе.","Conflict or modified file. Sorting paused.");
    }
}
