global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.IO;
global using System.Linq;
global using System.Net;
global using System.Net.NetworkInformation;
global using System.Net.Sockets;
global using System.Net.WebSockets;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Threading;
global using System.Threading.Tasks;
global using Microsoft.AspNetCore.Http;
global using Forms=System.Windows.Forms;
global using static Ordex.Json;
namespace Ordex;

static class Json
{
    internal static readonly JsonSerializerOptions Wire=new(JsonSerializerDefaults.Web);
    public static string Str(this JsonElement j,string field)=>j.TryGetProperty(field,out var v)?v.GetString()??"":"";
    public static int Num(this JsonElement j,string field)=>j.TryGetProperty(field,out var v)?v.GetInt32():0;
    public static bool Flag(this JsonElement j,string field)=>j.TryGetProperty(field,out var v)&&v.GetBoolean();
    public static double Real(this JsonElement j,string field)=>Math.Clamp(j.GetProperty(field).GetDouble(),0,1);
    public static string Encode(object value)=>JsonSerializer.Serialize(value,Wire);
}
[Flags] enum Access { View=1, Input=2, Files=4, Write=8, Delete=16, System=32, Monitor=64, Clipboard=128 }
record Device(string Name,string Digest,Access Rights);
record Adapter(IPAddress Address,IPAddress Mask,string Mac)
{
    public override string ToString()=>Address.ToString();
    public static Adapter[] All()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses.Where(ip=>Fence.Private(ip.Address))
        .Select(ip=>new Adapter(ip.Address,ip.IPv4Mask,n.GetPhysicalAddress().ToString()))).ToArray();
}
