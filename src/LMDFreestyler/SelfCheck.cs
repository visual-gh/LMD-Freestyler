#if DEBUG
using LMDFreestyler.Control;
using LMDFreestyler.Game;
using LMDFreestyler.Tricks;
using UnityEngine;

namespace LMDFreestyler;

/// <summary>Checks of the logic kept apart from Unity, run on demand by the dev-only recon tool (`selfcheck`). Debug builds only.</summary>
internal static class SelfCheck
{
    private const float Step = 0.02f;

    public static string Run()
    {
        var failed = new List<string>();
        var count = 0;

        void Check(bool ok, string what)
        {
            count++;
            if (!ok)
            {
                failed.Add(what);
            }
        }

        Check(Bails(1f, StyleKind.NoHander, true), "a style at touchdown is a bail");
        Check(!Bails(1f, StyleKind.None, true), "no style, no bail");
        Check(!Bails(0.1f, StyleKind.NoHander, true), "a bump is no jump");
        Check(!Bails(1f, StyleKind.NoHander, false), "the bail can be turned off");
        Check(LandsAfterRespawn(false) == false, "a crash in mid-air: the respawn is no landing");
        Check(LandsAfterRespawn(true), "the first real flight after a respawn is a landing");

        var slope30 = Quaternion.Euler(30f, 0f, 0f) * Vector3.up;
        Check(Mathf.Abs(LandingWatch.Angle(Quaternion.Euler(30f, 0f, 0f) * Vector3.up, slope30)) < 0.01f, "on the slope is 0 degrees off");
        Check(LandingWatch.Bad(LandingWatch.Angle(Quaternion.Euler(0f, 0f, 70f) * Vector3.up, Vector3.up), 60f), "roll counts in the one angle");
        Check(LandingWatch.Bad(LandingWatch.Angle(Quaternion.Euler(-100f, 0f, 0f) * Vector3.up, slope30), 60f), "on the back on a slope");
        Check(!LandingWatch.Bad(LandingWatch.Angle(Quaternion.Euler(-20f, 0f, 0f) * Vector3.up, Vector3.up), 60f), "a nose-up landing is fine");
        Check(!LandingWatch.Bad(180f, 0f), "a limit of 0 is off");

        Check(Mathf.Abs(LandingSettle.Seconds(25f) - 0.2f) < 0.001f && LandingSettle.Seconds(-25f) == LandingSettle.Seconds(25f), "25 degrees settle in 0.2 s, either way");
        Check(LandingSettle.Seconds(170f) == LandingSettle.MaxSeconds, "a settle is capped so it never reads as slow");
        Check(LandingWatch.BodyDown(120f, 60f, 24f, 24f) && LandingWatch.BodyDown(120f, 60f, 23f, 24f), "upside down with the rider at or under the ground is a crash, airborne or not");
        Check(!LandingWatch.BodyDown(120f, 60f, 25f, 24f), "upside down in clear air is still a flip");
        Check(!LandingWatch.BodyDown(30f, 60f, 24f, 24f), "low to the ground on the wheels is a landing");
        Check(!LandingWatch.BodyDown(120f, 0f, 24f, 24f), "a limit of 0 turns the body check off too");
        Check(LandingWatch.Bumped(-3.9f, 0f) && LandingWatch.Bumped(-3.9f, -1f), "a fall stopped or slowed in the air is a hit");
        Check(!LandingWatch.Bumped(-3.9f, -4.1f) && !LandingWatch.Bumped(2f, 1.8f) && !LandingWatch.Bumped(0f, 0f), "plain gravity is not");
        Check(LandingWatch.BodyRule(0.5f, 100f, 60f, true, false) == null, "a bump at an angle under 120 is no crash");
        Check(LandingWatch.BodyRule(0.5f, 150f, 60f, true, false) == "bump", "a bump upside down is the body");
        Check(LandingWatch.BodyRule(0.5f, 90f, 60f, false, true) == "body point", "a rider point down is a crash");
        Check(LandingWatch.BodyRule(0.1f, 170f, 60f, true, true) == null, "takeoff grace: nothing counts on the lip");
        Check(LandingWatch.BodyRule(0.5f, 50f, 60f, true, true) == null, "under the limit nothing counts");

        // Flat ground with the rear hit on a facet tilted 35 degrees still reads as flat.
        var flatPoints = new[] { new Vector3(0f, 0f, 0.8f), new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0f, -0.8f), new Vector3(-0.5f, 0f, 0f) };
        var lumpy = new[] { Vector3.up, Vector3.up, Quaternion.Euler(35f, 0f, 0f) * Vector3.up, Vector3.up };
        var allHit = new[] { true, true, true, true };
        Check(GroundPlane.Normal(flatPoints, lumpy, allHit, out var lumpyNormal) == "plane" && Vector3.Angle(lumpyNormal, Vector3.up) < 0.5f, "a lumpy facet doesn't tilt the ground");

        // A rock face in front, with a high hit and a level normal, is left out and the other three still make the plane.
        var rockPoints = (Vector3[])flatPoints.Clone();
        rockPoints[0].y = 0.6f;
        var rockNormals = new[] { Vector3.back, Vector3.up, Vector3.up, Vector3.up };
        Check(GroundPlane.Normal(rockPoints, rockNormals, allHit, out var rockNormal) == "plane" && Vector3.Angle(rockNormal, Vector3.up) < 0.5f, "a rock face is not the trail");
        Check(GroundPlane.Normal(flatPoints, lumpy, new[] { false, false, false, false }, out _) == null, "nothing below, no ground");

