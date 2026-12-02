using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CinematicCam
{
    // A rig value written as a formula ("= 150 + speed * 0.5"), read once when the shot is called and worked out every
    // frame. Numbers, + - * / ^, parentheses, and:
    //   t       seconds into the shot (final-video seconds)
    //   speed   the ship's speed, m/s            accel   its acceleration, m/s² (smoothed)
    //   length  the ship's length, m             pi
    //   sin cos tan (degrees)  abs sqrt pow(a,b) min max  clamp(x,a,b)  lerp(a,b,u)  smooth(u) (0..1 eased, clamped)
    //   step(edge,x) (0 before, 1 after)  ramp(t0,t1) (0 before t0, eased to 1 by t1)  if(c,a,b) (c > 0 ? a : b)
    internal sealed class Expr
    {
        // what a formula can read, set by the rig each frame
        internal static float T, Speed, Accel, Length = 60f;

        readonly Func<float> mRun;
        Expr(Func<float> run) { mRun = run; }
        internal float Eval() => mRun();

        internal static Expr Parse(string text)
        {
            var p = new Parser(text);
            var f = p.Sum();
            p.SkipSpace();
            if (!p.AtEnd) throw new FormatException($"unexpected '{p.Rest}' in the formula");
            return new Expr(f);
        }

        sealed class Parser
        {
            readonly string s; int i;
            static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
            internal Parser(string text) { s = text; }
            internal bool AtEnd => i >= s.Length;
            internal string Rest => s.Substring(i);
            internal void SkipSpace() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
            bool Eat(char c) { SkipSpace(); if (i < s.Length && s[i] == c) { i++; return true; } return false; }

            internal Func<float> Sum()
            {
                var a = Product();
                while (true)
                {
                    if (Eat('+')) { var l = a; var r = Product(); a = () => l() + r(); }
                    else if (Eat('-')) { var l = a; var r = Product(); a = () => l() - r(); }
                    else return a;
                }
            }

            Func<float> Product()
            {
                var a = Power();
                while (true)
                {
                    if (Eat('*')) { var l = a; var r = Power(); a = () => l() * r(); }
                    else if (Eat('/')) { var l = a; var r = Power(); a = () => { float d = r(); return Mathf.Abs(d) < 1e-9f ? 0f : l() / d; }; }
                    else return a;
                }
            }

            Func<float> Power()
            {
                var a = Unary();
                if (Eat('^')) { var b = Power(); var l = a; return () => Mathf.Pow(l(), b()); }
                return a;
            }

            Func<float> Unary()
            {
                if (Eat('-')) { var a = Unary(); return () => -a(); }
                if (Eat('+')) return Unary();
                return Primary();
            }

            Func<float> Primary()
            {
                SkipSpace();
                if (Eat('(')) { var a = Sum(); if (!Eat(')')) throw new FormatException("a ')' is missing"); return a; }
                if (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.'))
                {
                    int st = i;
                    while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' ||
                           ((s[i] == '-' || s[i] == '+') && (s[i - 1] == 'e' || s[i - 1] == 'E')))) i++;
                    float v = float.Parse(s.Substring(st, i - st), Inv);
                    return () => v;
                }
                if (i < s.Length && char.IsLetter(s[i]))
                {
                    int st = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    string name = s.Substring(st, i - st).ToLowerInvariant();
                    if (Eat('('))
                    {
                        var args = new List<Func<float>>();
                        if (!Eat(')'))
                        {
                            do args.Add(Sum()); while (Eat(','));
                            if (!Eat(')')) throw new FormatException($"a ')' is missing after {name}(");
                        }
                        return Call(name, args);
                    }
                    switch (name)
                    {
                        case "t": return () => T;
                        case "speed": return () => Speed;
                        case "accel": return () => Accel;
                        case "length": return () => Length;
                        case "pi": return () => Mathf.PI;
                        default: throw new FormatException($"'{name}' is not a value a formula can read");
                    }
                }
                throw new FormatException($"unexpected '{Rest}' in the formula");
            }

            static Func<float> Call(string name, List<Func<float>> a)
            {
                void Need(int n) { if (a.Count != n) throw new FormatException($"{name}() takes {n} value(s)"); }
                switch (name)
                {
                    case "sin": Need(1); return () => Mathf.Sin(a[0]() * Mathf.Deg2Rad);
                    case "cos": Need(1); return () => Mathf.Cos(a[0]() * Mathf.Deg2Rad);
                    case "tan": Need(1); return () => Mathf.Tan(a[0]() * Mathf.Deg2Rad);
                    case "abs": Need(1); return () => Mathf.Abs(a[0]());
                    case "sqrt": Need(1); return () => Mathf.Sqrt(Mathf.Max(0f, a[0]()));
                    case "pow": Need(2); return () => Mathf.Pow(a[0](), a[1]());
                    case "min": Need(2); return () => Mathf.Min(a[0](), a[1]());
                    case "max": Need(2); return () => Mathf.Max(a[0](), a[1]());
                    case "clamp": Need(3); return () => Mathf.Clamp(a[0](), a[1](), a[2]());
                    case "lerp": Need(3); return () => Mathf.LerpUnclamped(a[0](), a[1](), a[2]());
                    case "smooth": Need(1); return () => { float u = Mathf.Clamp01(a[0]()); return u * u * (3f - 2f * u); };
                    case "step": Need(2); return () => a[1]() < a[0]() ? 0f : 1f;
                    case "ramp": Need(2); return () => { float t0 = a[0](), t1 = a[1](); float u = Mathf.Clamp01((T - t0) / Mathf.Max(t1 - t0, 1e-4f)); return u * u * (3f - 2f * u); };
                    case "if": Need(3); return () => a[0]() > 0f ? a[1]() : a[2]();
                    default: throw new FormatException($"'{name}()' is not a formula function");
                }
            }
        }
    }
}
