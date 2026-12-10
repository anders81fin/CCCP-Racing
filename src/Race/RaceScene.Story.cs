using System;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The Socialist Rally's story layer (StoryScript.cs, HudStory.cs): the Ministry's letters over the title. The opening letter comes before the first rally of a profile, a track's posting letter at its
/// first start (it takes the place of the old automatic T TOUR) and a fuel's page at its first choice (the old automatic INFO). Each beat is shown once per profile (campaign.cfg [story_seen]), is
/// marked seen when it opens, and any key or button turns its page; Esc or the pad's B skips the rest. Never in the viewer, a movie capture or the school; the tour and the INFO stay on request.
/// </summary>
public partial class RaceScene
{
    StoryScript.Page[] _story;
    int _storyPage;
    Action _storyThen;
    ulong _storyShownMsec;
    /// <summary>
    /// A page takes no key for this long after it appears (the owner's order of 2026-12-06: the cards must not run ahead of the reader). The key that opened it, its twin (a pad button and the key
    /// Steam Input makes of it) and a held key cannot turn a page the player has not seen; the reader presses a fresh key.
    /// </summary>
    const ulong StoryGuardMsec = 450;

    bool StoryActive => _story != null && _state == State.Title;

    string StoryName => (DriverName is { Length: > 0 } n ? n : Leaderboard.DefaultName).ToUpperInvariant();

    /// <summary>
    /// Plays the beat if it is due (known, not seen on this profile, a title with a profile); <paramref name="then"/> runs when it is over or skipped. True when it started (the caller waits for
    /// <paramref name="then"/>), false when nothing is shown and the caller carries on at once.
    /// </summary>
    bool PlayStory(string id, Action then, bool force = false)
    {
        if (_story != null || _campaign == null || ViewerMode || _previewMovie || InstructionTrack != null || _state != State.Title) return false;
        if (StoryScript.For(id) is not { } pages || (_campaign.StorySeen(id) && !force)) return false;
        if (!force) _campaign.MarkStorySeen(id);      // (seen once, whatever happens to it)
        _story = pages; _storyPage = 0; _storyThen = then;
        ShowStoryPage();
        return true;
    }

    void ShowStoryPage()
    {
        var page = _story[_storyPage];
        _hud.StoryTitle = page.Title.Replace("{NAME}", StoryName);
        _hud.StoryBody = Array.ConvertAll(page.Body, line => line.Replace("{NAME}", StoryName));
        _hud.StoryPage = _storyPage; _hud.StoryPages = _story.Length;
        _hud.StoryStamp = page.Stamp;
        _hud.StoryPageShown();
        _hud.StoryOn = true;
        _storyShownMsec = Time.GetTicksMsec();
    }

    void EndStory()
    {
        var then = _storyThen;
        _story = null; _storyThen = null;
        _hud.StoryOn = false;
        _overlayExitFrame = Engine.GetProcessFrames();      // (the key that closed the letter is not a press for the menu under it)
        then?.Invoke();
    }

    /// <summary>
    /// The rally's opening letter: its first two pages, the DIESEL INFO (the car's presentation), then the posting pages; <paramref name="then"/> follows. True when it started.
    /// </summary>
    bool PlayRallyIntro(Action then) => PlayStory("intro", () =>
    {
        void Posting() { if (!PlayStory("intro_posting", then)) then(); }
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _card = TitleCard.RallyFuel; _cardSel = (int)FuelGrade.Diesel; _rallyFuel = FuelGrade.Diesel;
        _ctAfter = () => { _card = TitleCard.None; Posting(); };
        OpenCarTour();
        if (!_carTourOpen) { _ctAfter = null; _card = TitleCard.None; Posting(); }      // (the tour could not open: on with the letter)
    });

    /// <summary>
    /// The finale (StoryScript "finale"): played once when the Chief Test Pilot's ceremony ends (gold on all four tracks on Sputnik); the CASE CLOSED stamp is on its last page, the credits follow and the KGB
    /// archive marks the file. A profile that had the Chief Test Pilot before the finale existed does not get it.
    /// </summary>
    void PlayFinale() => PlayStory("finale", EnterCredits);

    // --finale-test: the finale (then the credits) plays by itself once the title is clear, whatever the profile has seen; nothing is saved (no CASE CLOSED on the file). For the owner to see it without the Sputnik golds.
    bool _finaleTest = Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--finale-test");

    void FinaleTestFrame()
    {
        if (!_finaleTest || _story != null || !CeremonyClear || _showLog || _showFiles || _askName || _card != TitleCard.None || Engine.GetProcessFrames() < 120) return;
        _finaleTest = false;
        PlayStory("finale", EnterCredits, force: true);
    }

    /// <summary>The fuel's INFO after its page (the car's presentation); its end or Esc goes on to the track, as the card's Enter would.</summary>
    void FuelInfoThenChoose()
    {
        _ctThenChoose = true;
        OpenCarTour();
        if (!_carTourOpen) { _ctThenChoose = false; ChooseTitleCard(); }      // (the tour could not open: straight on)
    }

    /// <summary>Any key, mouse or pad button turns the page once it has been up for StoryGuardMsec; Esc or the pad's B ends the letter.</summary>
    bool StoryInput(InputEvent e)
    {
        if (!StoryActive) return false;
        bool press = e is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (!press) return true;
        if (e is InputEventKey { Keycode: Key.Alt }) return true;
        if (Time.GetTicksMsec() - _storyShownMsec < StoryGuardMsec) return true;      // (swallowed: the page has not been up long enough to be read)
        bool skip = e is InputEventKey { Keycode: Key.Escape } or InputEventJoypadButton { ButtonIndex: JoyButton.B };
        if (!skip && _hud.StoryTyping) { _hud.StoryFinish(); return true; }      // (the first key shows the page whole, the next turns it)
        if (!skip && ++_storyPage < _story.Length) { ShowStoryPage(); return true; }
        EndStory();
        return true;
    }
}
