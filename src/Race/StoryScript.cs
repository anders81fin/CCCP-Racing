using System.Collections.Generic;

namespace CCCPRacing.Race;

/// <summary>
/// The Socialist Rally's story: the Ministry's letters to the driver (the player, by the name of the KGB file; {NAME}). One beat is one page (2026-12-31: the briefing films say the rest); a page is a heading and short paragraphs the card wraps
/// itself. The letters replace the old automatic T TOUR of a track's first start and the automatic INFO of a fuel's first choice (the tour and the INFO stay on the track and fuel cards, on request).
/// Pixel-font characters only, no apostrophes (as in the school and tour scripts); every beat is shown once per profile (Campaign.StorySeen). Test: PhysicsTest.Story.cs.
/// </summary>
public static class StoryScript
{
    /// <summary>
    /// Stamp: a rubber stamp that thuds onto the page by itself once it has typed out (HudStory.cs). AckStamp: a stamp that lands only when the reader acknowledges the finished page (the rally's
    /// briefings: ISSUED on a car, the opening's and each fuel's; POSTED on a posting, the opening's and each track's, RaceScene.Briefing.cs); the letter then goes on by itself after the thud.
    /// </summary>
    public sealed record Page(string Title, string[] Body, string Stamp = null, string AckStamp = null);

    /// <summary>The letter of a beat, or null.</summary>
    public static Page[] For(string id) => Beats.TryGetValue(id, out var pages) ? pages : null;

    /// <summary>The beat of a track's first start in the rally.</summary>
    public static string PostingOf(string track) => "post_" + track;

    /// <summary>The beat of a fuel's first choice (DIESEL has none: the opening letter shows the car).</summary>
    public static string FuelOf(FuelGrade fuel) => "fuel_" + fuel.ToString().ToLowerInvariant();

    public static IEnumerable<string> Ids => Beats.Keys;

    /// <summary>
    /// The Ministry's note on a medal won on a track (PLAN FULFILLED for the gold, the medal memo for bronze and silver); null for other tracks and no medal. At most 42 characters: one line.
    /// </summary>
    public static string MedalNote(string track, NormPlan.Medal medal) => (track, medal) switch
    {
        ("ilyich", NormPlan.Medal.Bronze) => "THE HARVEST NOTES YOUR EFFORT. IT IS EXCELLENT.",
        ("ilyich", NormPlan.Medal.Silver) => "LUDMILA HAS FRAMED YOUR AUTOGRAPH.",
        ("ilyich", NormPlan.Medal.Gold) => "THE KOLKHOZ HAS NO MORE NORMS. IT IS ASHAMED.",
        ("atomgrad", NormPlan.Medal.Bronze) => "THE DOSIMETER IS PLEASED. IT IS ALWAYS PLEASED.",
        ("atomgrad", NormPlan.Medal.Silver) => "YOU GLOW, BUT ONLY WITH PRIDE.",
        ("atomgrad", NormPlan.Medal.Gold) => "THE ZONE IS SAFE. IT HAS BEEN DECLARED SO.",
        ("siberia", NormPlan.Medal.Bronze) => "SIBLAG NOTES A VOLUNTEER. LEAVING IS NOT ALLOWED.",
        ("siberia", NormPlan.Medal.Silver) => "THE PLOUGHS SALUTE YOU. THE PRISONERS WAVE.",
        ("siberia", NormPlan.Medal.Gold) => "SIBERIA RELEASES YOU. THIS TIME.",
        ("bonus", NormPlan.Medal.Bronze) => "THE EXERCISE HAS NOTICED YOU.",
        ("bonus", NormPlan.Medal.Silver) => "THE HINDS ARE IMPRESSED. THEY WERE NOT TOLD.",
        ("bonus", NormPlan.Medal.Gold) => "THE MISSILE BATTERY SALUTES YOU. ONLY THE SALUTE WAS LIVE.",
        _ => null,
    };

    /// <summary>The GULAG screen's line by the number of times this profile has been sentenced (1, 2, 3, 5 and 10 have their own); null: the usual one.</summary>
    public static string GulagLine(int sentences) => sentences switch
    {
        2 => "THE MOTIVATION WAS NOT FOUND. THE TRIP IS EXTENDED.",
        3 => "THE GULAG REMEMBERS YOU. FONDLY.",
        5 => "YOUR BUNK HAS BEEN KEPT WARM.",
        10 => "THE GULAG HAS OFFERED YOU A JOB.",
        _ => null,
    };

