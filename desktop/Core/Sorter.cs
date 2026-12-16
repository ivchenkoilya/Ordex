using System.Text.RegularExpressions;

namespace Ordex;

public sealed class Sorter(string root,Store db)
{
    public static readonly Rule[] Defaults = [
        new("png jpg jpeg webp bmp gif svg","Изображения","Images"),
        new("mp4 mov mkv avi","Видео","Videos"),
        new("mp3 wav flac ogg","Музыка","Music"),
        new("pdf docx txt xlsx pptx","Документы","Documents"),
        new("apk aab","Android","Android"),new("zip rar 7z tar","Архивы","Archives"),
        new("exe msi msix","Программы","Programs"),
        new("dxf dwg step stl","Чертежи","CAD"),
        new("html css js ts py json jsx tsx cpp h cs java kt rs go xml sql sh","Код","Code"),
        new("*","Остальное","Other")
    ];
    static readonly HashSet<string> Ignore = new(
        "lnk url appref-ms website scf crdownload partial part tmp temp download opdownload filepart aria2 torrent !ut !qb bak swp ini sys dll pdb pak vpk pck sav acf manifest bin iso".Split(),StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim mutex=new(1,1);
    public string Root {get;}=Path.GetFullPath(root);
    public List<Rule> Rules=>db.Get("rules",new List<Rule>());
    static bool Matches(Rule r, FileInfo file,string ext)=>
        (r.Extensions=="*"||r.Extensions.Split([' ',',',';'],StringSplitOptions.RemoveEmptyEntries)
            .Any(s=>s.TrimStart('.').Equals(ext,StringComparison.OrdinalIgnoreCase)))
        && file.Name.Contains(r.Contains,StringComparison.OrdinalIgnoreCase) && file.Length/1024>=r.MinKb;

    public static bool SafeItem(FileSystemInfo f)=> f.Exists &&
        (f.Attributes & (FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Temporary))==0;
    bool HasGameMarkers()=>Directory.EnumerateFileSystemEntries(Root).Any(x=>
        Regex.IsMatch(Path.GetFileName(x),@"(?i)^(steamapps|engine|binaries|content|gamedata|.*_data|unityplayer\.dll|steam_api.*\.dll|.*\.pak)$"));

    public List<Move> Preview(bool automatic=false)
    {
        var plan=new List<Move>(); var rules=Rules;
        if(!Directory.Exists(Root)||HasGameMarkers()) return plan;
        foreach(var file in new DirectoryInfo(Root).EnumerateFiles("*",SearchOption.TopDirectoryOnly))
        {
            try
            {
                var ext=file.Extension.TrimStart('.').ToLowerInvariant();
                if(!SafeItem(file)||Ignore.Contains(ext)||file.Name.StartsWith('.')||file.Name.StartsWith('~')
                    ||Regex.IsMatch(file.Name,@"(?i)(\.part\d*$|\.crdownload\.|\.download\.|\.tmp\.|^desktop\.ini$)")
                    || File.Exists(file.FullName+".aria2") || File.Exists(file.FullName+".part")) continue;
                // Unknown executables, game data and large disk images require explicit manual review.
                if(automatic && (ext is "exe" or "msi" or "msix" or "bat" or "cmd" or "com" or "ps1"
                    || file.Length>=2L*1024*1024*1024 || Regex.IsMatch(file.Name,"(?i)game|steam|epic|gog|launcher|unreal|unity|minecraft|rustclient"))) continue;
                if(rules.Any(r=>r.Exclude&&Matches(r,file,ext))) continue;
                var rule=rules.Concat(Defaults).First(r=>!r.Exclude&&Matches(r,file,ext));
                if(automatic && rule.Extensions=="*") continue;
                var dir=Fence.Resolve(Root,rule.Folder,true);
                if(File.Exists(dir)) continue;
                var dst=Path.Combine(dir,file.Name);
                for(int i=1;File.Exists(dst)||Directory.Exists(dst);i++)
                    dst=Path.Combine(dir,$"{Path.GetFileNameWithoutExtension(file.Name)} ({i}){file.Extension}");
                plan.Add(new(file.FullName,dst,rule.Category,file.Length,file.LastWriteTimeUtc.Ticks));
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return plan;
    }

    static bool Stable(Move m,string path)
    {
        var f=new FileInfo(path);
        if(!SafeItem(f)||f.Length!=m.Bytes||f.LastWriteTimeUtc.Ticks!=m.Modified) return false;
        using var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None);
        return locked.Length==m.Bytes;
    }
    public async Task<Result> Apply(bool automatic=false,IReadOnlyList<Move>? approved=null)
    {
        await mutex.WaitAsync();
        try
        {
            var allowed=approved?.ToHashSet();
            var items=Preview(automatic).Where(m=>allowed==null||allowed.Contains(m)).ToList();
            var count=0;
            if(items.Count>0) await Task.Delay(1500).ConfigureAwait(false);
            if(HasGameMarkers()) return new(0,items.Count);
            foreach(var m in items)
            {
                try
                {
                    if(!Stable(m,m.Source)||File.Exists(m.Destination)||Directory.Exists(m.Destination)) continue;
                    var dir=Path.GetDirectoryName(m.Destination)!;
                    Fence.Resolve(Root,Path.GetRelativePath(Root,dir),true);
                    Directory.CreateDirectory(dir);
                    Fence.Resolve(Root,Path.GetRelativePath(Root,dir));
                    long id=db.Run("INSERT INTO journal(stamp,src,dst,category,bytes,modified,state) VALUES(datetime('now','localtime'),@p0,@p1,@p2,@p3,@p4,'pending')",
                        m.Source,m.Destination,m.Category,m.Bytes,m.Modified);
                    File.Move(m.Source,m.Destination,false);
                    db.Run("UPDATE journal SET state='moved' WHERE id=@p0",id); count++;
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException) { db.Log(e.Message); }
            }
            return new(count,(approved?.Count??items.Count)-count);
        }
        finally {mutex.Release();}
    }
    public List<Entry> History()=>db.Query("SELECT * FROM journal ORDER BY id DESC",r=>new Entry(r.GetInt64(0),r.GetString(1),
        new(r.GetString(2),r.GetString(3),r.GetString(4),r.GetInt64(5),r.GetInt64(6)),r.GetString(7)));
    public async Task<bool> Undo(long id)
    {
        await mutex.WaitAsync();
        try
        {
            var row=History().FirstOrDefault(e=>e.Id==id&&e.State is "moved" or "pending");
            if(row==null) return false;
            var m=row.Item;
            if(Path.GetDirectoryName(m.Source)!=Root||File.Exists(m.Source)||Directory.Exists(m.Source)) return false;
            Fence.Resolve(Root,Path.GetRelativePath(Root,m.Destination));
            if(!Stable(m,m.Destination)) return false;
            File.Move(m.Destination,m.Source,false);
            db.Run("UPDATE journal SET state='restored' WHERE id=@p0",id);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { db.Log(e.Message); return false; }
        finally {mutex.Release();}
    }
}
