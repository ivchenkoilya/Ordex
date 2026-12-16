using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Ordex;

public sealed class Store
{
    readonly string connection;
    public Store(string folder)
    {
        Directory.CreateDirectory(folder);
        connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder,"ordex.db"), Pooling = false }.ToString();
        Run("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS config(k TEXT PRIMARY KEY, v TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS journal(id INTEGER PRIMARY KEY, stamp TEXT, src TEXT, dst TEXT,
                category TEXT, bytes INTEGER, modified INTEGER, state TEXT);
            CREATE TABLE IF NOT EXISTS events(id INTEGER PRIMARY KEY, stamp TEXT, message TEXT);
            """);
    }
    SqliteConnection Open() { var c=new SqliteConnection(connection); c.Open(); return c; }
    static SqliteCommand Command(SqliteConnection c,string sql,object[] args)
    {
        var cmd=c.CreateCommand(); cmd.CommandText=sql;
        for(var i=0;i<args.Length;i++) cmd.Parameters.AddWithValue("@p"+i,args[i]);
        return cmd;
    }
    public long Run(string sql,params object[] args)
    {
        using var c=Open(); using var cmd=Command(c,sql,args);
        cmd.ExecuteNonQuery(); cmd.CommandText="SELECT last_insert_rowid();";
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
    public List<T> Query<T>(string sql,Func<SqliteDataReader,T> read,params object[] args)
    {
        using var c=Open(); using var cmd=Command(c,sql,args); using var r=cmd.ExecuteReader();
        var rows=new List<T>(); while(r.Read()) rows.Add(read(r)); return rows;
    }
    public void Save<T>(string key,T value)=>Run("INSERT OR REPLACE INTO config VALUES(@p0,@p1)",key,JsonSerializer.Serialize(value));
    public T Get<T>(string key,T fallback)
    {
        var s=Query("SELECT v FROM config WHERE k=@p0",r=>r.GetString(0),key).FirstOrDefault();
        return s==null?fallback:JsonSerializer.Deserialize<T>(s)??fallback;
    }
    public void Log(string message)=>Run("INSERT INTO events(stamp,message) VALUES(datetime('now','localtime'),@p0)",message);
    public List<string> Events()=>Query("SELECT stamp,message FROM events ORDER BY id DESC LIMIT 300",r=>r.GetString(0)+"    "+r.GetString(1));
}

public sealed record Rule(string Extensions,string Category,string Folder,string Contains="",long MinKb=0,bool Exclude=false);
public sealed record Move(string Source,string Destination,string Category,long Bytes,long Modified);
public sealed record Entry(long Id,string Time,Move Item,string State);
public sealed record Result(int Moved,int Skipped);
