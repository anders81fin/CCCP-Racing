using System;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The Socialist Rally's story layer (StoryScript.cs, HudStory.cs): the Ministry's letters over the title. The opening letter comes before the first rally of a profile, a track's posting letter at its
/// first start (before its first-start tour) and a fuel's letter at its first choice (before its INFO): all three are the rally's briefings (RaceScene.Briefing.cs). Each beat is shown once per profile
/// (campaign.cfg [story_seen]), is marked seen when it opens (the briefings' letters when they end), and any key or button turns its page; Esc or the pad's B skips the rest (in a briefing Esc, B,
/// Start and VIEW go BACK, S and X SKIP BRIEFING). Never in the viewer, a movie capture or the school; the tour and the INFO stay on request.
/// </summary>
public partial class RaceScene
{
    StoryScript.Page[] _story;
    int _storyPage;
    Action _storyThen;
    string _storyId;
    bool _storyMarkAtEnd;      // the beat is marked seen when it ends by itself (the briefing's letters), not when it opens
    /// <summary>
    /// The process frame of the last press the letter took (or the frame it opened in). The key that opened or turned a page, and its twin in the same frame (a pad button and the key Steam Input makes
    /// of it), are read once; the next fresh press is read, also in the page's first frame (AGENTS.md, the pad input contract). The first press on a page that is still typing only shows it whole, so a
    /// page is never turned before it has been seen.
    /// </summary>
    ulong _storyPressFrame;
    /// <summary>The reader acknowledged the last page and its stamp landed (Page.AckStamp): the letter goes on by itself after StampHoldMsec; presses meanwhile are not a second acknowledgement.</summary>
    bool _storyAcked;
    ulong _storyAckMsec;
    const ulong StampHoldMsec = 1100;

    bool StoryActive => _story != null && _state == State.Title;

    string StoryName => (DriverName is { Length: > 0 } n ? n : Leaderboard.DefaultName).ToUpperInvariant();

    /// <summary>
    /// Plays the beat if it is due (known, not seen on this profile, a title with a profile); <paramref name="then"/> runs when it is over or skipped. True when it started (the caller waits for
    /// <paramref name="then"/>), false when nothing is shown and the caller carries on at once. <paramref name="markAtEnd"/>: the beat counts as seen only when it ends by itself (the briefing),
    /// else it is marked when it opens.
    /// </summary>
    bool PlayStory(string id, Action then, bool force = false, bool markAtEnd = false)
    {
        if (_story != null || _campaign == null || ViewerMode || _previewMovie || InstructionTrack != null || _state != State.Title) return false;
        if (StoryScript.For(id) is not { } pages || (_campaign.StorySeen(id) && !force)) return false;
        if (!force && !markAtEnd) _campaign.MarkStorySeen(id);      // (seen once, whatever happens to it)
        _story = pages; _storyPage = 0; _storyThen = then; _storyId = id; _storyMarkAtEnd = markAtEnd && !force; _storyAcked = false;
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
        _hud.StoryAckPending = page.AckStamp != null;
        _hud.StoryPageShown();
        _hud.StoryOn = true;
        _storyPressFrame = Engine.GetProcessFrames();
    }

    void EndStory()
    {
        var then = _storyThen;
        if (_storyMarkAtEnd && _storyId != null) _campaign.MarkStorySeen(_storyId);      // (the letter ended by itself: read)
        _story = null; _storyThen = null; _storyId = null; _storyMarkAtEnd = false; _storyAcked = false;
        _hud.StoryOn = false;
        _overlayExitFrame = Engine.GetProcessFrames();      // (the key that closed the letter is not a press for the menu under it)
        then?.Invoke();
    }

