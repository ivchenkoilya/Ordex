using Ordex;
using System.Net;
static void Check(bool test,string name) {
    if(!test) throw new Exception(name);
    Console.WriteLine("PASS  "+name);
}
var root=Directory.CreateTempSubdirectory("ordex-");
try {
    var db=new Store(root.FullName);
    string desk=Directory.CreateDirectory(Path.Combine(root.FullName,"OneDrive","Desktop")).FullName;
    string P(string name)=>Path.Combine(desk,name);
    var sorter=new Sorter(desk,db);
    Directory.CreateDirectory(P("Games"));
    var game=P("Games/large.pak");
    // Sparse on Linux. Avoid allocating 100 GiB on NTFS CI.
    using(var fs=File.Create(game)) fs.SetLength(OperatingSystem.IsWindows()?1024:100L*1024*1024*1024);
    Directory.CreateDirectory(P("Images"));
    File.WriteAllText(P("Images/photo.jpg"),"existing");
    File.WriteAllText(P("photo.jpg"),"fresh");
    string[] ignored=["app.lnk","secret.url","document.crdownload","x.tmp","a.part","desktop.ini",".private","client.exe","skip.txt","new.unknown"];
    foreach(var k in ignored) File.WriteAllText(P(k),"x");
    for(int i=0;i<500;i++) File.WriteAllText(P($"деталь {i}.DXF"),"x");
    db.Save("rules",new[]{new Rule("txt","","","skip",0,true),new Rule("dxf","Drawings","Laser","деталь")});
    var list=sorter.Preview(true);
    Check(list.Count==501&&list.Count(x=>x.Category=="Drawings")==500&&!Directory.Exists(P("Laser")),"500 CAD, conflict and read-only preview");
    Check(sorter.Preview().Count==503,"manual review of programs and unknown formats");
    using(var fs=File.Open(P("деталь 0.DXF"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
    {
        var running=sorter.Apply(true);
        await Task.Delay(150); File.AppendAllText(P("деталь 1.DXF"),"more");
        var result=await running;
        Check(result.Moved==499&&result.Skipped==2,"locked and changing files skipped");
    }
    Check(File.ReadAllText(P("Images/photo (1).jpg"))=="fresh"&&File.ReadAllText(P("Images/photo.jpg"))=="existing","no overwrite");
    Check(ignored.All(x=>File.Exists(P(x)))&&File.Exists(game)&&sorter.Preview(true).Count==2,"no recursion, game untouched, partial files and shortcuts skipped");
    Check(new FileInfo(game).Length==(OperatingSystem.IsWindows()?1024:107374182400L),"game size unchanged");
    var record=sorter.History().First(e=>e.Item.Source==P("photo.jpg"));
    File.WriteAllText(P("photo.jpg"),"conflict");
    Check(!await sorter.Undo(record.Id),"undo conflict");
    File.Delete(P("photo.jpg"));
    Check(await sorter.Undo(record.Id)&&File.ReadAllText(P("photo.jpg"))=="fresh"&&!await sorter.Undo(record.Id),"undo once");
    Check(new Sorter(desk,new Store(root.FullName)).History().Count==499,"journal after restart");
    foreach(var bad in new[]{"../bad","/root","..\\x","a:b","CON","AUX.jpg","a//z","a. ","C:\\Windows","..","x\\..\\x"}) {
        try {Fence.Resolve(desk,bad,true); throw new Exception("accepted "+bad);} catch(UnauthorizedAccessException) {}
    }
    if(!OperatingSystem.IsWindows()) {
        Directory.CreateSymbolicLink(P("escape"),root.FullName);
        try {Fence.Resolve(desk,"escape/ordex.db"); throw new Exception("accepted symlink");} catch(UnauthorizedAccessException) {}
    }
    Check(Fence.Resolve(desk,"Games/large.pak")==Path.GetFullPath(game),"path boundary");
    var invite=new Invitation(); var now=DateTime.UtcNow;
    var token=invite.Issue(now);
    Check(invite.Redeem(token,now)&&!invite.Redeem(token,now),"single-use invitation");
    token=invite.Issue(now);
    Check(!invite.Redeem(token,now.AddMinutes(2)),"expiry");
    token=invite.Issue(now);
    for(int i=0;i<5;i++) invite.Redeem("wrong",now);
    Check(!invite.Redeem(token,now),"attempt limit");
    token=invite.Issue(now);
    int accepted=0;
    Parallel.For(0,32,i=>{if(invite.Redeem(token,now))Interlocked.Increment(ref accepted);});
    Check(accepted==1,"concurrent replay");
    bool Allowed(string peer)=>Fence.Local(IPAddress.Parse("192.168.3.8"),IPAddress.Parse("255.255.255.0"),IPAddress.Parse(peer));
    Check(Allowed("192.168.3.21")&&!Allowed("192.168.4.3")&&!Allowed("8.8.8.8")&&!Allowed("::1"),"LAN addresses only");
    await ShareTests.Run(db,root.FullName);
} finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); root.Delete(true); }
