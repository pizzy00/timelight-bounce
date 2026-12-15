// TimeLight Bounce: DevConsole commands ('bounce' and compatibility alias 'bodyphys').
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Meitou.Game.DevTools;

namespace TimeLightBounce
{
    internal static class Commands
    {
        static readonly ConditionalWeakTable<DevConsole, object> Seen = new();
        static readonly object Registered = new();

        const string Usage = "status | on | off | preset <subtle|realistic|lively|anime> | boob <gain> | ass <gain> | pec <gain> | boobsize <0.55..2.4> | asssize <0.55..2.4> | gravity <gain> | stiffness <val> | damping <val> | armor <on|off> | hivers <on|off> | ragdoll <on|off> | malepart <on|off> | wetnoodle <on|off> | malepartgain <0..3> | malepartsize <0.6..2.2> | save | inspect";
        static readonly string Desc = $"TimeLight Bounce {BodyPhysicsRuntime.Version}: Real-time 120 Hz soft-body breast physics (females), glute physics (females & males + synced cloth), subtle male pec physics, and opt-in male anatomy / wet noodle physics.";

        public static void ExecutePrefix(DevConsole __instance)
        {
            try
            {
                if (__instance == null || Seen.TryGetValue(__instance, out _)) return;
                Seen.AddOrUpdate(__instance, Registered);

                Action<IReadOnlyList<string>, DevConsole> handler = (args, con) =>
                {
                    var r = Run(args);
                    if (r.Ok) con.Print(r.Text, DevConsole.Kind.Info);
                    else con.Error(r.Text);
                };

                __instance.Register(new ConsoleCommand("bounce", Usage, Desc, handler));
                __instance.Register(new ConsoleCommand("bodyphys", Usage, "Alias for 'bounce'. " + Desc, handler));
            }
            catch (Exception e)
            {
                Log.Error("bounce command register failed: " + e.Message);
            }
        }

        static bool IsOn(string v) => v == "1" || v.Equals("on", StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase);

