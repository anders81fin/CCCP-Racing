using System;
using Godot;
using CCCPRacing.UI;

namespace CCCPRacing.Race;

/// <summary>
/// --lan-menu-probe (with --data-dir and --lan-name): from the title, drives the LAN pages through the production input, the keys and the PAD (the pad's buttons arrive
/// as keys through RaceScene.Pad.cs): HOST / JOIN / NAME rows, JOIN GAME's list and ENTER IP ADDRESS, the IP field, and the way back with B / Esc. Added after 0.933 lost the
/// key handlers of the Name, Join, Ip, Connecting and Message pages in an edit, so that JOIN GAME took no input. Prints LANMENUTEST: PASS/FAIL.
/// </summary>
public partial class RaceScene
{
    int _lanMenuProbeStep;
    double _lanMenuProbeWait;

    partial void LanMenuProbeTick()
    {
        if (!_lanMenuProbe) return;
        void Assert(bool ok, string why)
        {
            if (ok) return;
            GD.PrintErr($"LANMENUTEST: FAIL step {_lanMenuProbeStep} {why} (page {_lanPage}, sel {_lanSel})");
            _lanMenuProbe = false; GetTree().Quit(4); throw new InvalidOperationException(why);
        }
        void Key(Key key) => RawInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        void Pad(JoyButton b) { PadButton(b, true, false); PadButton(b, false, false); }
        if (_lanMenuProbeWait > 0) { if (_clock < _lanMenuProbeWait) return; _lanMenuProbeWait = 0; }
        if (_lanMenuProbeStep == 0)
        {
            Assert(!string.IsNullOrEmpty(_dataDir), "needs an isolated --data-dir");
            if (_state != State.Title || _booting || CardShown || _showLog || _clock < 1) return;
            EnterLanMenu();
            Assert(_lanPage == LanPage.Menu, "the LAN menu did not open (pass --lan-name)");
            _lanMenuProbeStep = 1; return;
        }
        void Next() { _lanMenuProbeStep++; _lanMenuProbeWait = _clock + .3; }      // (a frame between the presses, as a player's)
        switch (_lanMenuProbeStep)
        {
            case 1: Assert(PadContext() == PadCtx.Menu, "the LAN menu is not the pad's menu context"); Pad(JoyButton.DpadDown); Next(); break;
            case 2: Assert(_lanSel == 1, "the pad's d-pad down did not reach JOIN GAME"); Pad(JoyButton.A); Next(); break;
            case 3:
                Assert(_lanPage == LanPage.Join, "A on JOIN GAME did not open the join page");
                Assert(PadContext() == PadCtx.Menu, "the join page is not the pad's menu context");
                Pad(JoyButton.DpadDown); Next(); break;
            case 4:
                Assert(_lanSel >= 0 && _lanSel == _find.Games.Count, "the join page took no d-pad down (the cursor did not move to ENTER IP ADDRESS)"); Pad(JoyButton.DpadUp); Next(); break;
            case 5:
                Assert(_lanSel == Math.Max(0, _find.Games.Count - 1) || _find.Games.Count == 0 && _lanSel == 0, "the join page took no d-pad up");
                Pad(JoyButton.DpadDown); Next(); break;
            case 6: Pad(JoyButton.A); Next(); break;      // ENTER IP ADDRESS
            case 7:
                Assert(_lanPage == LanPage.Ip, "A on ENTER IP ADDRESS did not open the IP field");
                Assert(PadContext() == PadCtx.Wheel, "the IP field is not the pad's wheel context");
                Pad(JoyButton.B); Next(); break;      // B in an empty field goes back
            case 8:
                Assert(_lanPage == LanPage.Join, "B in the empty IP field did not go back to the join page");
                Pad(JoyButton.B); Next(); break;
            case 9:
                Assert(_lanPage == LanPage.Menu, "B on the join page did not go back to the LAN menu");
                Key(Godot.Key.Down); Key(Godot.Key.Enter); Next(); break;      // the keyboard path: JOIN GAME
            case 10:
                Assert(_lanPage == LanPage.Join, "Enter on JOIN GAME did not open the join page"); Key(Godot.Key.Escape); Next(); break;
            case 11:
                Assert(_lanPage == LanPage.Menu, "Esc on the join page did not go back");
                Key(Godot.Key.Down); Key(Godot.Key.Down); Key(Godot.Key.Enter); Next(); break;      // CHANGE NAME
            case 12:
                Assert(_lanPage == LanPage.Name, "CHANGE NAME did not open the name field"); Key(Godot.Key.Enter); Next(); break;
            case 13:
                Assert(_lanPage == LanPage.Menu, "Enter in the name field did not return to the menu");
                GD.Print("LANMENUTEST: PASS (LAN menu, JOIN GAME, the IP field and the name field through the pad and the keys, back with B / Esc)");
                _lanMenuProbe = false; GetTree().Quit(0); break;
        }
    }
}
