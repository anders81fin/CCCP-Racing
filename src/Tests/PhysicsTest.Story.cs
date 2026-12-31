using System;
using System.IO;
using System.Linq;
using CCCPRacing.Race;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>The Ministry's letters (StoryScript.cs): every beat the game asks for exists, every character is in the pixel font (no apostrophes), a beat is shown once per profile.</summary>
    void StoryTest()
    {
        GD.Print("Story: the Ministry's letters");
        string[] wanted = { "intro", "post_atomgrad", "post_siberia", "post_bonus", "fuel_petrol", "fuel_rocket", "fuel_sputnik", "finale" };
        foreach (string id in wanted) Check(StoryScript.For(id) is { Length: > 0 }, $"story: beat {id} exists");
        Check(StoryScript.For("intro").Length == 1 && StoryScript.For("intro_posting") == null && StoryScript.For("post_ilyich") == null && StoryScript.PostingOf("bonus") == "post_bonus" && StoryScript.FuelOf(FuelGrade.Rocket) == "fuel_rocket", "story: the opening letter (the telegram) has one page (the Kolkhoz has no posting letter of its own), the ids follow the tracks and fuels");
        Check(StoryScript.For(StoryScript.FuelOf(FuelGrade.Diesel)) == null, "story: DIESEL has no page of its own (the car is in the opening letter)");

        Check(StoryScript.For("finale") is { Length: 1 } fin && fin[0].Stamp == "CASE CLOSED", "story: the finale is one page with the CASE CLOSED stamp");
        string[] issued = { "intro", "fuel_petrol", "fuel_rocket", "fuel_sputnik" }, posted = { "post_atomgrad", "post_siberia", "post_bonus" };
        Check(issued.All(id => StoryScript.For(id)[^1].AckStamp == "ISSUED") && posted.All(id => StoryScript.For(id)[^1].AckStamp == "POSTED")
            && StoryScript.Ids.All(id => StoryScript.For(id).Take(StoryScript.For(id).Length - 1).All(p => p.AckStamp == null))
            && StoryScript.Ids.Where(id => !issued.Contains(id) && !posted.Contains(id)).All(id => StoryScript.For(id).All(p => p.AckStamp == null))
            && StoryScript.Ids.All(id => StoryScript.For(id).All(p => p.Stamp == null || p.AckStamp == null))
            && StoryScript.For("finale")[^1].Stamp == "CASE CLOSED",
            "story: the briefings' letters end with ISSUED (a car: the opening's and each fuel's) and POSTED (a posting: the opening's and each track's) on the reader's acknowledgement, on their last page only; no other letter has one, the finale keeps CASE CLOSED");
        Check(StoryScript.Ids.All(id => StoryScript.For(id).Length == 1), "story: every telegram is one page (2026-12-31: the briefing films say the rest)");
        Check(new[] { "post_atomgrad", "post_siberia", "post_bonus" }.All(id => StoryScript.For(id)[0].Body[2].StartsWith("REPORT FOR DUTY IMMEDIATELY TO ") && StoryScript.For(id)[0].Title == StoryScript.For("intro")[0].Title), "story: the three postings are one template with the place changed");
        var bad = StoryScript.Ids.SelectMany(id => StoryScript.For(id).SelectMany(p => p.Body.Prepend(p.Title)).Select(t => (id, t)))
            .Where(x => x.t.Replace("{NAME}", "COMRADE").Any(c => !PixelFont.CanDraw(c) || c == '\'')).ToList();
        Check(bad.Count == 0, "story: every character is in the pixel font and there are no apostrophes" + (bad.Count > 0 ? $" ({bad[0].id}: {bad[0].t})" : ""));
        Check(StoryScript.Ids.All(id => StoryScript.For(id).All(p => p.Title.Length <= 31 && p.Body.Sum(b => b.Length) <= 330)), "story: every heading fits the card at double size and every page the card at single size");

        // the Ministry's notes on the medals: every one exists for the four tracks, all drawable, one sentence or two (wrapped on the screen)
        bool notes = true; string badNote = null;
        foreach (string trk in new[] { "ilyich", "atomgrad", "siberia", "bonus" })
            foreach (var m in new[] { NormPlan.Medal.Bronze, NormPlan.Medal.Silver, NormPlan.Medal.Gold })
            {
                string n = StoryScript.MedalNote(trk, m);
                if (n == null || n.Length > 70 || n.Any(c => !PixelFont.CanDraw(c) || c == '\'')) { notes = false; badNote ??= $"{trk} {m}"; }
            }
        Check(notes && StoryScript.MedalNote("ilyich", NormPlan.Medal.None) == null, "story: a note for every track and medal, drawable and short" + (badNote != null ? $" ({badNote})" : ""));
        Check(StoryScript.GulagLine(1) == null && StoryScript.GulagLine(3) != null && StoryScript.GulagLine(10) != null, "story: the gulag lines for the 3rd, 5th and 10th sentence, the 1st has the usual");

        string root = Directory.CreateTempSubdirectory("story").FullName;
        try
        {
            var dir = PlayerFiles.Dir(root, 1);
            DirAccess.MakeDirRecursiveAbsolute(dir);
            var campaign = new Campaign(dir);
            Check(!campaign.StorySeen("intro"), "story: a fresh profile has seen nothing");
            campaign.MarkStorySeen("intro");
            Check(campaign.StorySeen("intro") && !campaign.StorySeen("post_atomgrad") && new Campaign(dir).StorySeen("intro"), "story: a seen beat is kept on the profile and only that one");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
