using Microsoft.VisualBasic.FileIO;
namespace Ordex;

sealed class Shares(Store db,string owner)
{
    readonly SemaphoreSlim writer=new(1,1);
    public string[] Roots=>db.Get("roots",Array.Empty<string>());
    string PathFor(string relative,bool create=false)
    {
        var parts=relative.Split('/',2);
        var roots=Roots;
        if(!int.TryParse(parts[0],out var n)||n<0||n>=roots.Length) throw new UnauthorizedAccessException();
        return Fence.Resolve(roots[n],parts.Length==1?"":parts[1],create);
    }
    static void CheckTarget(string path)
    {
        if(!path.Contains('/')||path.EndsWith('/')||path.Contains('\\'))throw new UnauthorizedAccessException();
        if(new[]{".lnk",".scf",".url",".website",".cmd",".bat",".ps1",".vbs",".hta",".js",".exe",".com",".msi",".dll",".scr",".reg",".cpl",".pif",".inf",".sys"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase)
           ||Path.GetFileName(path).Equals("desktop.ini",StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException();
    }
    public async Task Commands(HttpContext c,Access rights,CancellationToken cancel)
    {
        if(c.Request.ContentLength is null or >16384) throw new InvalidDataException();
        var j=await c.Request.ReadFromJsonAsync<JsonElement>(cancel);
        var op=j.Str("op");var path=j.Str("path");
        if(op=="list")
        {
            if(path=="") {
                await c.Response.WriteAsJsonAsync(Roots.Select((x,i)=>new{path=i.ToString(),name=Path.GetFileName(x),dir=true,size=0,time=0}),cancel);
                return;
            }
            var directory=new DirectoryInfo(PathFor(path));
            var items=directory.EnumerateFileSystemInfos().Where(f=>Sorter.SafeItem(f)&&!f.Name.StartsWith('.')).Select(f=>new {
                path=path+"/"+f.Name,name=f.Name,dir=f is DirectoryInfo,size=f is FileInfo fi?fi.Length:0,time=new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds()
            });
            await c.Response.WriteAsJsonAsync(items,cancel); return;
        }
        if(!rights.HasFlag(Access.Write)) throw new UnauthorizedAccessException();
        await writer.WaitAsync(cancel);
        try {
            CheckTarget(path);
            string src=PathFor(path,op=="mkdir");
            cancel.ThrowIfCancellationRequested();
            switch(op)
            {
                case "mkdir": Directory.CreateDirectory(src);break;
                case "move":case "copy":
                    var to=j.Str("to");CheckTarget(to);string dst=PathFor(to,true);
                    if(op=="copy") {
                        await using var a=File.OpenRead(src);
                        await using var b=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                        await a.CopyToAsync(b,cancel);
                    } else if(Directory.Exists(src))Directory.Move(src,dst);
                    else File.Move(src,dst,false);
                    break;
                case "delete" when rights.HasFlag(Access.Delete)&&j.Flag("confirmed"):
                    if(Directory.Exists(src)) {
                        if(Directory.EnumerateFileSystemEntries(src).Any()) throw new IOException();
                        Directory.Delete(src,false);
                    } else FileSystem.DeleteFile(src,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin);
                    break;
                default:throw new UnauthorizedAccessException();
            }
            db.Log(op+" · "+src); await c.Response.WriteAsJsonAsync(new{ok=true},cancel);
        } finally {writer.Release();}
    }
    public async Task Download(HttpContext c,CancellationToken token)
    {
        var path=PathFor(c.Request.Query["path"].ToString());
        await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        var stamp=new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeMilliseconds().ToString();
        if(c.Request.Query["time"]!=stamp){c.Response.StatusCode=409;return;}
        var offset=long.Parse(c.Request.Query["offset"].ToString());
        if(offset<0||offset>input.Length){c.Response.StatusCode=416;return;}
        input.Position=offset;c.Response.ContentLength=input.Length-offset;
        c.Response.ContentType="application/octet-stream";
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,c.RequestAborted);
        await input.CopyToAsync(c.Response.Body,65536,linked.Token);
        db.Log("Download · "+path);
    }
    public async Task Upload(HttpContext c,CancellationToken token)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,c.RequestAborted);
        var ct=linked.Token;
        await writer.WaitAsync(ct);
        try
        {
            var q=c.Request.Query;
            string relative=q["path"].ToString();CheckTarget(relative);
            var dst=PathFor(relative,true);
            if(File.Exists(dst)||Directory.Exists(dst)) {c.Response.StatusCode=409;return;}
            var total=long.Parse(q["total"].ToString());var offset=long.Parse(q["offset"].ToString());
            var id=Guid.Parse(q["id"].ToString());
            var suffix=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{owner}|{relative}|{total}|{id}")));
            var temp=Path.Combine(Path.GetDirectoryName(dst)!,".ordex-"+suffix+".part");
            if(new FileInfo(temp).LinkTarget!=null||Directory.Exists(temp)) throw new UnauthorizedAccessException();
            var length=c.Request.ContentLength??throw new InvalidDataException();
            if(total<0||length>4194304)throw new InvalidDataException();
            long next;
            await using(var stream=new FileStream(temp,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,65536,true))
            {
                if(offset!=stream.Length) {await c.Response.WriteAsJsonAsync(new{offset=stream.Length},ct);return;}
                if(length>total-offset) throw new InvalidDataException();
                stream.Position=offset; await c.Request.Body.CopyToAsync(stream,65536,ct);
                next=stream.Position;
            }
            ct.ThrowIfCancellationRequested();
            if(next==total){File.Move(temp,dst,false);db.Log("Upload · "+dst);}
            await c.Response.WriteAsJsonAsync(new{offset=next},ct);
        }finally {writer.Release();}
    }
}
