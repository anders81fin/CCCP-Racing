using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The hooks of the development-only test code (src/Tests, RaceScene.Viewer*Test/ViewerWindowed*/ViewerSpike/ViewerFreeze, RaceScene.Lan*Test).
/// A release build (Configuration ExportRelease, see CCCPRacing.csproj) does not compile those files: a partial method without an
/// implementation is removed together with its calls, so production code calls the hooks plainly and has no #if.
/// A new test hook that production code must call belongs here (declaration only); its body stays in the test file as "partial void ...".
/// </summary>
public partial class RaceScene
{
    partial void CameraBoostProbe();
    partial void CustomBuildHook(string id);      // custom tracks: the windowed test makes one named track fail to build (RaceScene.ViewerWindowedCustomTracks.cs)
    partial void TapeCoverHook(string when);      // --tape-force / --tape-cover-dump (RaceScene.ViewerTapeCoverTest.cs): forced hits and the new actors' poses written out, for the world-tape coverage scene tests
    partial void ViewerSpikeTick(float dt);
    partial void ViewerFreezeTick(float dt);
    partial void ViewerTestTick(float dt);
    partial void ViewerLifecycleTick(float dt);
    partial void ViewerFidelityTick(float dt);
    partial void LanBoardsProbeTick();
    partial void LanMenuProbeTick();      // --lan-menu-probe (RaceScene.LanMenuTest.cs)
    partial void LanKeepProbeTick();
    partial void LanKeepProbeOff();
    partial void LanLeaveProbeTick();
    partial void LanExportUiProbe();
    partial void LanWorldCheck();
    // LAN motion authority (RaceScene.LanMotionTest.cs, --lan-motion-probe / --lan-contact-probe)
    partial void LanMotionProbeHost();
    partial void LanMotionProbeSnapshot(LanDriver d, CCCPRacing.Net.Snapshot snap);
    partial void LanMotionProbeClient(CCCPRacing.Net.Snapshot correction, Vector3 ownBefore);
    partial void LanMotionProbeAdopted(LanDriver d, CCCPRacing.Net.LanMotionReport report, int reapplied);
    partial void LanMotionProbeTransfer(LanDriver d, CCCPRacing.Net.LanCarEvent e, string why);
    partial void LanMotionProbeApplied(CCCPRacing.Net.LanCarEvent e, Vector3 before);
    partial void LanContactProbeStarted();
    partial void LanContactProbeHit(float hit);
    partial void TrackChainTick(float dt);      // --track-chain=a,b,c: the track changes of a play session, driven through the game's own menu functions (RaceScene.ViewerWindowedTrackChain.cs)

    // Set by the test flags (parsed in production code); read only by the test files.
    bool _lanBoardProbe, _lanLeaveProbe, _lanMotionProbe, _lanMenuProbe;
}