    /// <summary>The letter goes away without going on (the briefing's BACK and SKIP, RaceScene.Briefing.cs): nothing follows, nothing is marked here.</summary>
    void DropStory()
    {
        if (_story == null) return;
        _story = null; _storyThen = null; _storyId = null; _storyMarkAtEnd = false; _storyAcked = false;
        _hud.StoryOn = false;
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    /// <summary>The reader acknowledged the last page: its stamp lands with its thud, the beat is read; the letter goes on by itself (StoryFrame).</summary>
    void AckStory(string stamp)
    {
        _storyAcked = true;
        _storyAckMsec = Time.GetTicksMsec();
        _hud.StoryStampNow(stamp);
        if (_storyMarkAtEnd && _storyId != null) { _campaign.MarkStorySeen(_storyId); _storyMarkAtEnd = false; }
        if (OS.HasEnvironment("BRIEFINGDBG")) GD.Print($"briefing: {_storyId} acknowledged, stamp {stamp}");
    }

    /// <summary>The wait after a telegram stands written whole, before its stamp lands by itself (owner 2026-12-31): 2 s and 12 ms a letter, at least 3 s. Any key brings it down at once.</summary>
    static ulong TelegramAutoMsec(string[] body) { int n = 0; foreach (var b in body) n += b.Length; return (ulong)Math.Max(3000, 2000 + 12 * n); }
    ulong _storyReadMsec;      // (when the page in view stood written whole; 0 = still typing)

    /// <summary>
    /// A briefing telegram (owner 2026-12-30, every one since 2026-12-31): a while after it stands written whole it is stamped by itself (ISSUED, POSTED) and the film follows. A key still stamps it earlier.
    /// </summary>
    void AutoAckOpeningTelegram()
    {
        if (!_briefingChain || _storyPage + 1 < _story.Length || _story[_storyPage].AckStamp is not { } stamp) { _storyReadMsec = 0; return; }
        if (_hud.StoryTyping) { _storyReadMsec = 0; return; }
        ulong now = Time.GetTicksMsec();
        if (_storyReadMsec == 0) { _storyReadMsec = now; return; }
        if (now - _storyReadMsec >= TelegramAutoMsec(_story[_storyPage].Body)) { _storyReadMsec = 0; AckStory(stamp); }
    }

    /// <summary>Per frame: the acknowledged stamp's hold (the diesel's knock under ISSUED: RaceScene.Briefing.cs), then the letter goes on.</summary>
    void StoryFrame()
    {
        if (_story != null && !_storyAcked) AutoAckOpeningTelegram();
        if (_story == null || !_storyAcked) return;
        ulong age = Time.GetTicksMsec() - _storyAckMsec;
        BriefingUnderStamp(age);
        if (age >= StampHoldMsec) EndStory();
    }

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

    /// <summary>
    /// Any key, mouse or pad button: the first shows a page that is still typing whole, the next turns it; on a last page with an AckStamp it lands the stamp. Esc or the pad's B ends the letter (the
    /// briefing's letters take Esc, B, Start, VIEW, S and X before this: BriefingRawInput). One press per process frame, read from the page's first frame on (_storyPressFrame).
    /// </summary>
    bool StoryInput(InputEvent e)
    {
        if (!StoryActive) return false;
        bool press = e is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (!press) return true;
        if (e is InputEventKey { Keycode: Key.Alt }) return true;
        ulong frame = Engine.GetProcessFrames();
        if (frame <= _storyPressFrame) return true;      // (the press that opened or turned the page, or its twin in the same frame: read once)
        if (_storyAcked) return true;      // (the stamp has landed: the letter goes on by itself, a second press is no second acknowledgement)
        _storyPressFrame = frame;
        bool skip = e is InputEventKey { Keycode: Key.Escape } or InputEventJoypadButton { ButtonIndex: JoyButton.B };
        if (!skip && _hud.StoryTyping) { _hud.StoryFinish(); return true; }      // (the first key shows the page whole, the next turns it)
        if (!skip && _storyPage + 1 < _story.Length) { _storyPage++; ShowStoryPage(); return true; }
        if (!skip && _story[_storyPage].AckStamp is { } stamp) { AckStory(stamp); return true; }
        EndStory();
        return true;
    }
}
