using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The five-year plan's medals: the best medal won in the SOCIALIST RALLY on each track, in
/// campaign.cfg next to the records (a file of its own: the records and the KGB file are never
/// touched). A track that needs another's bronze opens once that is won.
/// </summary>
public class Campaign
{
    readonly string _path;
    readonly ConfigFile _cfg = new();

    public Campaign(string dir)
    {
        _path = dir == null ? null : dir + "campaign.cfg";
        if (_path != null && FileAccess.FileExists(_path)) _cfg.Load(_path);
    }

    /// <summary>The best medal on a track on any fuel: it is what opens the next track (a medal counts whatever the fuel).</summary>
    public NormPlan.Medal Best(string track) => (NormPlan.Medal)(int)_cfg.GetValue("medals", track, 0);

    /// <summary>The best medal on a track on this fuel. Medals won before the fuels existed are petrol's.</summary>
    public NormPlan.Medal BestOn(string track, FuelGrade fuel)
    {
        string key = $"{track}_{FuelGrades.Ids[(int)fuel]}";
        if (_cfg.HasSectionKey("medals_fuel", key)) return (NormPlan.Medal)(int)_cfg.GetValue("medals_fuel", key, 0);
        bool anyFuelMedal = false;
        for (int g = 0; g < FuelGrades.Count; g++) anyFuelMedal |= _cfg.HasSectionKey("medals_fuel", $"{track}_{FuelGrades.Ids[g]}");
        return fuel == FuelGrade.Petrol && !anyFuelMedal ? Best(track) : NormPlan.Medal.None;
    }

    /// <summary>How many medals of each worth the driver has, one for each track and fuel (the best there): gold, silver, bronze.</summary>
    public (int Gold, int Silver, int Bronze) Count(System.Collections.Generic.IEnumerable<string> tracks)
    {
        int gold = 0, silver = 0, bronze = 0;
        foreach (string track in tracks)
            for (int g = 0; g < FuelGrades.Count; g++)
                switch (BestOn(track, (FuelGrade)g))
                {
                    case NormPlan.Medal.Gold: gold++; break;
                    case NormPlan.Medal.Silver: silver++; break;
                    case NormPlan.Medal.Bronze: bronze++; break;
                }
        return (gold, silver, bronze);
    }

    /// <summary>Saves the medal for the fuel and, if it beats the best on any fuel, for the track: true when the track's best improves.</summary>
    public bool Award(string track, NormPlan.Medal medal, FuelGrade fuel)
    {
        // The medals from before the fuels become petrol's before the first fuel medal is written next to them.
        string petrolKey = $"{track}_{FuelGrades.Ids[(int)FuelGrade.Petrol]}";
        if (Best(track) > NormPlan.Medal.None && !_cfg.HasSectionKey("medals_fuel", petrolKey) && BestOn(track, FuelGrade.Petrol) == Best(track))
            _cfg.SetValue("medals_fuel", petrolKey, (int)Best(track));
        if (medal > BestOn(track, fuel))
        {
            _cfg.SetValue("medals_fuel", $"{track}_{FuelGrades.Ids[(int)fuel]}", (int)medal);
            if (_path != null) _cfg.Save(_path);
        }
        return Award(track, medal);
    }

    /// <summary>Saves the medal if it beats the best on file: true when it does (a new medal).</summary>
    public bool Award(string track, NormPlan.Medal medal)
    {
        if (medal <= Best(track)) return false;
        _cfg.SetValue("medals", track, (int)medal);
        if (_path != null) _cfg.Save(_path);
        return true;
    }

    /// <summary>The ceremony of a newly opened fuel (the owner's order of 2026-11-22): shown once per fuel. A profile that has never had the question asked treats the fuels already open as presented (FuelPresentationStarted).</summary>
    public bool FuelPresented(FuelGrade g) => (bool)_cfg.GetValue("fuel_presented", FuelGrades.Ids[(int)g], false);
    /// <summary>The padlock's opening on the CHOOSE FUEL card (the owner's order, 2026-11-23) is shown once per fuel.</summary>
    public bool FuelUnlockShown(FuelGrade g) => (bool)_cfg.GetValue("fuel_unlock_shown", FuelGrades.Ids[(int)g], false);
    public void ShowFuelUnlock(FuelGrade g)
    {
        _cfg.SetValue("fuel_unlock_shown", FuelGrades.Ids[(int)g], true);
        if (_path != null) _cfg.Save(_path);
    }
    public bool FuelPresentationStarted => _cfg.HasSection("fuel_presented");
    public void PresentFuel(FuelGrade g, bool save = true)
    {
        _cfg.SetValue("fuel_presented", FuelGrades.Ids[(int)g], true);
        if (save && _path != null) _cfg.Save(_path);
    }

