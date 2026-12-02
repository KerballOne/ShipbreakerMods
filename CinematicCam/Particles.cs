using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.VFX;

namespace CinematicCam
{
    // Diagnostic (kept until the "smoke puffs" in the drive plume shots are named): during a shot, every 2 s, every
    // particle effect playing within 400 m of the director's camera: Unity ParticleSystems (with live particles) and
    // VFX Graph effects (with live particles), by path, distance and count.
    internal static class Particles
    {
        static float sNext;

        internal static void Reset() { sNext = 0f; }

        internal static void Trace(float clock)
        {
            if (Time.unscaledTime < sNext) return;
            sNext = Time.unscaledTime + 2f;
            var at = Director.Position;
            var lines = new List<(float d, string s)>();
            foreach (var ps in Object.FindObjectsOfType<ParticleSystem>())
            {
                if (ps == null || !ps.isPlaying || ps.particleCount == 0) continue;
                float d = Vector3.Distance(at, ps.transform.position);
                if (d > 400f) continue;
                var main = ps.main;
                lines.Add((d, $"{d,5:0} m  ParticleSystem {Path(ps.transform)}: {ps.particleCount} live, {(main.simulationSpace == ParticleSystemSimulationSpace.World ? "world" : "local")} space"));
            }
            foreach (var vfx in Object.FindObjectsOfType<VisualEffect>())
            {
                if (vfx == null || !vfx.isActiveAndEnabled) continue;
                int n = vfx.aliveParticleCount;
                if (n == 0) continue;
                float d = Vector3.Distance(at, vfx.transform.position);
                if (d > 400f) continue;
                lines.Add((d, $"{d,5:0} m  VFX {Path(vfx.transform)}: {n} live, asset '{(vfx.visualEffectAsset != null ? vfx.visualEffectAsset.name : "?")}'"));
            }
            var sb = new StringBuilder($"[Director] particles at {clock:0.0} s of the shot: {lines.Count} effect(s) playing within 400 m of the camera");
            foreach (var l in lines.OrderBy(x => x.d).Take(25)) sb.Append("\n  ").Append(l.s);
            Plugin.Log.LogInfo(sb.ToString());
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    }
}
