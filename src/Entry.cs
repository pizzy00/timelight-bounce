// TimeLight Bounce 1.0.0: standalone MeitouClient 0.24.x / 0.25.x / 0.26.x code mod entry point.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
//
// Off switch: create an empty file named 'off' inside the mod folder, toggle in Settings > Mods > TimeLight Bounce,
// or run console command 'bounce off'.
using System;
using System.IO;
using HarmonyLib;
using Meitou.Game.DevTools;
using Meitou.Game.Rendering.Characters;
using Meitou.Modding;

namespace TimeLightBounce
{
    public sealed class BounceEntry : IMod
    {
        public void Initialize(ModContext context)
        {
            Log.Bind(context?.Id);
            try
            {
                if (!string.IsNullOrEmpty(context?.Folder) && File.Exists(Path.Combine(context.Folder, "off")))
                {
                    Log.Info("TimeLight Bounce " + BodyPhysicsRuntime.Version + " is OFF ('off' file in mod folder): 0 patches");
                    return;
                }
            }
            catch { }

            var h = context?.Harmony;
            if (h == null)
            {
                Log.Error("ModContext.Harmony is null; cannot patch");
                return;
            }
            if (!string.IsNullOrEmpty(context.Id))
            {
                try { h.UnpatchAll(context.Id); } catch { }
            }

            BodyPhysicsRuntime.ConfigureFromModFolder(context.Folder);
            BounceOptions.Start(context);

            if (!BodyPhysicsRuntime.BindInternalAccessors())
            {
                Log.Error("Internal renderer bind failed: " + BodyPhysicsRuntime.LastError);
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

            Try("DevConsole.Execute (bounce command)", () =>
            {
                var m = AccessTools.Method(typeof(DevConsole), nameof(DevConsole.Execute), new[] { typeof(string) })
                    ?? throw new MissingMethodException("DevConsole.Execute(string)");
                h.Patch(m, new HarmonyMethod(typeof(Commands), nameof(Commands.ExecutePrefix)), null, null, null);
            });

            Try("CharacterContent.Build (enable native SwayPalette Bank 1)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterContent), nameof(CharacterContent.Build), new[] { typeof(Meitou.Data.Characters.CharacterAppearance) })
                    ?? throw new MissingMethodException("CharacterContent.Build(CharacterAppearance)");
                h.Patch(m, null, new HarmonyMethod(typeof(BodyPhysicsRuntime), nameof(BodyPhysicsRuntime.BuildAssetPostfix)), null, null);
            });

            Try("CharacterContent.PrepareMesh (auto-rig glutes, male pecs, long hair, and fallback female boobs)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterContent), "PrepareMesh")
                    ?? throw new MissingMethodException("CharacterContent.PrepareMesh");
                h.Patch(m, null, new HarmonyMethod(typeof(BodyPhysicsRuntime), nameof(BodyPhysicsRuntime.PrepareMeshPostfix)), null, null);
            });

            Try("CharacterRenderer.Sway (120 Hz soft-body spring solver)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterRenderer), "Sway")
                    ?? throw new MissingMethodException("CharacterRenderer.Sway");
                h.Patch(m, null, new HarmonyMethod(typeof(BodyPhysicsRuntime), nameof(BodyPhysicsRuntime.SwayPostfix)), null, null);
            });

            Try("CharacterRenderer.BeginPortraitPose (sync Bank 1 slots for portraits)", () =>
            {
                var m = AccessTools.Method(typeof(CharacterRenderer), "BeginPortraitPose")
                    ?? throw new MissingMethodException("CharacterRenderer.BeginPortraitPose");
                h.Patch(m, null, new HarmonyMethod(typeof(BodyPhysicsRuntime), nameof(BodyPhysicsRuntime.BeginPortraitPosePostfix)), null, null);
            });

            Log.Info($"TimeLight Bounce {BodyPhysicsRuntime.Version} ready: {ok} patches, {failed} failed; preset={BodyPhysicsRuntime.ActivePreset}; command: bounce");
        }
    }
}
