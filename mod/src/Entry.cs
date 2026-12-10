// KLS Eyelashes 0.1.0: Standalone MeitouClient 0.26.x add-on entry point.
// Off switch: create an empty file named 'off' inside mods/KlsEyelashes/.
using System;
using System.IO;
using HarmonyLib;
using Meitou.Game.DevTools;
using Meitou.Game.Rendering.Characters;
using Meitou.Modding;

namespace KlsEyelashes
{
    public sealed class EyelashesEntry : IMod
    {
        public void Initialize(ModContext context)
        {
            Log.Bind(context?.Id);
            try
            {
                if (!string.IsNullOrEmpty(context?.Folder) && File.Exists(Path.Combine(context.Folder, "off")))
                {
                    Log.Info("KLS Eyelashes " + EyelashRuntime.Version + " is OFF ('off' file in mod folder): 0 patches");
                    return;
                }
            }
            catch { }

            var h = context?.Harmony;
            if (h == null) { Log.Error("ModContext.Harmony is null; cannot patch"); return; }
            if (!string.IsNullOrEmpty(context.Id))
            {
                try { h.UnpatchAll(context.Id); } catch { }
            }

            EyelashRuntime.ConfigureFromModFolder(context.Folder);

            if (!EyelashRuntime.BindInternalAccessors())
            {
                Log.Error("Internal renderer bind failed: " + EyelashRuntime.LastError);
                return;
            }

            int ok = 0, failed = 0;
            void Try(string what, Action patch)
            {
                try { patch(); ok++; }
                catch (Exception e)
                {
                    failed++;
                    Log.Error("patch " + what + " failed: " + e.GetType().Name + ": " + e.Message);
                }
            }

            Try("DevConsole.Execute (lashes command)", () =>
            {
                var m = AccessTools.Method(typeof(DevConsole), nameof(DevConsole.Execute), new[] { typeof(string) })
                    ?? throw new MissingMethodException("DevConsole.Execute(string)");
                h.Patch(m, new HarmonyMethod(typeof(Commands), nameof(Commands.ExecutePrefix)), null, null, null);
            });

            Try("CharacterContent.PrepareMesh (Priority.Last eyelid margin extraction after KlsLivingEyes)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterContent), "PrepareMesh")
                    ?? throw new MissingMethodException("CharacterContent.PrepareMesh");
                var post = new HarmonyMethod(typeof(EyelashRuntime), nameof(EyelashRuntime.PrepareMeshPostfix))
                {
                    priority = Priority.Last
                };
                h.Patch(m, null, post, null, null);
            });

            Try("CharacterContent.AddMorph (Priority.Last attach natural hair-matched 3D eyelashes)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterContent), "AddMorph")
                    ?? throw new MissingMethodException("CharacterContent.AddMorph");
                var post = new HarmonyMethod(typeof(EyelashRuntime), nameof(EyelashRuntime.AddMorphPostfix))
                {
                    priority = Priority.Last
                };
                h.Patch(m, null, post, null, null);
            });

            Log.Info($"KLS Eyelashes {EyelashRuntime.Version} ready: {ok} patches, {failed} failed; command: lashes");
        }
    }
}
