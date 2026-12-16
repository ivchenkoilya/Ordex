using Ordex;
static class ShareTests
{
    static DefaultHttpContext Request(object? body=null)
    {
        var c=new DefaultHttpContext();
        c.Response.Body=new MemoryStream();
        if(body!=null)
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(body);
            c.Request.ContentLength=bytes.Length;c.Request.ContentType="application/json";
            c.Request.Body=new MemoryStream(bytes);
        }
        return c;
    }
    static void Check(bool success,string what)
    {
        if(!success)throw new IOException(what);
        Console.WriteLine("PASS  "+what);
    }
    public static async Task Run(Store db,string temp)
    {
        var folder=Directory.CreateDirectory(Path.Combine(temp,"shared")).FullName;
        db.Save("roots",new[]{folder});
        var service=new Shares(db,"test");
        async Task Command(object payload,Access rights)=>await service.Commands(Request(payload),rights,default);
        async Task Reject(object payload,Access rights,string name)
        {
            try{await Command(payload,rights);throw new Exception(name);}catch(UnauthorizedAccessException){Check(true,name);}
        }
        var write=Access.Files|Access.Write;
        await Reject(new{op="mkdir",path="0/abc"},Access.Files,"read-only cannot create");
        await Reject(new{op="delete",path="0",confirmed=true},write|Access.Delete,"root protected from deletion");
        await Reject(new{op="list",path="0/../Desktop"},write,"reject traversal from HTTP");
        await Reject(new{op="list",path="1"},write,"reject unknown root");
        await Command(new{op="mkdir",path="0/abc"},write);
        const int mb=1024*1024;
        var block=RandomNumberGenerator.GetBytes(mb);
        var id=Guid.NewGuid();
        async Task<DefaultHttpContext> Put(long offset,byte[] buf,CancellationToken cancel=default)
        {
            var c=Request(); c.Request.Body=new MemoryStream(buf);c.Request.ContentLength=buf.Length;
            c.Request.QueryString=new QueryString($"?path=0/abc/data.dat&id={id}&total={mb*64}&offset={offset}");
            await service.Upload(c,cancel);return c;
        }
        await Put(0,block);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        try {await Put(mb,block,cts.Token);throw new Exception();}catch(OperationCanceledException){}
        var res=await Put(0,[]);
        Check(JsonDocument.Parse(((MemoryStream)res.Response.Body).ToArray()).RootElement.GetProperty("offset").GetInt64()==mb,"interrupted upload reports actual offset");
        for(int i=1;i<64;i++)await Put(i*mb,block);
        string dest=Path.Combine(folder,"abc","data.dat");
        Check(new FileInfo(dest).Length==64*mb&&Directory.GetFiles(Path.GetDirectoryName(dest)!).Length==1,"64 MiB uploaded in 1 MiB chunks");
        Check((await Put(0,block)).Response.StatusCode==409,"upload cannot overwrite");
        var stamp=new DateTimeOffset(File.GetLastWriteTimeUtc(dest)).ToUnixTimeMilliseconds();
        var get=Request();
        get.Request.QueryString=new QueryString($"?path=0/abc/data.dat&time={stamp}&offset={63*mb}");
        await service.Download(get,default);
        Check(((MemoryStream)get.Response.Body).ToArray().SequenceEqual(block),"resumed download exact final MiB");
        await Reject(new{op="delete",path="0/abc/data.dat",confirmed=false},write|Access.Delete,"delete needs confirmation");
        await Reject(new{op="delete",path="0/abc/data.dat",confirmed=true},write,"delete requires separate right");
        await Command(new{op="move",path="0/abc/data.dat",to="0/new.dat"},write);
        Check(File.Exists(Path.Combine(folder,"new.dat"))&&!File.Exists(dest),"rename / move");
    }
}
