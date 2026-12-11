// TimeLight Bounce: in-game Settings > Mods UI registration.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Meitou.Modding;

namespace TimeLightBounce
{
    public sealed class BounceModSettings
    {
        [Setting("Enable TimeLight Bounce", Hint = "Master switch for 120 Hz soft-body breast, glute, and subtle male pec physics")]
        public bool On { get; set; } = true;

        [Setting("Physics preset", Hint = "Curated soft-body feel: subtle, realistic, lively (default), anime, or custom",
            Options = new[] { "subtle", "realistic", "lively", "anime", "custom" })]
        public string Preset { get; set; } = "lively";

        [Setting("Breast bounce gain", Hint = "Motion intensity for female breast physics and synced tops (0 = off, 1 = default)", Min = 0.0, Max = 3.0, Step = 0.05)]
        public float BoobGain { get; set; } = 1.0f;

        [Setting("Glute / ass bounce gain", Hint = "Motion intensity for organic female and male glutes plus synced pants, shorts, skirts, and coats", Min = 0.0, Max = 3.0, Step = 0.05)]
        public float AssGain { get; set; } = 1.0f;

        [Setting("Male chest pec gain", Hint = "Subtle muscular chest recoil on male organic characters (skipped while wearing a skinned backpack)", Min = 0.0, Max = 2.5, Step = 0.05)]
        public float PecGain { get; set; } = 1.0f;

        [Setting("Chest / bust size scale", Hint = "Visual volume multiplier for female bust and male chest pecs (1.0 = vanilla body sliders)", Min = 0.55, Max = 2.40, Step = 0.05)]
        public float BoobSize { get; set; } = 1.0f;

        [Setting("Glute / ass size scale", Hint = "Visual volume multiplier for female and male glutes (1.0 = vanilla body sliders)", Min = 0.55, Max = 2.40, Step = 0.05)]
        public float AssSize { get; set; } = 1.0f;

        [Setting("Gravity sag", Hint = "World-space downward gravity sag multiplier (0 = weightless, 1 = natural)", Min = 0.0, Max = 2.5, Step = 0.05)]
        public float GravityGain { get; set; } = 1.0f;

        [Setting("Spring stiffness (omega)", Hint = "Higher values snap back faster; lower values feel softer and heavier", Min = 10.0, Max = 40.0, Step = 0.5)]
        public float Stiffness { get; set; } = 19.0f;

        [Setting("Spring damping (zeta)", Hint = "Higher values settle sooner; lower values allow more secondary bounce", Min = 0.14, Max = 0.90, Step = 0.02)]
        public float Damping { get; set; } = 0.29f;

        [Setting("Armor stiffness damping", Hint = "Heavy plate and leather armor naturally reduce bounce compared to cloth or bare skin")]
        public bool ArmorDamping { get; set; } = true;

        [Setting("Ragdoll soft-body physics", Hint = "Keep soft-body physics active when characters are knocked out or ragdolling")]
        public bool RagdollPhysics { get; set; } = true;

        [Setting("Include Hivers (newly loaded meshes)", Hint = "Allow glute rigging on Hiver bodies (off by default; applies on mesh load)")]
        public bool IncludeHivers { get; set; } = false;

        [Setting("Male anatomy physics (opt-in)", Hint = "Enable soft-body physics for protruding front pelvis geometry on third-party anatomical male body mods (OFF by default)")]
        public bool MalePartPhysics { get; set; } = false;

        [Setting("Wet noodle mode (opt-in)", Hint = "Loose 2-link pendulum whip physics for third-party anatomical male body mods during running and turns (OFF by default)")]
        public bool WetNoodleMode { get; set; } = false;

        [Setting("Male anatomy physics gain", Hint = "Motion intensity multiplier for opt-in male anatomy physics (0 = off, 1 = default)", Min = 0.0, Max = 3.0, Step = 0.05)]
        public float MalePartGain { get; set; } = 1.0f;

        [Setting("Male anatomy size scale", Hint = "Optional scale multiplier for opt-in male anatomy meshes (1.0 = third-party mesh default)", Min = 0.60, Max = 2.20, Step = 0.05)]
        public float MalePartSize { get; set; } = 1.0f;
    }

    internal static class BounceOptions
    {
        private static BounceModSettings _settings;
        private static ModSettingsGroup _group;
        private static bool _syncing;

        public static void Start(ModContext context)
        {
            if (context == null) return;
            _settings = new BounceModSettings();
            SyncBack();

            try
            {
                _group = context.AddSettings(_settings);
                _group.Changed += s => OnSettingChanged(s.Key);
            }
            catch (Exception e)
            {
                Log.Error("AddSettings failed (console 'bounce' still works): " + e.Message);
            }
        }

