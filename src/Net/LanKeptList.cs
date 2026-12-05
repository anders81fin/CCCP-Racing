using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CCCPRacing.Net;

/// <summary>
/// The LAN recordings a personnel file has KEPT (profiles/N/lan-kept/NAME-yyyyMMdd-HHmmss[-n].lanreplay, written by LanKeepFile): what
/// PARTY OFFICE > RECORDINGS lists next to the laps. Pure file work, no Godot calls (the listing runs on a worker); the name and the time are read
/// from the file name, never from the file (a kept journal can be hundreds of megabytes).
/// </summary>
public static class LanKeptList
{
    public sealed record Entry(string Path,string Name,DateTime? Stamp,long Bytes);

    public static string DirOf(string fileDir)=>fileDir+"lan-kept/";

    public static List<Entry> List(string dir)
    {
        var rows=new List<Entry>();
        if(!Directory.Exists(dir)) return rows;
        foreach(string path in Directory.GetFiles(dir).Where(IsRecording))
        {
            string stem=System.IO.Path.GetFileNameWithoutExtension(path);
            var (name,stamp)=Split(stem);
            long size=0;try {size=new FileInfo(path).Length;} catch { }
            rows.Add(new Entry(path,name,stamp,size));
        }
        return rows.OrderByDescending(e=>e.Stamp ?? File.GetLastWriteTime(e.Path)).ToList();
    }

    /// <summary>The ghost-and-tape recording (.lanrace, opens in the game's own replay) and the packet journal of before (.lanreplay, its own window).</summary>
    public static bool IsRecording(string path)=>path.EndsWith(".lanrace",StringComparison.OrdinalIgnoreCase) || path.EndsWith(".lanreplay",StringComparison.OrdinalIgnoreCase);

    public static int Count(string dir)=>Directory.Exists(dir)?Directory.GetFiles(dir).Count(IsRecording):0;

    /// <summary>"ILYICH-LAN-1-39-59-20261205-133852" or "...-2" -> ("ILYICH LAN 1 39 59", the time). A name without a stamp stays whole.</summary>
    public static (string name,DateTime? stamp) Split(string stem)
    {
        var parts=stem.Split('-');
        int n=parts.Length;
        if(n>=3 && parts[n-1].Length<=3 && int.TryParse(parts[n-1],out _) && parts[n-2].Length==6 && parts[n-3].Length==8) n--;      // the "-2" of a name already taken
        if(n>=3 && parts[n-1].Length==6 && parts[n-2].Length==8
            && DateTime.TryParseExact(parts[n-2]+parts[n-1],"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var stamp))
            return (string.Join(' ',parts.Take(n-2)),stamp);
        return (stem.Replace('-',' '),null);
    }

    /// <summary>"395 MB", "2.1 GB", "800 KB".</summary>
    public static string SizeText(long bytes)=>bytes>=1L<<30?$"{bytes/(double)(1L<<30):0.0} GB":bytes>=1L<<20?$"{bytes>>20} MB":$"{Math.Max(1,bytes>>10)} KB";
}