    /// <summary>The standing of the SPUTNIK test pilots' programme (SputnikProgram.cs): the Sputnik medals, a gold counting as a silver.</summary>
    public SputnikStanding SputnikStanding() => Race.SputnikStanding.From(t => BestOn(t, FuelGrade.Sputnik));
    public bool SputnikPresented(SputnikAward a) => (bool)_cfg.GetValue("sputnik_presented", a.ToString(), false);
    public void PresentSputnik(SputnikAward a)
    {
        _cfg.SetValue("sputnik_presented", a.ToString(), true);
        if (_path != null) _cfg.Save(_path);
    }
    /// <summary>The name the mechanic painted on the chief test pilot's car (empty: not painted yet), kept as it was painted.</summary>
    public string SputnikPaintedName => (string)_cfg.GetValue("sputnik_livery", "name", "");
    public void PaintSputnikName(string name)
    {
        _cfg.SetValue("sputnik_livery", "name", name ?? "");
        if (_path != null) _cfg.Save(_path);
    }

    /// <summary>How many times this profile has been sentenced to the gulag (the GULAG screen in the rally).</summary>
    public int Sentences => (int)_cfg.GetValue("gulag", "sentences", 0);
    public int AddSentence()
    {
        int n = Sentences + 1;
        _cfg.SetValue("gulag", "sentences", n);
        if (_path != null) _cfg.Save(_path);
        return n;
    }

    /// <summary>
    /// The student's red rubber-duck patch (the comrade's chest until the first medal on the first track): a first Ilyich medal earned in the rally waits here (the best of the run, 1 bronze .. 3 gold)
    /// until the duck ceremony has played (RaceScene.DuckCeremony.cs); a profile with a medal from before the patch existed never gets the ceremony.
    /// </summary>
    public NormPlan.Medal DuckPending => (NormPlan.Medal)(int)_cfg.GetValue("duck", "pending", 0);
    public bool DuckRetired => (bool)_cfg.GetValue("duck", "retired", false);
    /// <summary>A medal was just won on this track: the first one on Ilyich (and each better one of the same run) is kept for the ceremony.</summary>
    public void DuckNote(string track, NormPlan.Medal medal)
    {
        if (track != "ilyich" || DuckRetired || medal <= DuckPending) return;
        if (DuckPending == NormPlan.Medal.None && Best(track) > NormPlan.Medal.None) return;
        _cfg.SetValue("duck", "pending", (int)medal);
        if (_path != null) _cfg.Save(_path);
    }
    public void DuckRetire()
    {
        _cfg.SetValue("duck", "pending", 0);
        _cfg.SetValue("duck", "retired", true);
        if (_path != null) _cfg.Save(_path);
    }

    /// <summary>A beat of the Ministry's letters (StoryScript.cs) was shown on this profile.</summary>
    public bool StorySeen(string id) => (bool)_cfg.GetValue("story_seen", id, false);
    public void MarkStorySeen(string id)
    {
        _cfg.SetValue("story_seen", id, true);
        if (_path != null) _cfg.Save(_path);
    }

    /// <summary>The fuel's INFO (its car tour) was shown on this profile: the first time a fuel is chosen in the Socialist Rally it plays by itself before CHOOSE TRACK.</summary>
    public bool FuelInfoSeen(FuelGrade fuel) => (bool)_cfg.GetValue("fuel_info_seen", fuel.ToString(), false);

    public void MarkFuelInfoSeen(FuelGrade fuel)
    {
        _cfg.SetValue("fuel_info_seen", fuel.ToString(), true);
        if (_path != null) _cfg.Save(_path);
    }

    /// <summary>The track's T TOUR was shown on this profile (or the profile has a medal on it already): the first start on a track plays it before the run.</summary>
    public bool TourSeen(string track) => (bool)_cfg.GetValue("tour_seen", track, false) || Best(track) > NormPlan.Medal.None;

    public void MarkTourSeen(string track)
    {
        _cfg.SetValue("tour_seen", track, true);
        if (_path != null) _cfg.Save(_path);
    }

    public bool LapsPresented(string track, bool rally = false) =>
        (bool)_cfg.GetValue(rally ? "rally_presented" : "laps_presented", track, false);

    public void PresentLaps(string track, bool rally = false)
    {
        _cfg.SetValue(rally ? "rally_presented" : "laps_presented", track, true);
        if (_path != null) _cfg.Save(_path);
    }

    public static string Name(NormPlan.Medal m) => m switch
    {
        NormPlan.Medal.Bronze => "BRONZE", NormPlan.Medal.Silver => "SILVER", NormPlan.Medal.Gold => "GOLD", _ => "NONE",
    };
}