        private static void OnSettingChanged(string key)
        {
            if (_syncing || _settings == null) return;

            switch (key)
            {
                case nameof(BounceModSettings.On):
                    BodyPhysicsRuntime.On = _settings.On;
                    break;
                case nameof(BounceModSettings.Preset):
                    if (!string.Equals(_settings.Preset, "custom", StringComparison.OrdinalIgnoreCase))
                    {
                        BodyPhysicsRuntime.ApplyPreset(_settings.Preset);
                        SyncBack();
                        BodyPhysicsRuntime.SaveConfig();
                        return;
                    }
                    BodyPhysicsRuntime.ActivePreset = "custom";
                    break;
                case nameof(BounceModSettings.BoobGain):
                    BodyPhysicsRuntime.BoobGain = Math.Clamp(_settings.BoobGain, 0f, 3.0f);
                    break;
                case nameof(BounceModSettings.AssGain):
                    BodyPhysicsRuntime.AssGain = Math.Clamp(_settings.AssGain, 0f, 3.0f);
                    break;
                case nameof(BounceModSettings.PecGain):
                    BodyPhysicsRuntime.PecGain = Math.Clamp(_settings.PecGain, 0f, 2.5f);
                    break;
                case nameof(BounceModSettings.BoobSize):
                    BodyPhysicsRuntime.BoobSize = Math.Clamp(_settings.BoobSize, 0.55f, 2.40f);
                    break;
                case nameof(BounceModSettings.AssSize):
                    BodyPhysicsRuntime.AssSize = Math.Clamp(_settings.AssSize, 0.55f, 2.40f);
                    break;
                case nameof(BounceModSettings.GravityGain):
                    BodyPhysicsRuntime.GravityGain = Math.Clamp(_settings.GravityGain, 0f, 2.5f);
                    break;
                case nameof(BounceModSettings.Stiffness):
                    float om = Math.Clamp(_settings.Stiffness, 10f, 40f);
                    BodyPhysicsRuntime.BoobTuning = BodyPhysicsRuntime.BoobTuning with { Omega = om };
                    BodyPhysicsRuntime.AssTuning = BodyPhysicsRuntime.AssTuning with { Omega = om * 1.1f };
                    BodyPhysicsRuntime.ActivePreset = "custom";
                    SyncBack();
                    break;
                case nameof(BounceModSettings.Damping):
                    float zt = Math.Clamp(_settings.Damping, 0.14f, 0.90f);
                    BodyPhysicsRuntime.BoobTuning = BodyPhysicsRuntime.BoobTuning with { Zeta = zt };
                    BodyPhysicsRuntime.AssTuning = BodyPhysicsRuntime.AssTuning with { Zeta = Math.Clamp(zt * 1.12f, 0.14f, 0.95f) };
                    BodyPhysicsRuntime.ActivePreset = "custom";
                    SyncBack();
                    break;
                case nameof(BounceModSettings.ArmorDamping):
                    BodyPhysicsRuntime.ArmorDampingOn = _settings.ArmorDamping;
                    break;
                case nameof(BounceModSettings.RagdollPhysics):
                    BodyPhysicsRuntime.RagdollPhysicsOn = _settings.RagdollPhysics;
                    break;
                case nameof(BounceModSettings.IncludeHivers):
                    BodyPhysicsRuntime.IncludeHivers = _settings.IncludeHivers;
                    break;
                case nameof(BounceModSettings.MalePartPhysics):
                    BodyPhysicsRuntime.MalePartPhysics = _settings.MalePartPhysics;
                    break;
                case nameof(BounceModSettings.WetNoodleMode):
                    BodyPhysicsRuntime.WetNoodleMode = _settings.WetNoodleMode;
                    break;
                case nameof(BounceModSettings.MalePartGain):
                    BodyPhysicsRuntime.MalePartGain = Math.Clamp(_settings.MalePartGain, 0f, 3.0f);
                    break;
                case nameof(BounceModSettings.MalePartSize):
                    BodyPhysicsRuntime.MalePartSize = Math.Clamp(_settings.MalePartSize, 0.60f, 2.20f);
                    break;
            }

            BodyPhysicsRuntime.SaveConfig();
        }

        public static void SyncBack()
        {
            if (_settings == null) return;
            _syncing = true;
            try
            {
                _settings.On = BodyPhysicsRuntime.On;
                _settings.Preset = BodyPhysicsRuntime.ActivePreset;
                _settings.BoobGain = BodyPhysicsRuntime.BoobGain;
                _settings.AssGain = BodyPhysicsRuntime.AssGain;
                _settings.PecGain = BodyPhysicsRuntime.PecGain;
                _settings.BoobSize = BodyPhysicsRuntime.BoobSize;
                _settings.AssSize = BodyPhysicsRuntime.AssSize;
                _settings.GravityGain = BodyPhysicsRuntime.GravityGain;
                _settings.Stiffness = BodyPhysicsRuntime.BoobTuning.Omega;
                _settings.Damping = BodyPhysicsRuntime.BoobTuning.Zeta;
                _settings.ArmorDamping = BodyPhysicsRuntime.ArmorDampingOn;
                _settings.RagdollPhysics = BodyPhysicsRuntime.RagdollPhysicsOn;
                _settings.IncludeHivers = BodyPhysicsRuntime.IncludeHivers;
                _settings.MalePartPhysics = BodyPhysicsRuntime.MalePartPhysics;
                _settings.WetNoodleMode = BodyPhysicsRuntime.WetNoodleMode;
                _settings.MalePartGain = BodyPhysicsRuntime.MalePartGain;
                _settings.MalePartSize = BodyPhysicsRuntime.MalePartSize;
            }
            finally
            {
                _syncing = false;
            }
        }
    }
}
