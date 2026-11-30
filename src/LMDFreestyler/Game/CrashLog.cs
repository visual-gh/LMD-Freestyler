using System.Globalization;
using System.Text;
using HarmonyLib;
using Il2Cpp;
using Il2CppMegagon.Downhill.Vehicle;
using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Control;
using MelonLoader.Utils;
using UnityEngine;

namespace LMDFreestyler.Game;

/// <summary>A log line for every crash, so a crash the base game wouldn't have can be told from a fair one. The game crashes a rider
/// through Method_Private_Void_CrashReason_0 at once, or Method_Private_Void_CrashReason_Boolean_0 first takes control away
/// and the rider comes off later as LostControl. Both get a line, and so does a crashed flag with neither call seen.</summary>
internal static class CrashLog
{
    /// <summary>Set while Freestyler crashes the rider itself. That crash logs its own line.</summary>
    public static bool Ours;

    private static float _airTime;
    private static float _lastFlight;
    private static float _groundTime;
    private static float _top;
    private static float _fallSpeed;
    private static float _speed;
    private static bool _ownedFlight;
    private static bool _wasAirborne;

    private static bool _logged; // this crash has its line already
    private static bool _losing; // control taken away, rider not yet off
    private static float _losingAt;
    private static Impact? _impact;

    private struct Impact
    {
        public float Time;
        public Vector3 At;
        public Vector3 Speed;
        public float Force;
        public string Type;
    }

    private struct Row
    {
        public float T;
        public bool Air;
        public Vector3 GamePosition;
        public float Heading;
        public float Pitch;
        public float VerticalSpeed;
        public float Speed;
        public Vector3 DrawnPosition;
        public Quaternion Drawn;
        public float FrontLoad;
        public float RearLoad;
        public bool Owned;
        public bool Crashed;
        public Vector3 Ground;
        public float YawRate;
        public float Steer;
        public float VelocityHeading;
    }

    private const int HistorySteps = 150;
    private static readonly Row[] History = new Row[HistorySteps];
    private static int _next;
    private static int _count;

    /// <summary>Each physics step after the game's. Tracks the flight's highest point and last speeds, and logs a crash nothing else caught.</summary>
    public static void Track(BikeLocomotion bike)
    {
        try
        {
            Follow(bike);
        }
        catch (Exception e)
        {
            // Never throw inside the game's physics step.
            Mod.Log.Warning("crash log: " + e.Message);
        }
    }

    public static void Record(BikeLocomotion bike)
    {
        if (!Config.CrashDetails)
        {
            return;
        }

        try
        {
            var body = GameState.Body(bike);
            GameState.TryGroundNormal(out var ground, out _, out _);
            History[_next] = new Row
            {
                T = Time.fixedTime,
                Air = GameState.Airborne(bike),
                GamePosition = GameState.Position(bike),
                Heading = GameState.Heading(bike),
                Pitch = GameState.Pitch(bike),
                VerticalSpeed = GameState.VerticalSpeed(bike),
                Speed = GameState.Speed(bike),
                DrawnPosition = body.position,
                Drawn = body.rotation,
                FrontLoad = GameState.FrontLoad(bike),
                RearLoad = GameState.RearLoad(bike),
                Owned = Config.Enabled && PitchControl.Owned,
                Crashed = GameState.Crashed(bike),
                Ground = ground,
                YawRate = GameState.YawRate(bike),
                Steer = GameState.Steer(bike),
                VelocityHeading = GameState.VelocityHeading(bike),
            };
            _next = (_next + 1) % HistorySteps;
            _count = Mathf.Min(_count + 1, HistorySteps);
        }
        catch (Exception e)
        {
            Mod.Log.Warning("crash details: " + e.Message);
        }
    }