        // 30 degrees downhill along the heading, read from the points alone.
        var drop = Mathf.Tan(30f * Mathf.Deg2Rad) * 0.8f;
        var hillPoints = new[] { new Vector3(0f, -drop, 0.8f), new Vector3(0.5f, 0f, 0f), new Vector3(0f, drop, -0.8f), new Vector3(-0.5f, 0f, 0f) };
        GroundPlane.Normal(hillPoints, new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up }, allHit, out var hill);
        Check(Mathf.Abs(GroundPlane.Pitch(hill, 0f) - 30f) < 0.1f && Mathf.Abs(GroundPlane.Pitch(hill, 180f) + 30f) < 0.1f, "slope pitch is positive downhill");

        var eased = GroundPlane.Ease(Vector3.up, hill, Step);
        var easedLong = Vector3.up;
        for (var i = 0; i < 25; i++)
        {
            easedLong = GroundPlane.Ease(easedLong, hill, Step);
        }

        Check(Vector3.Angle(eased, Vector3.up) < 10f && Vector3.Angle(easedLong, hill) < 1f, "a sudden normal is smoothed, then followed");

        // At contact the game's pitch is still the flight's, then it swings at 320 deg/s.
        var settleIn = new LandingSettle();
        var gamePitch = 25f;
        settleIn.Begin(25f, gamePitch);
        var settleSteps = 0;
        var settleOver = false;
        var settleJump = 0f;
        var settleLast = gamePitch;
        var settleFirst = -1f;
        var settleDown = -1;
        while ((settleIn.Offset != 0f || settleSteps == 0) && settleSteps < 200)
        {
            gamePitch = Mathf.MoveTowards(gamePitch, 0f, 320f * Step);
            settleIn.Step(Step, gamePitch);
            var shown = gamePitch + settleIn.Offset;
            settleOver |= shown < -2.5f;
            settleJump = Mathf.Max(settleJump, Mathf.Abs(shown - settleLast));
            settleFirst = settleFirst < 0f ? Mathf.Abs(shown - settleLast) : settleFirst;
            settleDown = settleDown < 0 && shown <= 0.01f ? settleSteps : settleDown;
            settleLast = shown;
            settleSteps++;
        }

        Check(!settleOver, "a settle comes down with a small dip of the suspension, no more");
        Check(settleSteps * Step < 0.6f && settleSteps * Step > 0.1f, "a settle ends, and takes visible time");
        Check(settleJump < 320f * Step, "a settle is slower than the game's swing");
        Check(settleFirst < settleJump * 0.5f, "a settle eases in: it falls from rest, it doesn't jolt");
        Check(settleDown * Step > 0.15f && settleDown * Step < LandingSettle.MaxSeconds, "25 degrees come down in visible time, never slow");
        settleIn.Begin(10f, 10f);
        settleIn.Step(Step, 10f);
        Check(settleIn.Offset == 0f || Mathf.Abs(settleIn.Offset) < 0.05f, "a landing already on the game's pitch adds nothing");
        settleIn.Reset();
        Check(settleIn.Step(Step, 50f) == 0f, "no settle after it ended");
        Check(Judged(owned: true, airSteps: 30, bounce: false) == Mathf.CeilToInt(LandingWatch.Window / Step), "an owned landing is judged until it has settled");
        Check(Judged(owned: false, airSteps: 30, bounce: false) == 0, "a plain jump is never judged");
        Check(Judged(owned: true, airSteps: 2, bounce: false) > 0, "a short owned flight is judged too");
        Check(Judged(owned: true, airSteps: 30, bounce: true, contactSteps: 9) > Mathf.CeilToInt(LandingWatch.Window / Step), "a bounce starts the watch over");
        Check(Judged(owned: true, airSteps: 30, bounce: true, contactSteps: 3) == Mathf.CeilToInt(LandingWatch.Window / Step), "a wheel's tap on the way over is no landing: only the real one is judged");
        Check(Judged(owned: true, airSteps: 30, bounce: false, contactSteps: 3) == Mathf.CeilToInt(LandingWatch.Window / Step), "a landing that stays down is judged, from its first contact");

        Check(Agility.Normalized(1000, 0) == 0f && Agility.Normalized(1000, 6) == 1f && Agility.Normalized(1000, 9) == 1f, "agility clamped to the bars");
        Check(Agility.Normalized(7000, 5) == 1f, "the Super Bike is the most agile");
        var previous = -1f;
        var monotonic = true;
        for (var bar = 0; bar <= 6; bar++)
        {
            var rate = Agility.Rate(Agility.Normalized(1000, bar), 220f, 420f);
            monotonic &= rate > previous && rate >= 220f && rate <= 420f;
            previous = rate;
        }

        Check(monotonic, "rates rise with agility, inside the limits");

        Check(StickInput.Shape(new Vector2(0.1f, 0.1f), 0.2f) == Vector2.zero, "dead zone");
        Check(StickInput.Shape(new Vector2(1f, 1f), 0.2f).magnitude <= 1.001f, "diagonals stay in the circle");
        Check(Mathf.Abs(StickInput.Shape(new Vector2(0f, 1f), 0.2f).y - 1f) < 0.001f, "full stick reaches 1");
        Check(StickInput.Mirror(new Vector2(0.5f, -1f), true) == new Vector2(-0.5f, -1f) && StickInput.Mirror(new Vector2(0.5f, -1f), false) == new Vector2(0.5f, -1f),
            "mirrored, the stick's sideways flips and up and down stay");
        Check(StickInput.LeanHeld(0x0100, false, false) && !StickInput.LeanHeld(0x0300, false, false) && StickInput.LeanHeld(0, true, false) && !StickInput.LeanHeld(0x0200, false, false),
            "Lean is LB alone, LB + RB belongs to LMD VR");
        Check(StickInput.JumpHeld(0x0200, false, false) && !StickInput.JumpHeld(0x0300, false, false) && StickInput.JumpHeld(0, true, false) && !StickInput.JumpHeld(0x0100, false, false),
            "Jump is RB alone, LB + RB belongs to LMD VR");
        Check(!StickInput.ClaimsBoth(0x0300, false, false), "from level ground LB + RB stays the camera chord's");
        Check(StickInput.ClaimsBoth(0x0300, true, false) && StickInput.LeanHeld(0x0300, false, true) && StickInput.JumpHeld(0x0300, false, true), "with a wheel up it is a lean and a jump");
        Check(StickInput.ClaimsBoth(0x0300, false, true), "and stays so when the wheel comes down mid-hold");
        Check(!StickInput.ClaimsBoth(0x0100, true, true) && !StickInput.ClaimsBoth(0x0200, true, true), "one let go ends it");
        Check(!StickInput.JumpHeld(0x0100, false, true) && !StickInput.LeanHeld(0x0200, false, true), "alone, each is still only itself");

        Check(Styles.Pick(StyleKind.None, StickInput.TrickLeft) == StyleKind.TabletopLeft && Styles.Pick(StyleKind.None, StickInput.TrickRight) == StyleKind.TabletopRight, "left and right pick Tabletop");
        Check(Styles.Pick(StyleKind.None, StickInput.TrickUp) == StyleKind.Superman && Styles.Pick(StyleKind.None, StickInput.TrickDown) == StyleKind.NoHander, "up and down");
        Check(Styles.Pick(StyleKind.NoHander, 0) == StyleKind.None, "nothing held, no style");
        Check(Styles.Pick(StyleKind.NoHander, StickInput.TrickDown | StickInput.TrickLeft) == StyleKind.NoHander, "a thumb rolling over the stick keeps the trick");
        Check(Styles.Pick(StyleKind.NoHander, StickInput.TrickLeft) == StyleKind.TabletopLeft, "a new direction takes over");
        Check(StickInput.TricksOf(Vector2.up) == StickInput.TrickUp && StickInput.TricksOf(Vector2.left) == StickInput.TrickLeft && StickInput.TricksOf(new Vector2(0.2f, -0.3f)) == 0, "the stick picks a trick once it is pushed far enough");
        Check(StickInput.TricksOf(new Vector2(0.7f, 0.7f)) == (StickInput.TrickUp | StickInput.TrickRight), "a diagonal holds both, so rolling the thumb keeps the trick");
        Check(StickInput.StickTricksOf(0, Vector2.up) == StickInput.TrickUp && StickInput.StickTricksOf(0x0100, Vector2.left) == StickInput.TrickLeft && StickInput.StickTricksOf(0x0200, Vector2.right) == StickInput.TrickRight, "the right stick picks a trick with no button, and with one shoulder held");
        Check(StickInput.StickTricksOf(0x0300, Vector2.up) == 0, "LB + RB leaves the right stick to LMD VR");
        Check(StickInput.StickTricksOf(0, new Vector2(0f, 0.4f)) == 0, "a small push is no trick");
        Check(AirPoseFilter.Follow(0f) == 0f && AirPoseFilter.Follow(1f / 60f) < 0.25f && AirPoseFilter.Follow(1f) > 0.99f, "the air filter takes a jolt over several steps, and catches up");
        Check(AirPoseFilter.NextWeight(0f, true, 0f, 0.06f) == 0.5f && AirPoseFilter.NextWeight(0f, false, 1f, 1f) == 0f, "it eases on in the air and off on the ground");
        Check(AirPoseFilter.NextWeight(1f, false, 0.1f, 0.01f) == 1f && Mathf.Approximately(AirPoseFilter.NextWeight(1f, false, 0.3f, 0.05f), 0.8f), "it holds through the landing's first moment, then lets go");
        Check(Suspension.NextWeight(0f, 0.04f, float.MaxValue, 0.01f) == 0f && Suspension.NextWeight(0f, 0.1f, 0f, 0.01f) == 1f, "the suspension takes a flight, not a bump");
        Check(Suspension.NextWeight(1f, 0f, 0.4f, 0.01f) == 1f && Mathf.Approximately(Suspension.NextWeight(1f, 0f, 0.6f, 0.03f), 0.9f), "it holds after the landing, then hands back to the game");
        Check(Suspension.Kick(0.5f) == 0f && Suspension.Kick(1.5f) > 0f && Suspension.Kick(10f) == Suspension.Kick(6f), "no sink under the threshold, and a most");
        Check(Suspension.Hang(0.5f, 0.6f, 1f / 240f) == 0.5f + Suspension.ExtendSpeed / 240f && Suspension.Hang(0.5f, 0.501f, 1f / 240f) == 0.501f && Suspension.Hang(0.5f, 0.4f, 1f) == 0.5f, "a hanging wheel extends at the cap, and the game's compression doesn't pull it in");
        Check(Suspension.Bound(2f, 0.5f) == 0.5f + Suspension.MaxOff && Suspension.Bound(-2f, 0.5f) == 0.5f - Suspension.MaxOff && Suspension.Bound(0.62f, 0.58f, 0.6f) == 0.6f, "a wheel stays within its travel of the game's, and the fork within its length, whatever the ground reads as");
        var sink = (Value: 0f, Speed: Suspension.Kick(1.5f));
        var deepest = 0f;
        var overshoot = 0f;
        var settledAt = -1f;
        for (var t = 0f; t < 1f; t += 1f / 240f)
        {
            sink = Suspension.Spring(sink.Value, sink.Speed, 1f / 240f);
            deepest = Mathf.Max(deepest, sink.Value);
            overshoot = Mathf.Min(overshoot, sink.Value);
            if (settledAt < 0f && t > 0.1f && Mathf.Abs(sink.Value) < 0.002f && Mathf.Abs(sink.Speed) < 0.05f)
            {
                settledAt = t;
            }
        }

        Check(deepest > 0.015f && deepest < 0.03f && overshoot < -0.001f && overshoot > -0.008f && settledAt > 0.15f && settledAt < 0.4f, $"a 1.5 m/s landing sinks the frame ~2.3 cm (on top of the planted tyres), rebounds once a little, settles in ~0.3 s (sink {deepest:0.000}, over {overshoot:0.000}, settled {settledAt:0.00})");
        Check(Smooth.TurnRate(Quaternion.identity, Quaternion.identity, Step) == Vector3.zero, "no turn, no rate");
        Check(Mathf.Abs(Smooth.TurnRate(Quaternion.identity, Quaternion.Euler(10f, 0f, 0f), 0.1f).x - 100f) < 0.5f, "the rate is degrees per second");
        Check(!Game.BikeRig.Finite(new Vector3(float.NaN, 0f, 0f)) && !Game.BikeRig.Finite(new Quaternion(0f, 0f, 0f, float.PositiveInfinity)) && Game.BikeRig.Finite(Vector3.one), "a broken pose is seen");
        Check(Styles.SwingTarget(0f, 0f).Pitch > 30f, "a Superman with no flip still hangs off the bike");
        Check(Styles.SwingTarget(-300f, 0f).Pitch > Styles.SwingTarget(0f, 0f).Pitch && Styles.SwingTarget(300f, 0f).Pitch < Styles.SwingTarget(0f, 0f).Pitch, "the body arrives late, either way round");
        Check(Styles.SwingTarget(3000f, 0f).Pitch > 0f && Styles.SwingTarget(-3000f, 3000f).Pitch <= 80f && Mathf.Abs(Styles.SwingTarget(0f, 3000f).Yaw) <= 30f, "the swing keeps off the seat and stays behind the bars");
        float styleWeight = 0f, styleSpeed = 0f, stylePeak = 0f, styleFirst = 0f;
        for (var i = 0; i < 120; i++)
        {
            (styleWeight, styleSpeed) = Styles.StepWeight(styleWeight, styleSpeed, 1f, 11f, 1f / 60f);
            stylePeak = Mathf.Max(stylePeak, styleWeight);
            styleFirst = i == 0 ? styleWeight : styleFirst;
        }

        Check(styleFirst < 0.1f, "a style doesn't snap in");
        Check(Mathf.Abs(styleWeight - 1f) < 0.02f && stylePeak > 1f && stylePeak < 1.15f, "a style arrives crisply, with a small overshoot");
        for (var i = 0; i < 120 && styleWeight > 0f; i++)
        {
            (styleWeight, styleSpeed) = Styles.StepWeight(styleWeight, styleSpeed, 0f, 11f, 1f / 60f);
        }

        Check(styleWeight == 0f, "a style lets go completely, and not past rest");

        Check(GroundLean.LiftAuthority(0f, 0f) <= 0.05f, "stopped, a lean lifts almost nothing");
        Check(GroundLean.LiftAuthority(0f, 1f) == 1f, "starting to pedal lifts easiest");
        Check(Mathf.Abs(GroundLean.LiftAuthority(1f, 1f) - 0.6f) < 0.001f, "less at top speed, still enough");
        Check(GroundLean.LiftAuthority(0.5f, 1f) > GroundLean.LiftAuthority(0.5f, 0f), "pedalling lifts more than coasting");
        Check(GroundLean.PressAuthority(0f, 0f) == 0f && GroundLean.PressAuthority(0.05f, 0f) < 0.05f, "coasting slowly, the rear stays down");
        Check(GroundLean.PressAuthority(0.5f, 1f) > 0.9f && GroundLean.PressAuthority(1f, 0f) > 0.5f, "braking or speed lifts the rear");

        Check(Lean(1f, -1f, 0f, 0f).Angle == 0f, "a stopped bike does not wheelie from a lean");
        Check(Lean(1f, -1f, 0.05f, 0f).Angle == 0f, "nor does one at a crawl");
        Check(Lean(0.3f, -1f, 0f, 1f).Angle > 5f, "pedalling away it does");
        Check(Lean(0.6f, -1f, 0.7f, 1f).Angle > 15f, "at riding speed a full pull lifts within about half a second, pedalling");
        Check(Lean(0.6f, -1f, 0.7f, 0f).Angle > 10f, "and coasting");
        Check(Lean(1f, -0.2f, 0.7f, 1f).Angle == 0f, "a small touch of the stick lifts nothing");
        Check(Lean(0.4f, 1f, 0.6f, 0f).Angle < -10f, "at riding speed the rear lifts within half a second, no brake needed");
        Check(Lean(1f, 1f, 0.03f, 0f).Angle == 0f, "at a crawl it does not");
        Check(GroundLean.SteerShare(0f, 1f) == 1f && GroundLean.SteerShare(-10f, 1f) == 1f, "both wheels down, or a nose press, the steering is the game's");
        Check(Mathf.Abs(GroundLean.SteerShare(30f, 1f) - 0.79f) < 0.001f &&GroundLean.SteerShare(5f, 1f) > GroundLean.SteerShare(30f, 1f), "a wheelie turns less, and more so as it lifts");
        Check(GroundLean.Drives(0f) && GroundLean.Drives(30f) && GroundLean.Drives(-2f) && !GroundLean.Drives(-10f), "pedalling drives on both wheels and a wheelie, not on a nose manual");
        Check(GroundLean.SteerShare(30f, 0.65f) < GroundLean.SteerShare(30f, 1f), "and less on a less agile bike");
        var manual = Lean(0.25f, -1f, 0.1f, 1f);
        var fellBack = 0f;
        for (var i = 0; i < 200; i++)
        {
            fellBack = Mathf.Max(fellBack, manual.Step(Step, 0f, 0.1f, 0f, 0f));
        }

        Check(manual.Angle < 5f && fellBack > 0f, "below the balance point the front falls back, and lands with an impact");
        Check(Lean(3f, -1f, 0.1f, 1f).Angle > 35f && Lean(6f, -1f, 0.1f, 1f).Angle <= 46f, "overpulled, it goes on over, and settles near the limit");
        Check(Lean(0.45f, -1f, 0.53f, 1f).Angle >= 10f, "the break-out stays easy at riding pace");
        var rise = new GroundLean();
        float risePeak = 0f, riseKnock = 0f, riseAt30 = 0f;
        for (var i = 0; i < 360; i++)
        {
            var before = rise.Velocity;
            rise.Step(Step, -1f, 0.53f, 1f, 0f);
            risePeak = Mathf.Max(risePeak, rise.Velocity);
            riseKnock = Mathf.Max(riseKnock, before - rise.Velocity);
            riseAt30 = rise.Angle < 30f ? (i + 1) * Step : riseAt30;
        }

        Check(riseAt30 >= 0.8f && riseAt30 <= 1.3f, $"a full pull at riding pace reaches balance in about a second ({riseAt30:0.00} s)");
        Check(risePeak <= 55f, $"it rises with weight ({risePeak:0} deg/s)");
        Check(riseKnock < 2f, $"no dead stop anywhere ({riseKnock:0.0} deg/s lost in one step)");
        Check(Mathf.Abs(rise.Velocity) < 0.5f, "a full pull settles");
        var hard = new GroundLean();
        hard.Seed(40f, 120f);
        float hardPeak = 0f, hardKnock = 0f;
        for (var i = 0; i < 360; i++)
        {
            var before = hard.Velocity;
            hard.Step(Step, -1f, 0f, 1f, 0f);
            hardPeak = Mathf.Max(hardPeak, hard.Angle);
            hardKnock = Mathf.Max(hardKnock, before - hard.Velocity);
        }

        Check(hardPeak < 55f && hard.Angle < 46f && hardKnock < 12f, $"so does a catch landed at 40 degrees rising at 120 deg/s, past the limit and back ({hardPeak:0} degrees at most, {hardKnock:0.0} deg/s lost in one step)");
        Check(Lean(1.2f, -1f, 0.53f, 0f).Angle > Lean(1.2f, -1f, 0.1f, 0f).Angle, "bikes and speed still matter");

        Check(PitchControl.RollsOff(30f, false, false) && !PitchControl.RollsOff(30f, true, false) && !PitchControl.RollsOff(5f, false, false), "a wheelie rolling off is not a pop, and a small lean is neither");
        Check(PitchControl.RollsOff(0f, false, true) && !PitchControl.RollsOff(0f, true, true), "a bounce off that flight is still it, unless popped");
        Check(PitchControl.RearShift(0f, 0.58f, 0f, Step) == 0f, "at level the bike stays the game's");

        // Near the ground the flip's offset is in the game's position, so both bikes touch down together. Up high it isn't.
        Check(PitchControl.CarryShare(0f) == 1f && PitchControl.CarryShare(0.25f) == 1f, "touching down, the bike on screen is the game's");
        Check(PitchControl.CarryShare(1f) == 0f && PitchControl.CarryShare(5f) == 0f, "up high, a flip turns around the rider as before");
        var carryJump = 0f;
        for (var h = 1f; h > 0.25f; h -= 0.02f)
        {
            carryJump = Mathf.Max(carryJump, PitchControl.CarryShare(h - 0.02f) - PitchControl.CarryShare(h));
        }

        Check(carryJump < 0.06f, $"and it comes in smoothly ({carryJump:0.000} per 2 cm of height)");
        Check(PitchControl.StepShare(0.2f, 1f, Step) == 1f, "the carry comes in at once as the ground comes");
        Check(PitchControl.CarryShare(0.25f, 11f) == 1f && PitchControl.CarryShare(1f, 1f) == 0f, "full at the ground however fast, none up high on a hop");
        {
            // Falling fast at 11 m/s, the carry still moves no more than 0.12 m of a 1.7 m offset a step.
            var worst = 0f;
            for (var h = 5f; h > 0.25f; h -= 11f * Step)
            {
                worst = Mathf.Max(worst, (PitchControl.CarryShare(h - 11f * Step, 11f) - PitchControl.CarryShare(h, 11f)) * 1.7f);
            }

            Check(worst < 0.12f, $"falling fast the carry comes in over time ({worst:0.000} m a step)");
        }
        {
            // When the ground drops away over a rock's edge, a 1.7 m carry goes back gently and never in one throw.
            var share = 1f;
            var steps = 0;
            var worst = 0f;
            while (share > 0f && steps < 200)
            {
                var next = PitchControl.StepShare(share, 0f, Step);
                worst = Mathf.Max(worst, (share - next) * 1.7f);
                share = next;
                steps++;
            }

            Check(share == 0f && worst < 0.06f && steps * Step < 0.8f, $"over an edge the carry goes back gently ({worst:0.000} m a step, {steps * Step:0.00} s)");
        }
        {
            // The camera takes a 1.7 m carry over a few tenths of a second, at most 0.2 m in a step.
            var lag = new Vector3(0f, 1.7f, 0f);
            var velocity = Vector3.zero;
            var worst = 0f;
            var steps = 0;
            while (lag != Vector3.zero && steps < 200)
            {
                var next = PitchControl.FadeCameraLag(lag, ref velocity, Step);
                worst = Mathf.Max(worst, (lag - next).magnitude);
                lag = next;
                steps++;
            }

            Check(lag == Vector3.zero && worst < 0.2f && steps * Step < 1.5f, $"the camera eases a carry in ({worst:0.000} m a step, {steps * Step:0.00} s)");
        }

        // A small hop's backflip falls through the carry band with the drawn bike 0.8 m above the game's. The game's bike must
        // move one way, steadily, with no shake.
        {
            var flight = 1.3f;
            var carriedY = 0f;
            var lastStep = 0f;
            var flips = 0;
            for (var i = 0; i < 40; i++)
            {
                flight -= 3f * Step;
                var gameY = flight + carriedY;
                var next = 0.8f * PitchControl.CarryShare(PitchControl.UncarriedClearance(gameY, carriedY, 0f, 0f));
                var step = next - carriedY;
                if (step * lastStep < 0f)
                {
                    flips++;
                }

                if (step != 0f)
                {
                    lastStep = step;
                }

                carriedY = next;
            }

            Check(flips == 0 && Mathf.Abs(carriedY - 0.8f) < 0.001f, $"a hop's flip carries in steadily, no shake ({flips} turns)");
        }
        foreach (var tilt in new[] { 10f, 20f, 30f, 40f })
        {
            // The rear axle, turned around the origin by the tilt and then lifted, ends where it started.
            var axle = 0.32f * Mathf.Cos(tilt * Mathf.Deg2Rad) - 0.58f * Mathf.Sin(tilt * Mathf.Deg2Rad) + PitchControl.TiltLift(tilt, 0.58f, 0.32f);
            Check(Mathf.Abs(axle - 0.32f) < 0.0001f, $"the rear axle stays at its height at {tilt} degrees");
        }

        var noseLift = PitchControl.TiltLift(69f, 0.58f, 0.32f);
        var upY = Mathf.Cos(15f * Mathf.Deg2Rad);
        Check(Mathf.Abs(PitchControl.GroundedLift(noseLift, 0.55f, upY) - (noseLift - 0.55f * upY)) < 0.0001f && PitchControl.GroundedLift(noseLift, 0f, upY) == noseLift &&
              PitchControl.GroundedLift(noseLift, -0.1f, upY) == noseLift && PitchControl.GroundedLift(noseLift, 2f, upY) == 0f,
            "a settling landing lifts from the ground: the game's origin stranded above it comes off, one on or under it takes nothing");
        var rearShift = 0f;
        var rearJump = 0f;
        for (var i = 0; i < 120; i++)
        {
            var next = PitchControl.RearShift(rearShift, 0.58f, 30f, Step);
            rearJump = Mathf.Max(rearJump, next - rearShift);
            rearShift = next;
        }

        Check(Mathf.Abs(rearShift - 0.4f) < 0.01f, $"a held wheelie settles on the cap, turning or not ({rearShift:0.00} m)");
        Check(rearJump < 0.05f, $"and gets there without a jump ({rearJump:0.000} m in one step)");
        for (var i = 0; i < 120; i++)
        {
            rearShift = PitchControl.RearShift(rearShift, 0.58f, 0f, Step);
        }

        Check(rearShift < 0.01f, "it goes away with the lift");

        Check(GroundLean.Stopping(false, 1f, 0f, 0f, 1.5f) && !GroundLean.Stopping(false, 1f, 1f, 0f, 1.5f), "stopped means slow with no pedal");
        Check(GroundLean.Stopping(true, 1.8f, 0f, 0f, 1.5f) && !GroundLean.Stopping(false, 1.8f, 0f, 0f, 1.5f) && !GroundLean.Stopping(true, 2.1f, 0f, 0f, 1.5f), "and it has a margin to go off");
        Check(GroundLean.Stopping(false, 7f, 0f, 1f, 1.5f) && !GroundLean.Stopping(false, 7f, 0f, 0f, 1.5f), "the brake starts it early, or the foot is down first");

        Check(PitchControl.StepHold(-30f, 0f, Step) == -30f, "LB keeps the angle");
        Check(Mathf.Abs(PitchControl.StepHold(-30f, 1f, 1f) + 30f - 60f) < 0.01f || PitchControl.StepHold(-30f, 1f, 1f) == 15f, "the stick moves it");
        Check(PitchControl.StepHold(14f, 1f, 1f) == 15f && PitchControl.StepHold(-44f, -1f, 1f) == -45f, "up to the limits");
        Check(PitchControl.StepHold(30f, 1f, 1f) == 30f && PitchControl.StepHold(30f, -1f, 0.1f) < 30f, "and a take-off past one stays there until moved back");
        Check(PitchControl.Catchable(5f, 60f) && PitchControl.Catchable(40f, 60f) && PitchControl.Catchable(-5f, 60f) && PitchControl.Catchable(-15f, 60f), "a catch takes 5 to 40 up, 5 to 15 down");
        Check(!PitchControl.Catchable(4f, 60f) && !PitchControl.Catchable(41f, 60f) && !PitchControl.Catchable(-4f, 60f) && !PitchControl.Catchable(-16f, 60f), "and nothing else");
        Check(PitchControl.Catchable(40f, 0f) && !PitchControl.Catchable(31f, 30f) && !PitchControl.Catchable(-11f, 10f), "a catch stays under a lowered crash limit, so it can't also be judged a crash");

        Check(StickInput.JumpArmed(true, true, true) && !StickInput.JumpArmed(false, true, true), "a press held through something doesn't count");
        Check(StickInput.JumpArmed(false, false, true), "until it's let go");
        Check(!StickInput.JumpArmed(true, true, false) && !StickInput.JumpArmed(true, false, false), "and nothing counts while the ride can't take it");
        var stopped = new GroundLean();
        stopped.Seed(36f, 0f);
        var stoppedSteps = 0;
        var stoppedImpact = 0f;
        while (stopped.Angle > 0f && stoppedSteps < 120)
        {
            stoppedImpact = stopped.Step(Step, -1f, 0.05f, 0f, 0f, true);
            stoppedSteps++;
        }

        Check(stoppedSteps * Step < 0.65f && stoppedImpact > 0f, $"stopped, the wheel comes down past balance with the stick pulled, in {stoppedSteps * Step:0.00} s");
        Check(stoppedImpact * 0.2f <= 25f, "and lands softly");
        stopped.Seed(-12f, 0f);
        for (var i = 0; i < 60; i++)
        {
            stopped.Step(Step, 1f, 0f, 0f, 1f, true);
        }

        Check(stopped.Angle == 0f, "a nose press comes down the same way");

        var pivotTurn = Quaternion.Euler(-90f, 0f, 0f);
        Check(PitchControl.PivotOffset(Quaternion.identity, Quaternion.identity) == Vector3.zero, "no rotation, no offset");
        Check(PitchControl.PivotOffset(Quaternion.identity, pivotTurn).magnitude > 1f, "a quarter flip moves the origin around the pivot");

        var fast = BackflipSeconds(0f, 260f, 0.4f);
        var slow = BackflipSeconds(0f, 150f, 0.6f);
        Check(fast >= 1.4f && fast < slow && slow <= 3f, $"backflip takes 1.4 to 3 s, light to heavy ({fast:0.00}, {slow:0.00})");
        Check(BackflipSeconds(AirSpin.TakeoffSeed(true, 0f, -1f, 200f), 200f, 0.5f) < BackflipSeconds(0f, 200f, 0.5f), "a pull at a pop's lip beats a pull in mid-air");
        Check(AirSpin.TakeoffSeed(true, 30f, 0f, 200f) == 0f && AirSpin.TakeoffSeed(true, -30f, 0f, 200f) == 0f, "an ordinary jump gets no seed");
        Check(Mathf.Abs(AirSpin.TakeoffSeed(true, -1000f, -1f, 200f)) <= 150f, "the seed is capped");
        Check(AirSpin.TakeoffSeed(true, 400f, 0f, 200f) == 0f, "popping off a lip nose down with the stick free carries nothing, however sharp the lip");
        Check(AirSpin.TakeoffSeed(true, -200f, 0f, 200f) < 0f, "a pop off a ramp takes its nose-up kick");
        Check(AirSpin.TakeoffSeed(true, 200f, 0.5f, 200f) > AirSpin.TakeoffSeed(true, 0f, 0.5f, 200f), "a push at a pop's lip takes the lip along");
        Check(AirSpin.TakeoffSeed(false, 400f, 0f, 200f) == 0f && AirSpin.TakeoffSeed(false, -400f, 0f, 200f) == 0f && AirSpin.TakeoffSeed(false, -400f, -1f, 200f) == 0f && AirSpin.TakeoffSeed(false, 0f, 1f, 200f) == 0f,
            "without a pop nothing is seeded on any slope, stick or not: a drop is the base game's until the stick moves");

        Check(!PitchControl.TakesSpin(new Vector2(1f, 0.2f), false) && PitchControl.TakesSpin(new Vector2(0f, 0.3f), false) &&
              PitchControl.TakesSpin(new Vector2(1f, 0f), true) && !PitchControl.TakesSpin(Vector2.zero, true) && !PitchControl.TakesSpin(new Vector2(0.2f, 0f), true),
            "sideways alone is the game's air steering, unless a trick is held");

        var spin = new AirSpin();
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 0.3f, new Vector2(0f, -1f), 260f, 0.4f);
        Check(Quaternion.Angle(spin.Rotation, Quaternion.identity) < 60f, "torque alone does not start a flip quickly");
        Fly(spin, 0.5f, new Vector2(0f, -1f), 260f, 0.4f);
        var top = spin.Omega.magnitude;
        Fly(spin, 0.5f, Vector2.zero, 260f, 0.4f);
        Check(spin.Omega.magnitude > top * 0.7f, "it keeps spinning after the stick is released");

        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 1.2f, new Vector2(0.7f, -0.7f), 260f, 0.4f);
        Check(Mathf.Abs(spin.Omega.x + spin.Omega.y) < 1f && spin.Omega.z == 0f, "a diagonal is one rotation around one axis");
        AirSpin.Decompose(spin.Rotation, 0f, out _, out _, out var corkRoll);
        Check(Mathf.Abs(corkRoll) > 10f, "a cork rolls without any roll input");

        var tilted = Quaternion.Euler(-16f, 0f, 0f);
        spin.Begin(tilted, AirSpin.CarriedYaw(tilted, 120f));
        float turned = 0f, slowest = float.MaxValue;
        for (var i = 0; i < Mathf.RoundToInt(0.3f / Step); i++)
        {
            spin.Step(Step, new Vector2(1f, 0.4f), 260f, 0.4f);
            AirSpin.Decompose(spin.Rotation, turned, out var now, out _, out _);
            slowest = Mathf.Min(slowest, (now - turned) / Step);
            turned = now;
        }

        Check(slowest > 110f, $"taking over a 360 the game was turning at 120 deg/s carries the turn on (slowest {slowest:0} deg/s)");

        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 0.25f, new Vector2(0.7f, -0.2f), 260f, 0.4f);
        Fly(spin, 2.5f, Vector2.zero, 260f, 0.4f);
        AirSpin.Decompose(spin.Rotation, 0f, out var whipHeading, out _, out var whipRoll);
        Check(Mathf.Abs(whipHeading) < 3f && Mathf.Abs(whipRoll) < 3f, "a small commitment whips back");

        // With Spin Assist off the stick is the rate, and the bike stops when it lets go.
        var stopIn = 0.43f * AirSpin.StopShare + Step;
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 1.5f, new Vector2(0f, -1f), 260f, 0.43f, false);
        var full = spin.Omega.magnitude;
        var letGo = StopOf(spin, Vector2.zero, 260f, 0.43f);
        Check(full > 255f && letGo.Seconds <= stopIn && letGo.Degrees < 25f,
            $"without Spin Assist a flip let go at the top rate stops ({full:0} deg/s, stopped in {letGo.Seconds:0.00} s, {letGo.Degrees:0} degrees on)");
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 1.5f, new Vector2(0f, -0.5f), 260f, 0.43f, false);
        var halfFromRest = spin.Omega.magnitude;
        Fly(spin, 1f, new Vector2(0f, -1f), 260f, 0.43f, false);
        Fly(spin, 0.5f, new Vector2(0f, -0.5f), 260f, 0.43f, false);
        Check(Mathf.Abs(halfFromRest - 130f) < 3f && Mathf.Abs(spin.Omega.magnitude - 130f) < 3f,
            $"half a stick is half the rate, from rest and from full ({halfFromRest:0} and {spin.Omega.magnitude:0} deg/s)");
        spin.Begin(Quaternion.identity, new Vector3(-260f, 0f, 0f));
        var againstSeconds = 0f;
        while (spin.Omega.x < 0f && againstSeconds < 2f)
        {
            spin.Step(Step, new Vector2(0f, 1f), 260f, 0.43f, false);
            againstSeconds += Step;
        }

        Check(againstSeconds <= stopIn, $"pushed the other way it stops at least as fast as let go ({againstSeconds:0.00} s)");
        spin.Begin(Quaternion.identity, new Vector3(150f, 0f, 0f));
        Fly(spin, 0.5f, Vector2.zero, 260f, 0.43f, false);
        var kickOff = spin.Omega.magnitude;
        spin.Begin(Quaternion.identity, new Vector3(150f, 0f, 0f));
        Fly(spin, 0.5f, Vector2.zero, 260f, 0.43f);
        Check(kickOff < 0.5f && spin.Omega.magnitude > 120f, $"a kick from the lip with no stick stops without it, carries on with it ({kickOff:0} against {spin.Omega.magnitude:0} deg/s)");
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 1.5f, new Vector2(1f, 0f), 260f, 0.43f, false);
        Fly(spin, 0.5f, new Vector2(0f, -1f), 260f, 0.43f, false);
        Check(Mathf.Abs(spin.Omega.y) < 1f, $"a 360 stops when the stick goes to a flip instead ({spin.Omega.y:0.0} deg/s of yaw left)");
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 0.25f, new Vector2(0.7f, -0.2f), 260f, 0.4f, false);
        Fly(spin, 2.5f, Vector2.zero, 260f, 0.4f, false);
        AirSpin.Decompose(spin.Rotation, 0f, out var stillHeading, out _, out var stillRoll);
        Check(Mathf.Abs(stillHeading) < 3f && Mathf.Abs(stillRoll) < 3f, "and a small tweak still whips back");

        // A backflip with a little sideways, then let go, keeps that sideways when it comes round past level.
        spin.Begin(Quaternion.identity, Vector3.zero);
        Fly(spin, 0.6f, new Vector2(0.06f, -1f), 260f, 0.4f);
        var flipKick = 0f;
        var lastYaw = spin.Omega.y;
        for (var i = 0; i < 400; i++)
        {
            spin.Step(Step, Vector2.zero, 260f, 0.4f);
            flipKick = Mathf.Max(flipKick, Mathf.Abs(spin.Omega.y - lastYaw));
            lastYaw = spin.Omega.y;
        }

        Check(flipKick < 0.2f, $"a flip coming round has no snap ({flipKick:0.00} deg/s per step)");

        AirSpin.Decompose(Quaternion.Euler(0f, 40f, 0f) * Quaternion.Euler(-200f, 0f, 0f), 40f, out var flipHeading, out var flipPitch, out var flipRoll);
        Check(Mathf.Abs(flipHeading - 40f) < 0.1f && Mathf.Abs(Mathf.DeltaAngle(flipPitch, -200f)) < 0.1f && Mathf.Abs(flipRoll) < 0.1f, "past the vertical a flip stays a flip");

        // An upright bike with its last reading half a turn away is never handed to the game turned round and on its back.
        AirSpin.Decompose(Quaternion.Euler(0f, 200f, 0f) * Quaternion.Euler(10f, 0f, 0f), 20f, out var backHeading, out var backPitch, out var backRoll);
        Check(Mathf.Abs(Mathf.DeltaAngle(backHeading, 200f)) < 0.1f && Mathf.Abs(backPitch - 10f) < 0.1f && Mathf.Abs(backRoll) < 0.1f,
            $"an upright bike is upright for the game too, whatever the heading was (heading {backHeading:0}, pitch {backPitch:0}, roll {backRoll:0})");
        AirSpin.Decompose(Quaternion.Euler(10f, 0f, 0f) * Quaternion.Euler(0f, 0f, 100f), 0f, out var tieHeading, out _, out var tieRoll);
        AirSpin.Decompose(Quaternion.Euler(10f, 0f, 0f) * Quaternion.Euler(0f, 0f, 125f), 0f, out var overHeading, out _, out var overRoll);
        Check(Mathf.Abs(tieHeading) < 0.1f && Mathf.Abs(tieRoll - 100f) < 0.1f && Mathf.Abs(Mathf.DeltaAngle(overHeading, 180f)) < 0.1f && Mathf.Abs(overRoll) < 60f,
            "near a tie the reading holds, and changes over once the other is clearly closer");

        // Random corks, with the game's air steering moving the heading between steps, never turn the game's bike over under an
        // upright drawn one, nor further from it than the drawn roll and the margin.
        var random = new System.Random(18);
        var worstUpright = 0f;
        var worstGap = 0f;
        for (var run = 0; run < 400; run++)
        {
            var cork = new AirSpin();
            cork.Begin(Quaternion.identity, Vector3.zero);
            var stick = new Vector2((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f);
            var hold = 0.3f + (float)random.NextDouble() * 1.8f;
            var steer = ((float)random.NextDouble() * 2f - 1f) * 2.5f;
            var corkHeading = 0f;
            for (var t = 0f; t < 3f; t += Step)
            {
                cork.Step(Step, t < hold ? stick : Vector2.zero, 260f, 0.43f);
                AirSpin.Decompose(cork.Rotation, corkHeading + steer, out corkHeading, out var corkPitch, out var roll);
                var gap = Quaternion.Angle(cork.Rotation, Quaternion.Euler(0f, corkHeading, 0f) * Quaternion.Euler(corkPitch, 0f, 0f));
                worstGap = Mathf.Max(worstGap, gap);
                if ((cork.Rotation * Vector3.up).y > 0.85f)
                {
                    worstUpright = Mathf.Max(worstUpright, gap);
                }
            }
        }

        Check(worstUpright < 33f && worstGap < 106f, $"the game's bike stays the closest it can be to the one on screen (upright {worstUpright:0} degrees apart at most, {worstGap:0} anywhere)");
        Check(AirSpin.MayHandBack(-10f, 0f, 10f, Vector2.zero) && !AirSpin.MayHandBack(-120f, 0f, 10f, Vector2.zero) && !AirSpin.MayHandBack(-10f, 30f, 10f, Vector2.zero) && !AirSpin.MayHandBack(-10f, 0f, 10f, Vector2.up),
            "the game's levelling returns only near level");

        Check(Mathf.Abs(Agility.PopHeight(0) - 0.35f) < 0.001f && Mathf.Abs(Agility.PopHeight(6) - 0.8f) < 0.001f, "pop height follows the Jumping bar");
        Check(Mathf.Abs(JumpCharge.PopSpeed(0.35f) - 2.96f) < 0.01f && Mathf.Abs(JumpCharge.PopSpeed(0.8f) - 4.47f) < 0.01f, "pop speeds from height");
        Check(Charged(0.4f, true) > Charged(0.1f, true) && Charged(0.1f, true) > 0f, "holding longer pops higher");
        Check(Mathf.Approximately(Charged(0.4f, true), Charged(2f, true)), "the preload tops out");
        Check(Charged(0.4f, false) == 0f, "no pop without a wheel on the ground");
        Check(JumpCharge.Loaded(false, 0f, 0.5f) && JumpCharge.Loaded(false, 0.5f, 0f) && JumpCharge.Loaded(false, 0.5f, 0.5f), "either wheel is enough to pop");
        Check(!JumpCharge.Loaded(true, 0.5f, 0.5f) && !JumpCharge.Loaded(false, 0f, 0f), "not in the air, and not with no load");
        var flicker = new JumpCharge();
        for (var i = 0; i < 24; i++)
        {
            flicker.Step(Step, true, i != 10, 0.8f);
        }

        Check(Mathf.Approximately(flicker.Crouch, 1f), "a step with no load does not lose the hold");
        Check(flicker.Step(Step, false, false, 0.8f) == 0f && flicker.Step(Step, false, true, 0.8f) > 4f, "a release on such a step pops on the next");
        var coast = new JumpCharge();
        coast.Step(Step, true, true, 0.8f);
        var tapBlocks = coast.CostsSprint;
        for (var i = 0; i < 12; i++)
        {
            coast.Step(Step, true, true, 0.8f);
        }

        var holdBlocks = coast.CostsSprint;
        coast.Step(Step, false, true, 0.8f);
        Check(!tapBlocks && holdBlocks && !coast.CostsSprint, "a tap keeps the sprint, a hold costs it, and the release gives it back");

        var settle = (Value: 0f, Speed: 0f);
        for (var i = 0; i < 100; i++)
        {
            settle = Smooth.Spring(settle.Value, settle.Speed, 1f, 150f, 20f, Step);
        }

        Check(Mathf.Abs(settle.Value - 1f) < 0.02f, "the rider's spring settles on its target");

        Check(Mathf.Abs(Agility.SpinUp(0) - 0.4f) < 0.001f && Mathf.Abs(Agility.SpinUp(6) - 0.6f) < 0.001f, "stable bikes spin up slower");

        return failed.Count == 0 ? $"selfcheck ok ({count} checks)" : $"selfcheck FAILED {failed.Count}/{count}:\n" + string.Join("\n", failed);
    }

    // Holds jump, releases it, and returns the pop speed.
    private static float Charged(float seconds, bool wheelsDown)
    {
        var jump = new JumpCharge();
        for (var i = 0; i < Mathf.RoundToInt(seconds / Step); i++)
        {
            jump.Step(Step, true, wheelsDown, 0.8f);
        }

        return jump.Step(Step, false, wheelsDown, 0.8f);
    }

    private static GroundLean Lean(float seconds, float stickY, float speed01, float pedal)
    {
        var lean = new GroundLean();
        for (var i = 0; i < Mathf.RoundToInt(seconds / Step); i++)
        {
            lean.Step(Step, stickY, speed01, pedal, 0f);
        }

        return lean;
    }

    private static void Fly(AirSpin spin, float seconds, Vector2 stick, float top, float spinUp, bool keepSpinning = true)
    {
        for (var i = 0; i < Mathf.RoundToInt(seconds / Step); i++)
        {
            spin.Step(Step, stick, top, spinUp, keepSpinning);
        }
    }

    // With Spin Assist off, the seconds until the bike stands still and the degrees it turns meanwhile.
    private static (float Seconds, float Degrees) StopOf(AirSpin spin, Vector2 stick, float top, float spinUp)
    {
        float seconds = 0f, degrees = 0f;
        while (spin.Omega.magnitude > 0.01f && seconds < 2f)
        {
            spin.Step(Step, stick, top, spinUp, false);
            seconds += Step;
            degrees += spin.Omega.magnitude * Step;
        }

        return (seconds, degrees);
    }

    // Seconds of full back stick to a full turn, summing the rate rather than reading the rotation.
    private static float BackflipSeconds(float seed, float top, float spinUp)
    {
        var spin = new AirSpin();
        spin.Begin(Quaternion.identity, new Vector3(seed, 0f, 0f));
        var turned = 0f;
        var time = 0f;
        while (turned < 360f && time < 10f)
        {
            spin.Step(Step, new Vector2(0f, -1f), top, spinUp);
            turned += Mathf.Abs(spin.Omega.x) * Step;
            time += Step;
        }

        return time;
    }

    // Flies one made-up jump with the trick held throughout, and returns whether the touchdown bails.
    private static bool Bails(float air, StyleKind style, bool bailOnLanding)
    {
        var run = new TrickRun();
        run.Tick(Step, false, false, style, bailOnLanding);
        for (var i = 0; i < Mathf.RoundToInt(air / Step); i++)
        {
            run.Tick(Step, true, false, style, bailOnLanding);
        }

        return run.Tick(Step, false, false, style, bailOnLanding);
    }

    // How many steps a landing is judged, with an optional bounce three steps after first contact.
    private static int Judged(bool owned, int airSteps, bool bounce, int contactSteps = 3)
    {
        var watch = new LandingWatch();
        var judged = 0;
        void Tick(int steps, bool airborne, bool isOwned)
        {
            for (var i = 0; i < steps; i++)
            {
                judged += watch.Tick(Step, airborne, isOwned, false) ? 1 : 0;
            }
        }

        Tick(1, false, false);
        Tick(airSteps, true, owned);
        if (bounce)
        {
            // The mod lets go at contact, so the bounce no longer reads as owned.
            Tick(contactSteps, false, false);
            Tick(5, true, false);
        }

        Tick(100, false, false);
        return judged;
    }

    // A flight, a mid-air crash with the airborne flag stuck on, a respawn, and optionally a second flight.
    private static bool LandsAfterRespawn(bool flyAgain)
    {
        var run = new TrickRun();
        void Tick(int steps, bool airborne, bool crashed)
        {
            for (var i = 0; i < steps; i++)
            {
                run.Tick(Step, airborne, crashed, StyleKind.None, true);
            }
        }

        Tick(1, false, false);
        Tick(30, true, false);
        Tick(30, true, true);

        // The respawn's stale airborne steps must not count as a flight either.
        Tick(30, true, false);
        Tick(1, false, false);
        if (flyAgain)
        {
            Tick(30, true, false);
            Tick(1, false, false);
        }

        return run.Landed;
    }
}
#endif