        public static (bool Ok, string Text) Run(IReadOnlyList<string> args)
        {
            try
            {
                if (args == null || args.Count == 0 || args[0].Equals("status", StringComparison.OrdinalIgnoreCase))
                    return (true, BodyPhysicsRuntime.StatusJson());

                string verb = args[0].ToLowerInvariant();
                (bool Ok, string Text) res;
                switch (verb)
                {
                    case "on":
                        BodyPhysicsRuntime.On = true;
                        res = (true, "bounce ON");
                        break;
                    case "off":
                        BodyPhysicsRuntime.On = false;
                        res = (true, "bounce OFF");
                        break;
                    case "preset":
                        if (args.Count < 2) return (false, "usage: bounce preset <subtle|realistic|lively|anime>");
                        BodyPhysicsRuntime.ApplyPreset(args[1]);
                        res = (true, "bounce preset=" + BodyPhysicsRuntime.ActivePreset + " " + BodyPhysicsRuntime.StatusJson());
                        break;
                    case "boob":
                    case "boobs":
                        if (args.Count < 2 || !TryFloat(args[1], out var bg)) return (false, "usage: bounce boob <0..3>");
                        BodyPhysicsRuntime.BoobGain = Math.Clamp(bg, 0f, 3.0f);
                        res = (true, "bounce boob_gain=" + BodyPhysicsRuntime.BoobGain.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "ass":
                    case "glute":
                    case "butt":
                        if (args.Count < 2 || !TryFloat(args[1], out var ag)) return (false, "usage: bounce ass <0..3>");
                        BodyPhysicsRuntime.AssGain = Math.Clamp(ag, 0f, 3.0f);
                        res = (true, "bounce ass_gain=" + BodyPhysicsRuntime.AssGain.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "pec":
                    case "pecs":
                        if (args.Count < 2 || !TryFloat(args[1], out var pg)) return (false, "usage: bounce pec <0..2.5>");
                        BodyPhysicsRuntime.PecGain = Math.Clamp(pg, 0f, 2.5f);
                        res = (true, "bounce pec_gain=" + BodyPhysicsRuntime.PecGain.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "boobsize":
                    case "chestsize":
                        if (args.Count < 2 || !TryFloat(args[1], out var bs)) return (false, "usage: bounce boobsize <0.55..2.4>");
                        BodyPhysicsRuntime.BoobSize = Math.Clamp(bs, 0.55f, 2.40f);
                        res = (true, "bounce boob_size=" + BodyPhysicsRuntime.BoobSize.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "asssize":
                    case "glutesize":
                        if (args.Count < 2 || !TryFloat(args[1], out var asz)) return (false, "usage: bounce asssize <0.55..2.4>");
                        BodyPhysicsRuntime.AssSize = Math.Clamp(asz, 0.55f, 2.40f);
                        res = (true, "bounce ass_size=" + BodyPhysicsRuntime.AssSize.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "gravity":
                        if (args.Count < 2 || !TryFloat(args[1], out var gg)) return (false, "usage: bounce gravity <0..2.5>");
                        BodyPhysicsRuntime.GravityGain = Math.Clamp(gg, 0f, 2.5f);
                        res = (true, "bounce gravity_gain=" + BodyPhysicsRuntime.GravityGain.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "stiffness":
                    case "omega":
                        if (args.Count < 2 || !TryFloat(args[1], out var om)) return (false, "usage: bounce stiffness <10..40>");
                        om = Math.Clamp(om, 10f, 40f);
                        BodyPhysicsRuntime.BoobTuning = BodyPhysicsRuntime.BoobTuning with { Omega = om };
                        BodyPhysicsRuntime.AssTuning = BodyPhysicsRuntime.AssTuning with { Omega = om * 1.1f };
                        BodyPhysicsRuntime.ActivePreset = "custom";
                        res = (true, "bounce omega=" + om.ToString("0.0", CultureInfo.InvariantCulture));
                        break;
                    case "damping":
                    case "zeta":
                        if (args.Count < 2 || !TryFloat(args[1], out var zt)) return (false, "usage: bounce damping <0.14..0.9>");
                        zt = Math.Clamp(zt, 0.14f, 0.90f);
                        BodyPhysicsRuntime.BoobTuning = BodyPhysicsRuntime.BoobTuning with { Zeta = zt };
                        BodyPhysicsRuntime.AssTuning = BodyPhysicsRuntime.AssTuning with { Zeta = Math.Clamp(zt * 1.12f, 0.14f, 0.95f) };
                        BodyPhysicsRuntime.ActivePreset = "custom";
                        res = (true, "bounce zeta=" + zt.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "armor":
                        if (args.Count > 1) BodyPhysicsRuntime.ArmorDampingOn = IsOn(args[1]);
                        res = (true, "bounce armor_damping=" + BodyPhysicsRuntime.ArmorDampingOn);
                        break;
                    case "hivers":
                        if (args.Count > 1) BodyPhysicsRuntime.IncludeHivers = IsOn(args[1]);
                        res = (true, "bounce include_hivers=" + BodyPhysicsRuntime.IncludeHivers + " (applies to newly loaded meshes)");
                        break;
                    case "ragdoll":
                        if (args.Count > 1) BodyPhysicsRuntime.RagdollPhysicsOn = IsOn(args[1]);
                        res = (true, "bounce ragdoll_physics=" + BodyPhysicsRuntime.RagdollPhysicsOn);
                        break;
                    case "malepart":
                    case "anatomy":
                        if (args.Count > 1) BodyPhysicsRuntime.MalePartPhysics = IsOn(args[1]);
                        res = (true, "bounce male_part_physics=" + BodyPhysicsRuntime.MalePartPhysics);
                        break;
                    case "wetnoodle":
                    case "noodle":
                        if (args.Count > 1) BodyPhysicsRuntime.WetNoodleMode = IsOn(args[1]);
                        res = (true, "bounce wet_noodle=" + BodyPhysicsRuntime.WetNoodleMode);
                        break;
                    case "malepartgain":
                        if (args.Count < 2 || !TryFloat(args[1], out var mpg)) return (false, "usage: bounce malepartgain <0..3>");
                        BodyPhysicsRuntime.MalePartGain = Math.Clamp(mpg, 0f, 3.0f);
                        res = (true, "bounce male_part_gain=" + BodyPhysicsRuntime.MalePartGain.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "malepartsize":
                        if (args.Count < 2 || !TryFloat(args[1], out var mps)) return (false, "usage: bounce malepartsize <0.6..2.2>");
                        BodyPhysicsRuntime.MalePartSize = Math.Clamp(mps, 0.60f, 2.20f);
                        res = (true, "bounce male_part_size=" + BodyPhysicsRuntime.MalePartSize.ToString("0.00", CultureInfo.InvariantCulture));
                        break;
                    case "save":
                        bool ok = BodyPhysicsRuntime.SaveConfig();
                        return ok ? (true, "saved bounce_config.json") : (false, "failed to save bounce_config.json");
                    case "inspect":
                        return (true, BodyPhysicsRuntime.InspectSampleJson());
                    default:
                        return (false, "unknown bounce verb: " + verb);
                }

                BounceOptions.SyncBack();
                return res;
            }
            catch (Exception e)
            {
                return (false, "bounce failed: " + e.Message);
            }
        }

        static bool TryFloat(string s, out float v)
            => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v);
    }
}