    private static void Follow(BikeLocomotion bike)
    {
        if (GameState.Crashed(bike))
        {
            if (!_logged)
            {
                _logged = true;
                _losing = bike.prop_CrashReason_0 == CrashReason.NoCrash;
                _losingAt = Time.fixedTime;
                Mod.Log.Msg(FormattableString.Invariant(
                    $"Game crash with no call of its crash methods seen: crashed flag {bike.field_Private_Boolean_2}, reason {bike.prop_CrashReason_0}, pending {bike.field_Private_CrashReason_0}; {Flight(bike)}."));
                Details(bike, "no crash call seen", bike.prop_CrashReason_0);
            }

            return;
        }

        _logged = false;
        _losing = false;
        var y = GameState.Position(bike).y;
        var airborne = GameState.Airborne(bike);
        if (airborne)
        {
            if (!_wasAirborne)
            {
                _airTime = 0f;
                _ownedFlight = false;
            }

            _top = _airTime > 0f ? Mathf.Max(_top, y) : y;
            _airTime += Time.fixedDeltaTime;
            _ownedFlight |= Config.Enabled && PitchControl.Owned;
            _groundTime = 0f;
        }
        else
        {
            if (_wasAirborne)
            {
                _lastFlight = _airTime;
                _groundTime = 0f;
            }

            _groundTime += Time.fixedDeltaTime;
            _top = y;
        }

        _wasAirborne = airborne;
        _fallSpeed = -GameState.VerticalSpeed(bike);
        _speed = GameState.Speed(bike);
    }

    [HarmonyPatch(typeof(BikeLocomotion), nameof(BikeLocomotion.Method_Private_Void_CrashReason_0))]
    private static class GameCrash
    {
        private static void Prefix(BikeLocomotion __instance, CrashReason __0)
        {
            try
            {
                if (Ours)
                {
                    _logged = true;
                    Details(__instance, "Freestyler's own crash", __0);
                }
                else if (!GameState.Crashed(__instance))
                {
                    _logged = true;
                    Mod.Log.Msg(Line(__instance, __0));
                    Details(__instance, "the game's crash", __0);
                }
                else if (_losing)
                {
                    _losing = false;
                    Mod.Log.Msg(FormattableString.Invariant(
                        $"Game crash after losing control: {__0} ({__instance.field_Private_CrashReason_0} pending), {Time.fixedTime - _losingAt:0.00} s after the control went; {Flight(__instance)}."));
                    Details(__instance, "the end of a loss of control", __instance.field_Private_CrashReason_0);
                }
            }
            catch (Exception e)
            {
                // Never throw inside the game's crash.
                Mod.Log.Warning("crash log: " + e.Message);
            }
        }
    }

    public static void PatchExtras(HarmonyLib.Harmony harmony)
    {
        Patch(harmony, nameof(BikeLocomotion.Method_Private_Void_CrashReason_Boolean_0), nameof(LosingControl));
        Patch(harmony, nameof(BikeLocomotion.Method_Public_Virtual_Final_New_Void_ValueTypePublicSealedIImpactVeSiVeTrSiVeVeUnique_ObstacleType_0), nameof(ObstacleImpact));
    }

