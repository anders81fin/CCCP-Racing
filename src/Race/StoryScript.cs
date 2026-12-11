using System.Collections.Generic;

namespace CCCPRacing.Race;

/// <summary>
/// The Socialist Rally's story: the Ministry's letters to the driver (the player, by the name of the KGB file; {NAME}). One beat is a few pages; a page is a heading and short paragraphs the card wraps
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

    static readonly Dictionary<string, Page[]> Beats = new()
    {
        ["intro"] = new[]
        {
            new Page("A TELEGRAM FROM THE MINISTRY", new[]
            {
                "COMRADE {NAME},",
                "THE DEPARTMENT OF ENTHUSIASM HAS CHOSEN YOU, PEASANT, TO BE THE NEXT HERO OF THE STATE. WHY YOU? NOBODY KNOWS. SOMEONE HAD TO BE CHOSEN.",
                "THIS IS AN HONOUR. BETTER LOOK HONOURED. A FRIENDLY ADVICE.",
            }),
            new Page("YOUR CAR", new[]
            {
                "THE STATE HAS BUILT YOU A PYATYORKA. MODEL 2105. IT HAS FOUR WHEELS. THREE ARE REQUIRED.",
                "IT RUNS ON DIESEL. IT BEHAVES LIKE A DUTY OFFICER: SLOW, HONEST AND FILTHY. IF YOU PROVE YOUR WORTHINESS TO THE STATE THEN WE CONSIDER GIVING YOU PROPER RALLY CARS.",
            }, AckStamp: "ISSUED"),
        },

        // The rest of the opening letter: shown after the DIESEL INFO, and the Kolkhoz T TOUR follows it (RaceScene.Story.cs, StartRun).
        ["intro_posting"] = new[]
        {
            new Page("YOUR FIRST POSTING", new[]
            {
                "REPORT TO KOLKHOZ NO.3, ILYICH´S LAMP WHERE THE HARVEST IS ALWAYS EXCELLENT. BEST IN THE WORLD OF COURSE.",
                "THE DEPARTMENT SETS YOU NORMS. A NORM IS A LAP TIME YOU CANNOT BEAT. TRY ANYWAY.",
            }),
            new Page("THE SMALL PRINT", new[]
            {
                "BRONZE FOR AN HONEST TRIER. SILVER FOR A GOOD COMRADE. GOLD FOR A TRUE HERO OF THE STATE.",
                "NO MEDAL AT ALL AND THE GULAG IS WAITING. FOR MOTIVATIONAL PURPOSES ONLY.",
                "THE DEPARTMENT OF ENTHUSIASM",
            }, AckStamp: "POSTED"),
        },

        // The finale: gold on all four tracks on SPUTNIK (the Chief Test Pilot, RaceScene.SputnikCeremony.cs); the credits follow it and the profile's KGB file is stamped CASE CLOSED.
        ["finale"] = new[]
        {
            new Page("THE ROAD IS FULFILLED", new[]
            {
                "COMRADE {NAME},",
                "THE DEPARTMENT OF ENTHUSIASM CONFIRMS: ALL FOUR TRACKS, ALL ON GOLD. NOBODY BELIEVED IT. NOBODY WAS ASKED.",
                "THE FUNERAL BUDGET HAS BEEN REASSIGNED TO ENTHUSIASM.",
            }),
            new Page("YOUR REWARD", new[]
            {
                "THE STATE AWARDS YOU THE TITLE HERO OF THE STATE. IT COMES WITH NO PAYMENT, NO HOUSE AND NO QUESTIONS.",
                "YOU LOOKED HONOURED. THAT WAS A FRIENDLY ADVICE. THE ADVICE WORKED.",
            }),
            new Page("THE LAST PAGE", new[]
            {
                "YOUR FILE IS CLOSED.",
                "IT WAS NEVER OPEN.",
                "THE DEPARTMENT OF ENTHUSIASM",
            }, "CASE CLOSED"),
        },

        ["post_atomgrad"] = new[]
        {
            new Page("ATOMGRAD-4: THE ZONE", new[]
            {
                "REPORT TO ATOMGRAD-4, WHERE THE FOREST IS RED BECAUSE OF AUTUMN. ONLY AUTUMN. THE DOSIMETER AGREES, BECAUSE WE TOLD IT TO.",
            }),
            new Page("WATCH THE LIMIT", new[]
            {
                "STAY ON THE ROAD. THE GROUND IS NOT AS FINE AS THE DOSIMETER SAYS.",
                "IF YOU GLOW TOO MUCH THE INSPECTOR WILL WASH YOU. THE SOAP IS FREE. YOUR TIME IS NOT.",
            }, AckStamp: "POSTED"),
        },

        ["post_siberia"] = new[]
        {
            new Page("SIBLAG NO.2: FIVE YEARS IN FOUR", new[]
            {
                "REPORT TO SIBLAG NO.2. YOU ARE FREE TO LEAVE WHENEVER YOU LIKE. LEAVING REQUIRES A SIGNATURE, AND THE SIGNATURE IS BUSY.",
            }),
            new Page("WATCH THE ICE", new[]
            {
                "ICE, SNOW AND SOFT BANKS. THE PLOUGHS HAVE RIGHT OF WAY. THEY DO NOT ASK, AND YOU DO NOT OBJECT.",
                "PRISONERS CROSS IN A COLUMN. LET THEM. THEY ARE ALSO ON A SCHEDULE.",
            }, AckStamp: "POSTED"),
        },

        ["post_bonus"] = new[]
        {
            new Page("POLIGON 17: THE EXERCISE", new[]
            {
                "REPORT TO POLIGON 17 FOR THE EXERCISE. THE EXERCISE IS LIVE. THE ROAD IS OPEN. DO NOT CONFUSE THESE.",
                "THREE HINDS, TWO TANKS AND A MISSILE BATTERY WILL BE USING THE ROAD. THEY WERE NOT TOLD ABOUT YOU.",
            }),
            new Page("WATCH THE SKY", new[]
            {
                "THE COOK HAS NOT BEEN INFORMED OF THE EXERCISE. HIS SOUP IS ALSO LIVE.",
                "STOP FOR FUEL AT THE DEPOT. EVERYTHING ELSE HERE IS A TARGET.",
            }, AckStamp: "POSTED"),
        },

        ["fuel_petrol"] = new[]
        {
            new Page("PETROL: THE REFERENCE", new[]
            {
                "YOU HAVE PROVEN YOUR WORTHINESS. THE DUTY OFFICER WILL NOT BE PLEASED. HE IS NEVER PLEASED. DRIVE.",
            }, AckStamp: "ISSUED"),
        },

        ["fuel_rocket"] = new[]
        {
            new Page("ROCKET FUEL: FROM THE AIRBASE", new[]
            {
                "THE AIRBASE HAS LOST SOME FUEL. WE DID NOT NOTICE. YOU DID NOT NOTICE EITHER.",
                "IF THE AIRBASE ASKS, YOU WERE ALWAYS HONEST.",
            }, AckStamp: "ISSUED"),
        },

        ["fuel_sputnik"] = new[]
        {
            new Page("SPUTNIK: THE TEST PILOTS", new[]
            {
                "THE TEST PILOTS HAVE ASKED FOR SOMEONE EXPENDABLE. YOU WERE AVAILABLE.",
                "THE STATE HAS NEVER BEEN PROUDER. OR LESS INFORMED.",
            }, AckStamp: "ISSUED"),
        },
    };
}
