// KLS Eyelashes 0.1.0: DevConsole 'lashes' command for live inspection and race/gender tuning.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Meitou.Game.DevTools;

namespace KlsEyelashes
{
    internal static class Commands
    {
        static readonly ConditionalWeakTable<DevConsole, object> Seen = new();
        static readonly object Registered = new();

        public static void ExecutePrefix(DevConsole __instance)
        {
            try
            {
                if (__instance == null || Seen.TryGetValue(__instance, out _)) return;
                Seen.AddOrUpdate(__instance, Registered);
                __instance.Register(new ConsoleCommand(
                    "lashes",
                    "status | on | off | male <on|off> | female <on|off> | shek <on|off> | scale <0.5..1.6>",
                    "KLS Eyelashes " + EyelashRuntime.Version + ": Natural hair-matched 3D eyelash add-on for Human & Shek heads.",
                    (args, con) =>
                    {
                        var r = Run(args);
                        if (r.Ok) con.Print(r.Text, DevConsole.Kind.Info);
                        else con.Error(r.Text);
                    }));
            }
            catch (Exception e)
            {
                Log.Error("lashes command register failed: " + e.Message);
            }
        }

        static bool TryParseBool(string s, out bool val)
        {
            if (s == "1" || s.Equals("on", StringComparison.OrdinalIgnoreCase) || s.Equals("true", StringComparison.OrdinalIgnoreCase))
            { val = true; return true; }
            if (s == "0" || s.Equals("off", StringComparison.OrdinalIgnoreCase) || s.Equals("false", StringComparison.OrdinalIgnoreCase))
            { val = false; return true; }
            val = false;
            return false;
        }

        public static (bool Ok, string Text) Run(IReadOnlyList<string> args)
        {
            try
            {
                if (args == null || args.Count == 0 || args[0].Equals("status", StringComparison.OrdinalIgnoreCase))
                    return (true, EyelashRuntime.BuildStatusJson());

                string sub = args[0].ToLowerInvariant();
                switch (sub)
                {
                    case "on":
                        EyelashRuntime.On = true;
                        return (true, "KLS Eyelashes ON (applies to newly loaded characters)");
                    case "off":
                        EyelashRuntime.On = false;
                        return (true, "KLS Eyelashes OFF (applies to newly loaded characters)");
                    case "male":
                        if (args.Count < 2 || !TryParseBool(args[1], out bool mOn)) return (false, "usage: lashes male <on|off>");
                        EyelashRuntime.HumanMaleOn = mOn;
                        return (true, "KLS Eyelashes human_male = " + EyelashRuntime.HumanMaleOn);
                    case "female":
                        if (args.Count < 2 || !TryParseBool(args[1], out bool fOn)) return (false, "usage: lashes female <on|off>");
                        EyelashRuntime.HumanFemaleOn = fOn;
                        return (true, "KLS Eyelashes human_female = " + EyelashRuntime.HumanFemaleOn);
                    case "shek":
                        if (args.Count < 2 || !TryParseBool(args[1], out bool sOn)) return (false, "usage: lashes shek <on|off>");
                        EyelashRuntime.ShekFemaleOn = sOn;
                        EyelashRuntime.ShekMaleOn = sOn;
                        return (true, "KLS Eyelashes shek = " + sOn);
                    case "scale":
                        if (args.Count < 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float sc))
                            return (false, "usage: lashes scale <0.5..1.6>");
                        EyelashRuntime.LengthScale = Math.Clamp(sc, 0.5f, 1.6f);
                        return (true, $"KLS Eyelashes length_scale = {EyelashRuntime.LengthScale:0.00}");
                    default:
                        return (false, "usage: lashes [status | on | off | male <on|off> | female <on|off> | shek <on|off> | scale <0.5..1.6>]");
                }
            }
            catch (Exception e)
            {
                return (false, "lashes command error: " + e.Message);
            }
        }
    }
}