    private static void Patch(HarmonyLib.Harmony harmony, string method, string prefix)
    {
        try
        {
            harmony.Patch(AccessTools.Method(typeof(BikeLocomotion), method), new HarmonyMethod(AccessTools.Method(typeof(CrashLog), prefix)));
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"crash log: no hook on {method}: {e.GetBaseException().Message}");
        }
    }

    private static void LosingControl(BikeLocomotion __instance, CrashReason __0, bool __1)
    {
        try
        {
            if (GameState.Crashed(__instance))
            {
                return;
            }

            _logged = true;
            _losing = true;
            _losingAt = Time.fixedTime;
            Mod.Log.Msg(FormattableString.Invariant($"Game: losing control ({__0}, {__1}): the bike rolls on and the rider comes off in a moment; {Flight(__instance)}."));
            Details(__instance, "the control taken away", __0);
        }
        catch (Exception e)
        {
            Mod.Log.Warning("crash log: " + e.Message);
        }
    }

    private static void ObstacleImpact(ValueTypePublicSealedIImpactVeSiVeTrSiVeVeUnique __0, ObstacleType __1)
    {
        try
        {
            if (Config.CrashDetails)
            {
                _impact = new Impact { Time = Time.fixedTime, At = __0.field_Private_Vector3_0, Speed = __0.field_Private_Vector3_1, Force = __0.field_Private_Single_0, Type = __1.ToString() };
            }
        }
        catch (Exception e)
        {
            Mod.Log.Warning("crash log: " + e.Message);
        }
    }

    private static string Flight(BikeLocomotion bike)
    {
        var airborne = GameState.Airborne(bike);
        var where = airborne || _airTime > 0f && _groundTime == 0f
            ? FormattableString.Invariant($"in the air after {_airTime:0.00} s (the game's limit {bike.m_maxFreeFallTime:0} s), {Mathf.Max(0f, _top - GameState.Position(bike).y):0.0} m below its highest point (limit {bike.m_maxFreeFallHeight:0} m)")
            : FormattableString.Invariant($"on the ground {_groundTime:0.00} s after a {_lastFlight:0.00} s flight");
        return FormattableString.Invariant($"{where}, falling {_fallSpeed:0.0} m/s at {_speed:0.0} m/s; pitch {GameState.Pitch(bike):0} (nose down +)");
    }

    private static string Line(BikeLocomotion bike, CrashReason reason)
    {
        string freestyler;
        if (!Config.Enabled)
        {
            freestyler = "off";
        }
        else
        {
            var shownOff = PitchControl.ShownPosition(bike) - GameState.Position(bike);
            freestyler = FormattableString.Invariant(
                $"{(_ownedFlight ? "flew the last flight" : "left the last flight to the game")}, bike drawn {shownOff.magnitude * 100f:0} cm from the game's");
        }

        return $"Game crash: {reason}, {Flight(bike)} | Freestyler: {freestyler}.";
    }

    private static void Details(BikeLocomotion bike, string what, CrashReason reason)
    {
        if (!Config.CrashDetails)
        {
            return;
        }

        try
        {
            Mod.Log.Msg(DetailText(bike, what, reason, SaveHistory(reason)));
        }
        catch (Exception e)
        {
            Mod.Log.Warning("crash details: " + e.Message);
        }
    }

    private static string DetailText(BikeLocomotion bike, string what, CrashReason reason, string file)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        void Add(string text) => sb.Append("\n    ").Append(text);

        var heading = GameState.Heading(bike);
        var game = Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(GameState.Pitch(bike), 0f, 0f);
        var body = GameState.Body(bike);
        var drawn = body.rotation;
        var pose = PitchControl.Pose;
        var gamePosition = GameState.Position(bike);
        var drawnPosition = body.position;
        GameState.TryGroundNormal(out var normal, out var raw, out var source);

        sb.Append(string.Format(c, "Crash details ({0}): {1} ({2})", what, reason, (int)reason));
        Add(string.Format(c, "time: {0}; ground contact {1:0.00} s ago; airborne flag {2}; crashed flag {3}, reason {4}, pending {5}",
            GameState.Airborne(bike) ? string.Format(c, "in the air {0:0.00} s", _airTime) : string.Format(c, "on the ground {0:0.00} s after a {1:0.00} s flight", _groundTime, _lastFlight),
            GameState.Airborne(bike) ? _airTime : 0f, GameState.Airborne(bike), bike.field_Private_Boolean_2, bike.prop_CrashReason_0, bike.field_Private_CrashReason_0));
        Add(string.Format(c, "speed (game): vertical {0:0.0} m/s, horizontal {1:0.0} m/s; over the last step: game's bike {2}, drawn bike {3}",
            GameState.VerticalSpeed(bike), GameState.Speed(bike), Moved(true), Moved(false)));
        Add(string.Format(c, "travel: the game's velocity points {0:0}, {1:0} deg off its heading; yaw rate {2:0} deg/s, steering {3:0.00}",
            GameState.VelocityHeading(bike), Mathf.DeltaAngle(GameState.VelocityHeading(bike), GameState.Heading(bike)), GameState.YawRate(bike), GameState.Steer(bike)));
        Add(string.Format(c, "game's bike (heading and pitch fields): {0}; at {1}", Turn(game, heading), V(gamePosition)));
        Add(string.Format(c, "drawn bike (rigidbody, what collides): {0}; {1:0} cm from the game's; turned {2:0} deg from the game's, up vectors {3:0} deg apart",
            Turn(drawn, heading), (drawnPosition - gamePosition).magnitude * 100f, Quaternion.Angle(game, drawn), Vector3.Angle(game * Vector3.up, drawn * Vector3.up)));
        Add(string.Format(c, "transform: {0}; Freestyler's pose: {1}", Turn(bike.transform.rotation, heading), Turn(pose, heading)));
        Add("Freestyler: " + (Config.Enabled ? PitchControl.DebugState + (_ownedFlight ? ", flew the last flight" : ", left the last flight to the game") : "off"));
        Add(string.Format(c, "ground normal ({0}): {1:0} deg off vertical smoothed, {2:0} raw; drawn up {3:0} deg off it, game's up {4:0} deg off it",
            source ?? "none", Vector3.Angle(normal, Vector3.up), Vector3.Angle(raw, Vector3.up), Vector3.Angle(drawn * Vector3.up, normal), Vector3.Angle(game * Vector3.up, normal)));
        Add("under the game's bike: " + Under(bike, gamePosition) + "; under the drawn bike: " + Under(bike, drawnPosition));
        Add(string.Format(c, "wheels: load front {0:0.00} rear {1:0.00}, height front {2:0.00} rear {3:0.00}",
            GameState.FrontLoad(bike), GameState.RearLoad(bike), bike.field_Private_Single_22, bike.field_Private_Single_23));

        var centre = drawnPosition + drawn * new Vector3(0f, 0.7f, 0f);
        if (_impact is { } impact && Time.fixedTime - impact.Time < 0.05f)
        {
            centre = impact.At;
            var local = Quaternion.Inverse(drawn) * (impact.At - drawnPosition);
            Add(string.Format(c, "impact: {0} at {1} in the drawn bike's axes (x right, y up, z ahead), speed {2}, force {3:0.0}", impact.Type, V(local), V(impact.Speed), impact.Force));
        }

        Add("near: " + Near(bike, centre, false));
        Add("trigger volumes: " + Near(bike, centre, true));
        if (file != null)
        {
            Add("the last 2.5 s: " + file);
        }

        return sb.ToString();
    }

    private static string Turn(Quaternion rotation, float heading)
    {
        AirSpin.Decompose(rotation, heading, out var h, out var p, out var r);
        return FormattableString.Invariant($"heading {h:0}, pitch {p:0}, roll {r:0}, up {Vector3.Angle(rotation * Vector3.up, Vector3.up):0} deg off vertical");
    }

    private static string V(Vector3 v) => FormattableString.Invariant($"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})");

    private static string Moved(bool game)
    {
        if (_count < 2)
        {
            return "-";
        }

        var a = History[(_next - 1 + HistorySteps) % HistorySteps];
        var b = History[(_next - 2 + HistorySteps) % HistorySteps];
        var dt = Mathf.Max(0.001f, a.T - b.T);
        var move = ((game ? a.GamePosition : a.DrawnPosition) - (game ? b.GamePosition : b.DrawnPosition)) / dt;
        return FormattableString.Invariant($"{new Vector2(move.x, move.z).magnitude:0.0} across, {move.y:0.0} up");
    }

    private static string Under(BikeLocomotion bike, Vector3 point)
    {
        if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var hit, 6f, bike.m_groundLayerMask))
        {
            return "nothing within 4 m";
        }

        return FormattableString.Invariant($"{Name(hit.collider)} {point.y - hit.point.y:0.00} m below, normal {Vector3.Angle(hit.normal, Vector3.up):0} deg off vertical");
    }

    private static string Near(BikeLocomotion bike, Vector3 point, bool triggers)
    {
        var root = bike.transform.root;
        var body = GameState.Body(bike);
        var found = new List<(float Distance, string Text)>();
        foreach (var collider in Physics.OverlapSphere(point, 1.5f, ~0, triggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore))
        {
            // The bike's collision body is a separate object, so it is skipped by its rigidbody. PostProcessing holds the lighting volumes.
            var layer = collider == null ? null : LayerMask.LayerToName(collider.gameObject.layer);
            if (collider == null || collider.isTrigger != triggers || collider.transform.root == root || collider.attachedRigidbody == body || layer is "Bike" or "PostProcessing")
            {
                continue;
            }

            var closest = collider.ClosestPoint(point);
            var away = point - closest;
            var normal = away.sqrMagnitude > 0.0001f ? FormattableString.Invariant($", normal {Vector3.Angle(away, Vector3.up):0} deg off vertical") : " (inside, or a mesh: no normal)";
            found.Add((away.magnitude, FormattableString.Invariant($"{Name(collider)} {away.magnitude:0.00} m{normal}")));
        }

        return found.Count == 0 ? "none within 1.5 m" : string.Join("; ", found.OrderBy(f => f.Distance).Take(4).Select(f => f.Text));
    }

    private static string Name(Collider collider)
    {
        var go = collider.gameObject;
        var parent = collider.transform.parent;
        return $"'{go.name}'{(parent != null ? " in '" + parent.name + "'" : "")} [tag {go.tag}, layer {LayerMask.LayerToName(go.layer)}, {collider.GetIl2CppType().Name}]";
    }

    // UserData\LMDFreestyler-crashes, newest row last. Null when there is no history or it can't be written.
    private static string SaveHistory(CrashReason reason)
    {
        if (_count == 0)
        {
            return null;
        }

        try
        {
            var dir = Path.Combine(MelonEnvironment.UserDataDirectory, "LMDFreestyler-crashes");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{DateTime.Now:HHmmss.fff}-{reason}.csv");
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("t,air,crashed,owned,gx,gy,gz,heading,pitch,vy,speed,dx,dy,dz,drawn_heading,drawn_pitch,drawn_roll,drawn_vs_game,drawn_off_cm,ground_tilt,drawn_up_vs_ground,front_load,rear_load,yaw_rate,steer,velocity_heading\n");
            var last = History[(_next - 1 + HistorySteps) % HistorySteps].T;
            for (var i = 0; i < _count; i++)
            {
                var r = History[(_next - _count + i + HistorySteps) % HistorySteps];
                var game = Quaternion.Euler(0f, r.Heading, 0f) * Quaternion.Euler(r.Pitch, 0f, 0f);
                AirSpin.Decompose(r.Drawn, r.Heading, out var h, out var p, out var roll);
                sb.AppendLine(string.Format(c, "{0:0.000},{1},{2},{3},{4:0.000},{5:0.000},{6:0.000},{7:0.0},{8:0.0},{9:0.00},{10:0.00},{11:0.000},{12:0.000},{13:0.000},{14:0.0},{15:0.0},{16:0.0},{17:0.0},{18:0.0},{19:0.0},{20:0.0},{21:0.00},{22:0.00},{23:0.0},{24:0.00},{25:0.0}",
                    r.T - last, r.Air ? 1 : 0, r.Crashed ? 1 : 0, r.Owned ? 1 : 0, r.GamePosition.x, r.GamePosition.y, r.GamePosition.z, r.Heading, r.Pitch, r.VerticalSpeed, r.Speed,
                    r.DrawnPosition.x, r.DrawnPosition.y, r.DrawnPosition.z, h, p, roll, Quaternion.Angle(game, r.Drawn), (r.DrawnPosition - r.GamePosition).magnitude * 100f,
                    Vector3.Angle(r.Ground, Vector3.up), Vector3.Angle(r.Drawn * Vector3.up, r.Ground), r.FrontLoad, r.RearLoad, r.YawRate, r.Steer, r.VelocityHeading));
            }

            File.WriteAllText(path, sb.ToString());
            return path;
        }
        catch (Exception e)
        {
            Mod.Log.Warning("crash details: " + e.Message);
            return null;
        }
    }
}
