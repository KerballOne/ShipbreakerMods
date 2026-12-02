using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // The rig: a camera move written entirely in the trailer script, so a new move needs no new code. The camera sits
    // on a sphere around the ship, and every number of it is a curve over the shot's time (final-video seconds), eased
    // through its points (a smooth curve, flat at the first and last point, held after the last):
    //
    //   type rig
    //   follow position          ship: rides with the ship, turning with it; position: rides with the ship but keeps
    //                            the axes it had when the shot started (the ship turns in the frame); world: stays
    //                            where it started (a tripod on the sphere's center)
    //   around 0 132 | 22 20     degrees around the ship's up: 0 the nose, 90 starboard, 180 the stern, -90 port
    //   height 0 -15 | 22 10     degrees above the ship's level (- below)
    //   distance 0 160 | 22 130  meters from the ship's center
    //   aim 0 0 0 0 | 10 0 0 20  seconds, then the point looked at, from the ship's center (x right, y up, z nose)
    //   fov 0 45 | 22 40         the lens, degrees
    //   roll 0 0 | 10 8          the camera's tilt (dutch angle), degrees
    //   momentum 0.35            the camera keeps its speed a while when the ship's changes (lag = acceleration / it²)
    //   at 0 0 0 -38 | 20 0 0 25  instead of the sphere: the camera at points in the ship's frame (seconds x y z; or x y z)
    //   heading 0 0 | 20 360     instead of aim: the way it looks, degrees around its up (camup nose: 0 = the ship's right,
    //                            90 = its up; else 0 = the nose, 90 = starboard)
    //   pitch 0 25 | 3 0         and how far up it looks from level (- down)
    //   camup nose               the camera's up is the nose (inside the ship: level to the decks); default the ship's up
    //
    // Any value can also be a formula: "= ..." (see Expr.cs: t, speed, accel, length, sin, smooth, ramp ...), and at /
    // aim as "= x; y; z". One number instead of a curve is a constant. The axes are the ship's as found when the shot is called (the nose
    // is the way it points then). shake and snap work on top, as in any shot.
    internal static class Rig
    {
        enum Follow { Ship, Position, World }

        sealed class Curve
        {
            readonly float[] mT, mV;
            readonly Expr? mExpr;               // a formula instead of points ("= ...")
            internal Curve(float[] t, float[] v) { mT = t; mV = v; }
            internal Curve(Expr e) { mExpr = e; mT = new[] { 0f }; mV = new[] { 0f }; }
            internal float Eval(float time)
            {
                if (mExpr != null) return mExpr.Eval();
                return Points(time);
            }
            float Points(float time)
            {
                int n = mT.Length;
                if (n == 1 || time <= mT[0]) return mV[0];
                if (time >= mT[n - 1]) return mV[n - 1];
                int i = 0;
                while (i < n - 2 && time > mT[i + 1]) i++;
                float h = mT[i + 1] - mT[i];
                if (h <= 1e-5f) return mV[i + 1];
                float s = (time - mT[i]) / h;
                // tangents: from the neighbors (Catmull-Rom), flat at the ends so the move eases in and out
                float m0 = i == 0 ? 0f : (mV[i + 1] - mV[i - 1]) / (mT[i + 1] - mT[i - 1]);
                float m1 = i + 1 == n - 1 ? 0f : (mV[i + 2] - mV[i]) / (mT[i + 2] - mT[i]);
                float s2 = s * s, s3 = s2 * s;
                return (2 * s3 - 3 * s2 + 1) * mV[i] + (s3 - 2 * s2 + s) * h * m0 + (-2 * s3 + 3 * s2) * mV[i + 1] + (s3 - s2) * h * m1;
            }
            internal float End => mT[mT.Length - 1];
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static Follow sFollow = Follow.Position;
        static Curve sAround = Const(90f), sHeight = Const(10f), sDistance = Const(150f), sFov = Const(45f), sRoll = Const(0f);
        static Curve sAimX = Const(0f), sAimY = Const(0f), sAimZ = Const(0f);
        static Curve[]? sAt;                      // at: the camera at a point in the ship's frame (instead of the sphere)
        static Curve? sHeading, sPitch;           // heading/pitch: the way it looks, as angles (instead of aim)
        static bool sUpNose;                      // camup nose: the camera's up is the nose (inside, level to the decks)
        static float? sMomentum;

        // the ship's frame: in its own axes (found at the call), and in the world (taken when the shot starts)
        static Transform? sShip;
        static Vector3 sCenterL, sFwdL, sUpL;
        static Vector3 sCenterW, sFwdW, sUpW;
        static Vector3 sLag, sLagVel, sLastVel;
        static bool sHaveVel, sHaveAccelVel;
        static Vector3 sAccelLastVel;
        static float sAccel;

        static Curve Const(float v) => new Curve(new[] { 0f }, new[] { v });

        internal static bool IsRigWord(string w) =>
            w == "follow" || w == "around" || w == "height" || w == "distance" || w == "aim" || w == "fov" || w == "roll" ||
            w == "at" || w == "heading" || w == "pitch";

        // A script line's curve: "0 132 | 22 20" (seconds and a value per point), or a single constant.
        static Curve Parse(string s)
        {
            if (s.TrimStart().StartsWith("=")) return new Curve(Expr.Parse(s.TrimStart().Substring(1)));
            return ParsePoints(s);
        }
        static Curve ParsePoints(string s)
        {
            var points = s.Split('|').Select(p => p.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length > 0).ToList();
            if (points.Count == 1 && points[0].Length == 1) return Const(float.Parse(points[0][0], Inv));
            var t = points.Select(p => float.Parse(p[0], Inv)).ToArray();
            var v = points.Select(p => float.Parse(p[1], Inv)).ToArray();
            for (int i = 1; i < t.Length; i++) if (t[i] < t[i - 1]) throw new FormatException("the points' seconds must go up");
            return new Curve(t, v);
        }

        // A point's curves: "x y z" (a constant), or "t x y z | t x y z ..."
        static Curve[] ParseVec(string s)
        {
            if (s.TrimStart().StartsWith("="))
            {
                var parts = s.TrimStart().Substring(1).Split(';');
                if (parts.Length != 3) throw new FormatException("a formula point is: = x; y; z");
                return new[] { new Curve(Expr.Parse(parts[0])), new Curve(Expr.Parse(parts[1])), new Curve(Expr.Parse(parts[2])) };
            }
            return ParseVecPoints(s);
        }
        static Curve[] ParseVecPoints(string s)
        {
            var points = s.Split('|').Select(p => p.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length > 0).ToList();
            if (points.Count == 1 && points[0].Length == 3)
                return new[] { Const(float.Parse(points[0][0], Inv)), Const(float.Parse(points[0][1], Inv)), Const(float.Parse(points[0][2], Inv)) };
            if (points.Any(p => p.Length != 4)) throw new FormatException("each point is: seconds x y z");
            var t = points.Select(p => float.Parse(p[0], Inv)).ToArray();
            for (int i = 1; i < t.Length; i++) if (t[i] < t[i - 1]) throw new FormatException("the points' seconds must go up");
            return new[] { new Curve(t, points.Select(p => float.Parse(p[1], Inv)).ToArray()),
                           new Curve(t, points.Select(p => float.Parse(p[2], Inv)).ToArray()),
                           new Curve(t, points.Select(p => float.Parse(p[3], Inv)).ToArray()) };
        }

        static void ParseAim(string s) { var c = ParseVec(s); sAimX = c[0]; sAimY = c[1]; sAimZ = c[2]; }

        // A rig shot called: its lines read, the ship's frame taken into the ship's own axes. False if a line is wrong.
        internal static bool Setup(List<(string word, string rest)> lines, float? momentum, bool upNose, Transform ship, Vector3 center, Vector3 fwd, Vector3 up, out string error)
        {
            error = "";
            sFollow = Follow.Position;
            sAround = Const(90f); sHeight = Const(10f); sDistance = Const(150f); sFov = Const(45f); sRoll = Const(0f);
            sAimX = Const(0f); sAimY = Const(0f); sAimZ = Const(0f);
            sAt = null; sHeading = null; sPitch = null; sUpNose = upNose;
            sMomentum = momentum;
            foreach (var (word, rest) in lines)
            {
                try
                {
                    switch (word)
                    {
                        case "follow": sFollow = (Follow)Enum.Parse(typeof(Follow), rest, true); break;
                        case "around": sAround = Parse(rest); break;
                        case "height": sHeight = Parse(rest); break;
                        case "distance": sDistance = Parse(rest); break;
                        case "fov": sFov = Parse(rest); break;
                        case "roll": sRoll = Parse(rest); break;
                        case "aim": ParseAim(rest); break;
                        case "at": sAt = ParseVec(rest); break;
                        case "heading": sHeading = Parse(rest); break;
                        case "pitch": sPitch = Parse(rest); break;
                    }
                }
                catch (Exception e) { error = $"'{word} {rest}': {e.Message}"; return false; }
            }
            sShip = ship; Expr.Length = Survey.ShipLength;
            sCenterL = ship.InverseTransformPoint(center);
            sFwdL = ship.InverseTransformDirection(fwd);
            sUpL = ship.InverseTransformDirection(up);
            TakeWorldFrame();
            return true;
        }

        static void TakeWorldFrame()
        {
            if (sShip == null) return;
            sCenterW = sShip.TransformPoint(sCenterL);
            sFwdW = sShip.TransformDirection(sFwdL).normalized;
            sUpW = sShip.TransformDirection(sUpL).normalized;
        }

        // The shot starts (Y, or armed and the ship moved): the world frame taken from where the ship is now.
        internal static void Begin()
        {
            TakeWorldFrame();
            sLag = sLagVel = sLastVel = Vector3.zero; sHaveVel = false; sHaveAccelVel = false; sAccel = 0f;
            Plugin.Log.LogInfo($"[Director] rig: following by {sFollow.ToString().ToLowerInvariant()}{(sMomentum.HasValue ? $", momentum {sMomentum.Value}" : "")}; " +
                               $"the move runs {new[] { sAround.End, sHeight.End, sDistance.End, sFov.End, sRoll.End, sAimX.End }.Max():0.#} s.");
        }

        internal static float End => new[] { sAround.End, sHeight.End, sDistance.End, sFov.End, sRoll.End, sAimX.End }.Max();

        // Where the camera is at this time of the shot. dt 0 = a look only (no momentum step).
        internal static void Pose(float time, float dt, out Vector3 position, out Quaternion rotation, out float fov)
        {
            // what a formula can read: the shot's time and the ship's speed and acceleration
            {
                var b0 = sShip != null ? sShip.GetComponent<Rigidbody>() : null;
                var v0 = b0 != null ? b0.velocity : Vector3.zero;
                if (dt > 1e-5f && sHaveAccelVel) sAccel = Mathf.Lerp(sAccel, (v0 - sAccelLastVel).magnitude / dt, 1f - Mathf.Exp(-dt / 0.3f));
                if (dt > 1e-5f) { sAccelLastVel = v0; sHaveAccelVel = true; }
                Expr.T = time; Expr.Speed = v0.magnitude; Expr.Accel = sAccel;
            }
            Vector3 center, fwd, up;
            if (sShip == null) { center = sCenterW; fwd = sFwdW; up = sUpW; }
            else switch (sFollow)
            {
                case Follow.Ship: center = sShip.TransformPoint(sCenterL); fwd = sShip.TransformDirection(sFwdL).normalized; up = sShip.TransformDirection(sUpL).normalized; break;
                case Follow.Position: center = sShip.TransformPoint(sCenterL); fwd = sFwdW; up = sUpW; break;
                default: center = sCenterW; fwd = sFwdW; up = sUpW; break;
            }
            var right = Vector3.Cross(up, fwd).normalized;
            float around = sAround.Eval(time), height = Mathf.Clamp(sHeight.Eval(time), -89f, 89f) * Mathf.Deg2Rad;
            var flat = Quaternion.AngleAxis(around, up) * fwd;
            var dir = flat * Mathf.Cos(height) + up * Mathf.Sin(height);
            position = sAt != null
                ? center + right * sAt[0].Eval(time) + up * sAt[1].Eval(time) + fwd * sAt[2].Eval(time)
                : center + dir * Mathf.Max(sDistance.Eval(time), 0.5f);
            var aim = center + right * sAimX.Eval(time) + up * sAimY.Eval(time) + fwd * sAimZ.Eval(time);
            var camUp = sUpNose ? fwd : up;

            // momentum: the camera keeps the speed the ship just gained or lost, on a spring back to its place
            if (sMomentum.HasValue && sFollow != Follow.World && sShip != null && dt > 1e-5f)
            {
                float w = Mathf.Max(sMomentum.Value, 0.01f);
                var body = sShip.GetComponent<Rigidbody>();
                if (body != null)
                {
                    var vel = body.velocity;
                    if (sHaveVel)
                    {
                        sLagVel -= vel - sLastVel;
                        sLagVel += (-2f * w * sLagVel - w * w * sLag) * dt;
                        sLag += sLagVel * dt;
                    }
                    sLastVel = vel; sHaveVel = true;
                }
            }
            position += sLag;
            aim += sLag * 0.3f;          // the aim leads a little toward where it drifts

            // heading/pitch: the way it looks as angles around its own up (with camup nose: heading 0 = the ship's
            // right, 90 = its up; else heading 0 = the nose, 90 = its right), pitch up toward that up
            Vector3 to;
            if (sHeading != null || sPitch != null)
            {
                float h = sHeading?.Eval(time) ?? 0f, p = Mathf.Clamp(sPitch?.Eval(time) ?? 0f, -89f, 89f) * Mathf.Deg2Rad;
                var level = Quaternion.AngleAxis(sUpNose ? -h : h, camUp) * (sUpNose ? right : fwd);
                to = level * Mathf.Cos(p) + camUp * Mathf.Sin(p);
            }
            else to = aim - position;
            rotation = (to.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(to, camUp) : Quaternion.identity) * Quaternion.Euler(0f, 0f, sRoll.Eval(time));
            fov = Mathf.Clamp(sFov.Eval(time), 5f, 120f);
        }
    }
}
