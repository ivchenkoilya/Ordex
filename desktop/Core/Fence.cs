using System.Text.RegularExpressions;
using System.Net;
using System.Security.Cryptography;

namespace Ordex;

public static class Fence
{
    public static void CheckName(string part)
    {
        if(string.IsNullOrWhiteSpace(part)||part.StartsWith('.')||part.EndsWith(' ')||part.EndsWith('.')
           ||part.Length>240||part.Any(c=>c<32||"<>:\"/\\|?*".Contains(c))
           ||Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\s*\.|$)",RegexOptions.IgnoreCase))
            throw new UnauthorizedAccessException("Invalid path component");
    }
    public static string Resolve(string root,string relative,bool newLeaf=false)
    {
        if(!Path.IsPathFullyQualified(root)||relative.Length>4096||Path.IsPathRooted(relative))
            throw new UnauthorizedAccessException();
        var path=Path.GetFullPath(root);
        if(!Directory.Exists(path)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new UnauthorizedAccessException();
        if(relative=="") return path;
        var parts=relative.Replace('\\','/').Split('/');
        foreach(var part in parts) CheckName(part);
        for(int i=0;i<parts.Length;i++)
        {
            path=Path.Combine(path,parts[i]);
            try
            {
                var attr=File.GetAttributes(path);
                if((attr&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))!=0)
                    throw new UnauthorizedAccessException();
            }
            catch(FileNotFoundException) when(newLeaf&&i==parts.Length-1) {}
            catch(DirectoryNotFoundException) when(newLeaf&&i==parts.Length-1) {}
        }
        return path;
    }
    public static bool Private(IPAddress ip)
    {
        var a=ip.GetAddressBytes();
        return a.Length==4&&(a[0]==10||a[0]==172&&a[1] is >=16 and <=31||a[0]==192&&a[1]==168);
    }
    public static bool Local(IPAddress host,IPAddress mask,IPAddress peer) =>
        Private(host)&&Private(peer)&&mask.GetAddressBytes().Length==4&&
        Enumerable.Range(0,4).All(i=>((host.GetAddressBytes()[i]^peer.GetAddressBytes()[i]) & mask.GetAddressBytes()[i])==0);
}

public sealed class Invitation
{
    readonly object gate=new();
    byte[]? secret;
    DateTime expiry;
    int attempts;
    public string Issue(DateTime now)
    {
        lock(gate)
        {
            secret=RandomNumberGenerator.GetBytes(32);
            expiry=now.AddMinutes(2);
            attempts=0;
            return Convert.ToBase64String(secret);
        }
    }
    public void Cancel() { lock(gate) secret=null; }
    public bool Redeem(string value,DateTime now)
    {
        lock(gate)
        {
            if(secret==null||now>=expiry||++attempts>5) return false;
            Span<byte> token=stackalloc byte[32];
            if(!Convert.TryFromBase64String(value,token,out var n)||n!=32||!CryptographicOperations.FixedTimeEquals(secret,token)) return false;
            secret=null; return true;
        }
    }
}
