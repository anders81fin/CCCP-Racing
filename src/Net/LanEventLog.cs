using System;
using System.IO;
using Godot;

namespace CCCPRacing.Net;

/// <summary>
/// The LAN session's event log, always on (2026-12-06, owner's order): one line per event (session start and end with the reason, who joined and left and how long they had been
/// silent, rejections, load failures, frame stalls, long gaps without packets, bad packets) in user://logs/lan-events.log. It is the file to read afterwards when a comrade is
/// thrown out of a game. Bounded: at 512 KB it becomes lan-events.1.log (the one before is dropped). Writing never throws and never blocks the game for long.
/// </summary>
public static class LanEventLog
{
    const long MaxBytes = 512 * 1024;
    static readonly object Gate = new();
    static string _path;
    static int _failures;
    /// <summary>Tests redirect the file (a plain path); null: user://logs/lan-events.log.</summary>
    public static string PathOverride;

    public static string Path_ => PathOverride ?? (_path ??= ProjectSettings.GlobalizePath("user://logs/lan-events.log"));

    public static void Write(string who, string text)
    {
        if (_failures > 5) return;
        try
        {
            lock (Gate)
            {
                string path = Path_;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    string old = System.IO.Path.ChangeExtension(path, ".1.log");
                    File.Move(path, old, true);
                }
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{who}] {text}\n");
            }
        }
        catch (Exception) { _failures++; }      // (a log that cannot be written must not hurt the game)
    }
}