    static Page[] Posting(string place) => new[]
    {
        new Page("A TELEGRAM FROM THE MINISTRY", new[]
        {
            "COMRADE {NAME},",
            "THE POLITBURO IS PLEASED TO SEE YOU PROGRESSING.",
            $"REPORT FOR DUTY IMMEDIATELY TO {place} WHERE YOUR RALLY CAR IS WAITING FOR YOU.",
        }, AckStamp: "POSTED"),
    };

    static readonly Dictionary<string, Page[]> Beats = new()
    {
        ["intro"] = new[]
        {
            new Page("A TELEGRAM FROM THE MINISTRY", new[]
            {
                "COMRADE {NAME},",
                "THE DEPARTMENT OF ENTHUSIASM HAS CHOSEN YOU, PEASANT, TO BE THE NEXT HERO OF THE STATE STOP",
                "THIS IS AN HONOUR, BETTER LOOK HONOURED, FRIENDLY ADVICE STOP",
                "REPORT FOR DUTY IMMEDIATELY TO KOLKHOZ NO.3 WHERE YOUR FIRST RALLY CAR IS WAITING FOR YOU STOP",
            }, AckStamp: "ISSUED"),
        },

        // The finale: gold on all four tracks on SPUTNIK (the Chief Test Pilot, RaceScene.SputnikCeremony.cs); the credits follow it and the profile's KGB file is stamped CASE CLOSED. One page; the stamp lands by itself.
        ["finale"] = new[]
        {
            new Page("THE ROAD IS FULFILLED", new[]
            {
                "COMRADE {NAME},",
                "ALL FOUR TRACKS ON GOLD. NOBODY BELIEVED IT. NOBODY WAS ASKED.",
                "THE STATE AWARDS YOU THE TITLE HERO OF THE STATE. NO PAYMENT, NO HOUSE, NO QUESTIONS.",
                "YOUR FILE IS CLOSED. IT WAS NEVER OPEN.",
            }, "CASE CLOSED"),
        },

        // A track's posting: the same telegram for every track after the first (only the place changes); the briefing film and the officer's speech say the rest. The ISSUED-style stamp lands by itself.
        ["post_atomgrad"] = Posting("ATOMGRAD-4"),
        ["post_siberia"] = Posting("SIBLAG NO.2"),
        ["post_bonus"] = Posting("POLIGON 17"),

        // A fuel's telegram: the posting's template ("REPORT FOR DUTY IMMEDIATELY. YOUR CAR UPGRADE IS WAITING FOR YOU.") with the car upgrade of the fuel and its own joke; the heading names the fuel.
        ["fuel_petrol"] = new[]
        {
            new Page("PETROL: THE REFERENCE", new[]
            {
                "COMRADE {NAME},",
                "THE POLITBURO IS PLEASED TO SEE YOU PROVING YOUR WORTHINESS.",
                "REPORT FOR DUTY IMMEDIATELY. YOUR CAR UPGRADE IS WAITING FOR YOU. THE DUTY OFFICER WILL NOT BE PLEASED. HE IS NEVER PLEASED.",
            }, AckStamp: "ISSUED"),
        },

        ["fuel_rocket"] = new[]
        {
            new Page("JET FUEL: FROM THE AIRBASE", new[]
            {
                "COMRADE {NAME},",
                "THE POLITBURO IS PLEASED TO SEE YOU PROGRESSING. THE AIRBASE HAS LOST SOME FUEL. WE DID NOT NOTICE. YOU DID NOT NOTICE EITHER.",
                "REPORT FOR DUTY IMMEDIATELY. YOUR CAR UPGRADE IS WAITING FOR YOU. IF THE AIRBASE ASKS, YOU WERE ALWAYS HONEST.",
            }, AckStamp: "ISSUED"),
        },

        ["fuel_sputnik"] = new[]
        {
            new Page("SPUTNIK: THE TEST PILOTS", new[]
            {
                "COMRADE {NAME},",
                "THE POLITBURO IS PLEASED TO SEE YOU PROGRESSING. THE TEST PILOTS HAVE ASKED FOR SOMEONE EXPENDABLE. YOU WERE AVAILABLE.",
                "REPORT FOR DUTY IMMEDIATELY. YOUR CAR UPGRADE IS WAITING FOR YOU. THE STATE HAS NEVER BEEN PROUDER. OR LESS INFORMED.",
            }, AckStamp: "ISSUED"),
        },
    };
}
