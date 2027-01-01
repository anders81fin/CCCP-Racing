using System;
using Godot;

namespace CCCPRacing.Net;

/// <summary>
/// Android: a low latency Wi-Fi lock while a LAN game is on. Without it the phone's Wi-Fi radio sleeps between packets to save the battery, which makes them come in bunches.
/// Needs the WAKE_LOCK permission. Anything that goes wrong is logged and the game goes on without the lock; elsewhere than on Android this does nothing.
/// </summary>
public static class AndroidWifi
{
    const int ModeHighPerf = 3, ModeLowLatency = 4;      // WifiManager.WIFI_MODE_FULL_*: low latency from Android 10 (API 29)
    static GodotObject _lock;

    public static void Hold(bool on)
    {
        if (OS.GetName() != "Android" || on == (_lock != null)) return;
        try
        {
            if (!on) { var held = _lock; _lock = null; held.Call("release"); GD.Print("Wi-Fi lock: released"); return; }
            if (!Engine.HasSingleton("AndroidRuntime")) { GD.Print("Wi-Fi lock: no AndroidRuntime"); return; }
            var context = Engine.GetSingleton("AndroidRuntime").Call("getApplicationContext").AsGodotObject();
            var wifi = context?.Call("getSystemService", "wifi").AsGodotObject();
            int api = Engine.GetSingleton("JavaClassWrapper").Call("wrap", "android.os.Build$VERSION").AsGodotObject()?.Get("SDK_INT").AsInt32() ?? 0;
            var made = wifi?.Call("createWifiLock", api >= 29 ? ModeLowLatency : ModeHighPerf, "CCCPRacing:lan").AsGodotObject();
            if (made == null) { GD.Print($"Wi-Fi lock: not available (API {api})"); return; }
            made.Call("setReferenceCounted", false);
            made.Call("acquire");
            _lock = made;
            GD.Print($"Wi-Fi lock: {(made.Call("isHeld").AsBool() ? "held" : "NOT held")} (API {api})");
        }
        catch (Exception e) { _lock = null; GD.Print("Wi-Fi lock: " + e.Message); }
    }
}
