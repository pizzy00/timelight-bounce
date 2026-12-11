// TimeLight Bounce 1.0.3: Harmony runtime for MeitouClient 0.24.x / 0.25.x / 0.26.x / 0.27.x.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
//
// - Enables Meitou's native SwayPalette (2 * BoneCount matrices, up to 252) on humanoid CharacterAssets via
//   CharacterContent.Build postfix, immune to JIT inlining of PaletteCount.
// - Full LEAF compatibility: tracks extended SkeletonRig bone counts during CharacterContent.Build so non-LEAF
//   body/clothing meshes never alias the 30-bone cache onto LEAF cloth/hair/cape bones (30..BoneCount-1),
//   skips all LEAF-generated rig meshes, yields glutes when LEAF_glute_L is present, and yields female breast
//   spring while LEAF's Chest controller is enabled to prevent double-bounce feedback.
// - Maps every virtual glute and male pec bone strictly modulo BoneCount (bc + parentBone)
//   so any engine Bank 0 -> Bank 1 copy (Freeze, PosePortrait, KO/ragdoll, robots) produces the exact
//   vanilla rest pose with zero stretched vertices.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using Meitou.Data.Characters;
using Meitou.Game.Rendering.Characters;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Objects;

namespace TimeLightBounce
{
    internal sealed class RigBoneMap
    {
        public int BoneCount;
        public int Pelvis = -1;
        public int LThigh = -1;
        public int RThigh = -1;
        public int Spine = -1;
        public int Spine1 = -1;
        public int Spine2 = -1;
        public int LBoob = -1;
        public int RBoob = -1;
        public bool HasLeafGlutes;
        public bool HasBoobs => LBoob >= 0 && RBoob >= 0 && LBoob < BoneCount && RBoob < BoneCount;
        public bool HasMalePecBones => !HasBoobs && Spine1 >= 0 && Spine2 >= 0 && BoneCount <= BodyPhysicsMath.MaxSupportedRigBones;
        public bool HasGluteBones => !HasLeafGlutes && Pelvis >= 0 && LThigh >= 0 && RThigh >= 0 && BoneCount <= BodyPhysicsMath.MaxSupportedRigBones;
    }

    /// <summary>
    /// Zero-dependency runtime bridge to detect LEAF (pza.leaf) if installed alongside TimeLight Bounce.
    /// Reads LEAF's live toggles and RigFilesDir via cached delegates so both mods coexist cleanly.
    /// </summary>
    internal static class LeafCompat
    {
        static int _probeState; // 0 = not probed, 1 = probed (not found), 2 = found
        static Func<bool> _getLeafOn;
        static Func<bool> _getChestOn;
        static Func<bool> _getGluteOn;
        static FieldInfo _fRigFilesDir;
        static string _rigFilesDirNorm = "";
        static bool _loggedChestYield;

        public static bool Detected => _probeState == 2;

        static Func<TVal> MakeStaticFieldGetter<TVal>(FieldInfo fi)
        {
            var dm = new DynamicMethod("sget_" + fi.Name, typeof(TVal), Type.EmptyTypes, typeof(LeafCompat), true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldsfld, fi);
            il.Emit(OpCodes.Ret);
            return (Func<TVal>)dm.CreateDelegate(typeof(Func<TVal>));
        }

        public static void Probe()
        {
            if (_probeState == 2) return;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var leafType = asms[i].GetType("PZA.LEAF.Meitou.Cloth.Leaf", throwOnError: false);
                    if (leafType == null) continue;

                    // Leaf.On is a public static volatile bool field in LEAF 0.6.4 (also support property for future versions)
                    var fLeafOn = AccessTools.Field(leafType, "On");
                    if (fLeafOn != null && fLeafOn.FieldType == typeof(bool))
                    {
                        _getLeafOn = MakeStaticFieldGetter<bool>(fLeafOn);
                    }
                    else
                    {
                        var pLeafOn = AccessTools.Property(leafType, "On");
                        if (pLeafOn?.GetGetMethod() != null)
                            _getLeafOn = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), pLeafOn.GetGetMethod());
                    }

                    var chestType = asms[i].GetType("PZA.LEAF.Meitou.Cloth.ChestConfig", throwOnError: false);
                    var pChestOn = chestType != null ? AccessTools.Property(chestType, "On") : null;
                    if (pChestOn?.GetGetMethod() != null)
                        _getChestOn = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), pChestOn.GetGetMethod());

                    var gluteType = asms[i].GetType("PZA.LEAF.Meitou.Cloth.GluteConfig", throwOnError: false);
                    var pGluteOn = gluteType != null ? AccessTools.Property(gluteType, "On") : null;
                    if (pGluteOn?.GetGetMethod() != null)
                        _getGluteOn = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), pGluteOn.GetGetMethod());

                    _fRigFilesDir = AccessTools.Field(leafType, "RigFilesDir");
                    RefreshRigFilesDir();
                    _probeState = 2;
                    Log.Info("LEAF detected: enabling extended-rig Bank 1 isolation and controller handoff");
                    return;
                }
                _probeState = 1;
            }
            catch (Exception e)
            {
                _probeState = 1;
                Log.Error("LeafCompat.Probe: " + e.Message);
            }
        }

        public static void RefreshRigFilesDir()
        {
            if (_fRigFilesDir == null) return;
            try
            {
                string dir = _fRigFilesDir.GetValue(null) as string;
                if (!string.IsNullOrEmpty(dir))
                {
                    string norm = dir.Replace('\\', '/').TrimEnd('/') + "/";
                    _rigFilesDirNorm = norm;
                }
            }
            catch { }
        }

        public static bool IsInLeafRigDir(string path)
        {
            if (_probeState != 2 || string.IsNullOrEmpty(path)) return false;
            if (string.IsNullOrEmpty(_rigFilesDirNorm)) RefreshRigFilesDir();
            if (string.IsNullOrEmpty(_rigFilesDirNorm)) return false;
            string p = path.Replace('\\', '/');
            return p.StartsWith(_rigFilesDirNorm, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsLeafOn()
        {
            if (_probeState != 2 || _getLeafOn == null) return false;
            try { return _getLeafOn(); } catch { return false; }
        }

        public static bool IsLeafChestActive()
        {
            if (!IsLeafOn() || _getChestOn == null) return false;
            try
            {
                bool active = _getChestOn();
                if (active && !_loggedChestYield)
                {
                    _loggedChestYield = true;
                    Log.Info("LEAF chest spring is active: yielding female breast spring to avoid double-bounce (disable LEAF Chest in Settings > Mods > LEAF to use TimeLight Bounce's breast solver)");
                }
                return active;
            }
            catch { return false; }
        }

        public static bool IsLeafGlutesActive()
        {
            if (!IsLeafOn() || _getGluteOn == null) return false;
            try { return _getGluteOn(); } catch { return false; }
        }
    }

    internal sealed class AssetPhysicsProfile
    {
        public bool IsRobot;
        public bool IsHiver;
        public bool HasFemaleBoobs;
        public bool HasOrganicGlutes;
        public float BoobMassScale = 1f;
        public float AssMassScale = 1f;
        public float ChestArmorFactor = 1f;
        public float LegArmorFactor = 1f;
        public bool WearingPants;
        public string RaceName = "";
    }

    internal sealed class CharPhysicsState
    {
        public SoftBodySpringState LBoob;
        public SoftBodySpringState RBoob;
        public SoftBodySpringState LGlute;
        public SoftBodySpringState RGlute;
        public SoftBodySpringState MalePartBase;
        public SoftBodySpringState MalePartTip;
        public double LastMotionSec = double.NaN;
        public long LastPosed = -1;
        public float PrevLThighY;
        public float PrevRThighY;
        public bool HasPrevThigh;
        public string LastRace = "";
        public float LastChestArmor = 1f;
        public float LastLegArmor = 1f;
        public float LastBoobMass = 1f;
        public float LastAssMass = 1f;
    }

    internal static unsafe class BodyPhysicsRuntime
    {
        public const string Version = "1.1.0";
        public static string ModFolder = "";

        // Per-build render-thread context for LEAF extended-rig isolation
        [ThreadStatic] static bool _tInBuild;
        [ThreadStatic] static int _tBuildRigBc;
        internal static bool MeshHasSwayParam;

        // Live runtime settings (tunable via Settings > Mods > TimeLight Bounce, 'bounce' console command, or bounce_config.json)
        public static bool On = true;
        public static string ActivePreset = "lively";
        public static SoftBodyTuning BoobTuning;
        public static SoftBodyTuning AssTuning;
        public static float BoobGain = 1.0f;
        public static float AssGain = 1.0f;
        public static float PecGain = 1.0f;
        public static bool MalePartPhysics = false; // Opt-in ONLY (OFF by default for stream safety)
        public static bool WetNoodleMode = false;   // Opt-in ONLY (OFF by default)
        public static float MalePartGain = 1.0f;
        public static float MalePartSize = 1.0f;
        public static float BoobSize = 1.0f;
        public static float AssSize = 1.0f;
        public static float GravityGain = 1.0f;
        public static bool ArmorDampingOn = true;
        public static bool IncludeHivers = false;
        public static bool RagdollPhysicsOn = true;
        public static float MinPixels = 28f;

        // Telemetry
        public static long BodiesRigged;
        public static long ClothRigged;
        public static long FallbackBoobsRigged;
        public static long GluteVerticesRigged;
        public static long MalePartMeshesRigged;
        public static long MalePartVertsRigged;
        public static long LeafExtRigsSeen;
        public static long LeafMeshSplits;
        public static long CharactersStepped;
        public static long PortraitsSynced;
        public static double UsAvg, UsMax;
        public static string LastError = "";

        static readonly ConditionalWeakTable<SkeletonRig, RigBoneMap> RigCache = new();
        static readonly ConditionalWeakTable<CharacterAsset, AssetPhysicsProfile> AssetProfiles = new();
        static readonly ConditionalWeakTable<object, CharPhysicsState> CharStates = new();
        static readonly List<WeakReference<CharPhysicsState>> RecentStates = new();
        static readonly object RecentLock = new();
        static readonly JsonSerializerOptions SaveJsonOptions = new() { WriteIndented = true };

        // Pre-compiled zero-allocation getters for private CharacterRenderer / CharState / Prepared fields
        static Func<CharacterRenderer, double> _gMotionSeconds;
        static Func<CharacterRenderer, Array> _gLive;
        static Func<CharacterRenderer, Matrix4x4[]> _gPortraitBones;
        static Func<CharacterRenderer, Transient> _gBones;
        static Func<Array, int, CharacterAsset> _gLiveAssetAt;
        static Func<object, CharacterAsset> _gStateAsset;
        static Func<object, Matrix4x4[]> _gStateBones;
        static Func<object, Matrix4x4> _gStateWorld;
        static Func<object, long> _gStatePosed;
        static Func<object, bool> _gStateOffScreen;
        static Func<object, object> _gStateRagdoll;
        static Func<object, object> _gPreparedMesh;
        static Func<object, PreparedPart[]> _gPreparedParts;
        static FieldInfo _fPartArmourMetal;
        static bool _bound;

        static BodyPhysicsRuntime()
        {
            ApplyPreset("lively");
        }

        public static void ApplyPreset(string name)
        {
            string norm = (name ?? "lively").Trim().ToLowerInvariant();
            if (norm != "subtle" && norm != "realistic" && norm != "lively" && norm != "anime")
                norm = "lively";
            ActivePreset = norm;
            BodyPhysicsMath.GetPreset(norm, out BoobTuning, out AssTuning);
        }

        public static void ConfigureFromModFolder(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder)) return;
                ModFolder = folder;
                string cfgPath = Path.Combine(folder, "bounce_config.json");
                if (!File.Exists(cfgPath))
                {
                    string legacyPath = Path.Combine(folder, "bodyphysics_config.json");
                    if (File.Exists(legacyPath)) cfgPath = legacyPath;
                    else return;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(cfgPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("on", out var onEl) && (onEl.ValueKind == JsonValueKind.True || onEl.ValueKind == JsonValueKind.False))
                    On = onEl.GetBoolean();
                if (r.TryGetProperty("preset", out var pr) && pr.ValueKind == JsonValueKind.String)
                {
                    string pName = (pr.GetString() ?? "lively").Trim().ToLowerInvariant();
                    if (pName == "custom")
                        ActivePreset = "custom";
                    else
                        ApplyPreset(pName);
                }
                if (r.TryGetProperty("boob_gain", out var bg) && bg.TryGetSingle(out var bgv))
                    BoobGain = Math.Clamp(bgv, 0f, 3.0f);
                if (r.TryGetProperty("ass_gain", out var ag) && ag.TryGetSingle(out var agv))
                    AssGain = Math.Clamp(agv, 0f, 3.0f);
                if (r.TryGetProperty("pec_gain", out var pg) && pg.TryGetSingle(out var pgv))
                    PecGain = Math.Clamp(pgv, 0f, 2.5f);
                if (r.TryGetProperty("male_part_physics", out var mpp) && (mpp.ValueKind == JsonValueKind.True || mpp.ValueKind == JsonValueKind.False))
                    MalePartPhysics = mpp.GetBoolean();
                if (r.TryGetProperty("wet_noodle", out var wnm) && (wnm.ValueKind == JsonValueKind.True || wnm.ValueKind == JsonValueKind.False))
                    WetNoodleMode = wnm.GetBoolean();
                if (r.TryGetProperty("male_part_gain", out var mpg) && mpg.TryGetSingle(out var mpgv))
                    MalePartGain = Math.Clamp(mpgv, 0f, 3.0f);
                if (r.TryGetProperty("male_part_size", out var mps) && mps.TryGetSingle(out var mpsv))
                    MalePartSize = Math.Clamp(mpsv, 0.60f, 2.20f);
                if (r.TryGetProperty("boob_size", out var bs) && bs.TryGetSingle(out var bsv))
                    BoobSize = Math.Clamp(bsv, 0.55f, 2.40f);
                if (r.TryGetProperty("ass_size", out var asz) && asz.TryGetSingle(out var aszv))
                    AssSize = Math.Clamp(aszv, 0.55f, 2.40f);
                if (r.TryGetProperty("gravity_gain", out var gg) && gg.TryGetSingle(out var ggv))
                    GravityGain = Math.Clamp(ggv, 0f, 2.5f);
                if (r.TryGetProperty("stiffness", out var omEl) && omEl.TryGetSingle(out var omv))
                {
                    float om = Math.Clamp(omv, 10f, 40f);
                    BoobTuning = BoobTuning with { Omega = om };
                    AssTuning = AssTuning with { Omega = om * 1.1f };
                }
                if (r.TryGetProperty("damping", out var ztEl) && ztEl.TryGetSingle(out var ztv))
                {
                    float zt = Math.Clamp(ztv, 0.14f, 0.90f);
                    BoobTuning = BoobTuning with { Zeta = zt };
                    AssTuning = AssTuning with { Zeta = Math.Clamp(zt * 1.12f, 0.14f, 0.95f) };
                }
                if (r.TryGetProperty("armor_damping", out var ad) && (ad.ValueKind == JsonValueKind.True || ad.ValueKind == JsonValueKind.False))
                    ArmorDampingOn = ad.GetBoolean();
                if (r.TryGetProperty("include_hivers", out var ih) && (ih.ValueKind == JsonValueKind.True || ih.ValueKind == JsonValueKind.False))
                    IncludeHivers = ih.GetBoolean();
                if (r.TryGetProperty("ragdoll_physics", out var rp) && (rp.ValueKind == JsonValueKind.True || rp.ValueKind == JsonValueKind.False))
                    RagdollPhysicsOn = rp.GetBoolean();
                if (r.TryGetProperty("min_pixels", out var mp) && mp.TryGetSingle(out var mpv))
                    MinPixels = Math.Clamp(mpv, 0f, 200f);

                Log.Info($"loaded {Path.GetFileName(cfgPath)} preset={ActivePreset} boob={BoobGain:0.00} ass={AssGain:0.00} pec={PecGain:0.00} armor={ArmorDampingOn}");
            }
            catch (Exception e)
            {
                Log.Error("ConfigureFromModFolder: " + e.Message);
            }
        }

        public static bool SaveConfig()
        {
            try
            {
                if (string.IsNullOrEmpty(ModFolder)) return false;
                string cfgPath = Path.Combine(ModFolder, "bounce_config.json");
                string json = ActivePreset == "custom"
                    ? JsonSerializer.Serialize(new
                    {
                        on = On,
                        preset = ActivePreset,
                        boob_gain = MathF.Round(BoobGain, 3),
                        ass_gain = MathF.Round(AssGain, 3),
                        pec_gain = MathF.Round(PecGain, 3),
                        male_part_physics = MalePartPhysics,
                        wet_noodle = WetNoodleMode,
                        male_part_gain = MathF.Round(MalePartGain, 3),
                        male_part_size = MathF.Round(MalePartSize, 3),
                        boob_size = MathF.Round(BoobSize, 3),
                        ass_size = MathF.Round(AssSize, 3),
                        gravity_gain = MathF.Round(GravityGain, 3),
                        stiffness = MathF.Round(BoobTuning.Omega, 2),
                        damping = MathF.Round(BoobTuning.Zeta, 3),
                        armor_damping = ArmorDampingOn,
                        include_hivers = IncludeHivers,
                        ragdoll_physics = RagdollPhysicsOn,
                    }, SaveJsonOptions)
                    : JsonSerializer.Serialize(new
                    {
                        on = On,
                        preset = ActivePreset,
                        boob_gain = MathF.Round(BoobGain, 3),
                        ass_gain = MathF.Round(AssGain, 3),
                        pec_gain = MathF.Round(PecGain, 3),
                        male_part_physics = MalePartPhysics,
                        wet_noodle = WetNoodleMode,
                        male_part_gain = MathF.Round(MalePartGain, 3),
                        male_part_size = MathF.Round(MalePartSize, 3),
                        boob_size = MathF.Round(BoobSize, 3),
                        ass_size = MathF.Round(AssSize, 3),
                        gravity_gain = MathF.Round(GravityGain, 3),
                        armor_damping = ArmorDampingOn,
                        include_hivers = IncludeHivers,
                        ragdoll_physics = RagdollPhysicsOn,
                    }, SaveJsonOptions);
                File.WriteAllText(cfgPath, json);
                return true;
            }
            catch (Exception e)
            {
                Log.Error("SaveConfig: " + e.Message);
                return false;
            }
        }

        public static bool BindInternalAccessors()
        {
            if (_bound) return true;
            try
            {
                var cr = typeof(CharacterRenderer);
                var fMotion = AccessTools.Field(cr, "_motionSeconds") ?? throw new MissingFieldException("CharacterRenderer._motionSeconds");
                var fLive = AccessTools.Field(cr, "_live") ?? throw new MissingFieldException("CharacterRenderer._live");
                var fPortBones = AccessTools.Field(cr, "_portraitBones") ?? throw new MissingFieldException("CharacterRenderer._portraitBones");
                var fBones = AccessTools.Field(cr, "_bones") ?? throw new MissingFieldException("CharacterRenderer._bones");

                _gMotionSeconds = MakeFieldGetter<CharacterRenderer, double>(fMotion);
                _gLive = MakeFieldGetter<CharacterRenderer, Array>(fLive);
                _gPortraitBones = MakeFieldGetter<CharacterRenderer, Matrix4x4[]>(fPortBones);
                _gBones = MakeFieldGetter<CharacterRenderer, Transient>(fBones);

                var liveType = fLive.FieldType.GetElementType() ?? throw new MissingMemberException("CharacterRenderer.Live");
                var fLiveAsset = AccessTools.Field(liveType, "Asset") ?? throw new MissingMemberException("Live.Asset");
                _gLiveAssetAt = MakeStructArrayFieldGetter<CharacterAsset>(liveType, fLiveAsset);

                var stateType = AccessTools.Inner(cr, "CharState") ?? throw new MissingMemberException("CharacterRenderer.CharState");
                _gStateAsset = MakeObjFieldGetter<CharacterAsset>(stateType, AccessTools.Field(stateType, "Asset") ?? throw new MissingFieldException("CharState.Asset"));
                _gStateBones = MakeObjFieldGetter<Matrix4x4[]>(stateType, AccessTools.Field(stateType, "Bones") ?? throw new MissingFieldException("CharState.Bones"));
                _gStateWorld = MakeObjFieldGetter<Matrix4x4>(stateType, AccessTools.Field(stateType, "World") ?? throw new MissingFieldException("CharState.World"));
                _gStatePosed = MakeObjFieldGetter<long>(stateType, AccessTools.Field(stateType, "Posed") ?? throw new MissingFieldException("CharState.Posed"));
                _gStateOffScreen = MakeObjFieldGetter<bool>(stateType, AccessTools.Field(stateType, "OffScreen") ?? throw new MissingFieldException("CharState.OffScreen"));
                _gStateRagdoll = MakeObjFieldGetter<object>(stateType, AccessTools.Field(stateType, "PosedRagdoll") ?? throw new MissingFieldException("CharState.PosedRagdoll"));

                var cc = typeof(CharacterContent);
                var prepType = AccessTools.Inner(cc, "Prepared") ?? throw new MissingMemberException("CharacterContent.Prepared");
                var prepMeshType = AccessTools.Inner(cc, "PreparedMesh") ?? throw new MissingMemberException("CharacterContent.PreparedMesh");
                var pMesh = AccessTools.Property(prepType, "Mesh") ?? throw new MissingMemberException("Prepared.Mesh");
                var pParts = AccessTools.Property(prepMeshType, "Parts") ?? throw new MissingMemberException("PreparedMesh.Parts");
                _gPreparedMesh = MakeObjPropGetter<object>(prepType, pMesh);
                _gPreparedParts = MakeObjPropGetter<PreparedPart[]>(prepMeshType, pParts);

                _fPartArmourMetal = AccessTools.Field(typeof(PartMaterial), "ArmourMetal");

                _bound = true;
                return true;
            }
            catch (Exception e)
            {
                LastError = e.GetType().Name + ": " + e.Message;
                Log.Error("BindInternalAccessors failed: " + LastError);
                return false;
            }
        }

        // Harmony Prefix + Finalizer on CharacterContent.Build(CharacterAppearance):
        // Tracks the active character's final SkeletonRig.BoneCount on the render thread so non-LEAF body/cloth
        // meshes on LEAF extended rigs (BoneCount > 30) never reuse the 30-bone Bank-1-rigged cache entry.
        public static void BuildPrefix()
        {
            _tInBuild = true;
            _tBuildRigBc = 0;
            if (!LeafCompat.Detected) LeafCompat.Probe();
        }

        public static Exception BuildFinalizer(Exception __exception)
        {
            _tInBuild = false;
            _tBuildRigBc = 0;
            return __exception;
        }

        // Harmony Postfix (Priority.Last, runs AFTER LEAF's BodyRigPostfix) on CharacterContent.BodyRig:
        // Captures the final extended SkeletonRig.BoneCount (e.g. 30 for vanilla, 31..255 for LEAF extended rigs).
        public static void BodyRigPostfix(CharacterAppearance c, SkeletonRig __result)
        {
            if (!_tInBuild || __result == null || c?.Animal != null) return;
            _tBuildRigBc = __result.BoneCount;
            if (__result.BoneCount > 30)
                System.Threading.Interlocked.Increment(ref LeafExtRigsSeen);
        }

        // Harmony Prefix (Priority.Last, runs AFTER LEAF's MeshPrefix) on CharacterContent.Mesh:
        // LEAF's MeshPrefix reduces boneCount from ext.Rig.BoneCount down to 30 for non-LEAF meshes so they share
        // the 30-bone cache. Because TimeLight Bounce bakes Bank 1 indices (30 + b) into 30-bone body/cloth meshes,
        // letting a LEAF extended rig (where 30..BoneCount-1 are LEAF cloth/hair/cape bones!) load a 30-bone cached
        // body/cloth mesh would skin body/cloth vertices onto LEAF's cloth/hair bones.
        // Restoring boneCount = _tBuildRigBc for Bounce-eligible non-LEAF meshes isolates their cache key cleanly:
        //   - For 31..126 bones: Bank 1 sits safely at bc..2*bc-1, completely disjoint from LEAF's 30..bc-1.
        //   - For >126 bones: Bounce skips Bank 1 baking so vertices stay strictly on vanilla 0..29 bones.
        public static void MeshPrefix(object[] __args)
        {
            if (!_tInBuild || _tBuildRigBc <= 30 || __args == null || __args.Length < 9) return;
            try
            {
                if (__args[1] is not int bcArg || bcArg >= _tBuildRigBc) return;
                if (__args[6] is bool icon && icon) return;
                bool hasSway = MeshHasSwayParam && __args.Length >= 10 && __args[9] != null;
                if (hasSway) return;

                string path = __args[0] as string;
                if (string.IsNullOrEmpty(path)) return;
                if (BodyPhysicsMath.IsLeafGeneratedMesh(path) || LeafCompat.IsInLeafRigDir(path)) return;

                bool worn = __args[8] is bool w && w;
                // Pass includeHivers=true so cache isolation also protects Hiver bodies regardless of toggle state
                if (BodyPhysicsMath.ClassifyMesh(path, worn, hasSway: false, isIcon: false, includeHivers: true) == BodyMeshKind.Excluded)
                    return;

                __args[1] = (int?)_tBuildRigBc;
                System.Threading.Interlocked.Increment(ref LeafMeshSplits);
            }
            catch (Exception e)
            {
                LastError = "MeshPrefix: " + e.GetType().Name + ": " + e.Message;
            }
        }

        // Harmony Postfix on CharacterContent.Build(CharacterAppearance):
        // Enables Meitou's native SwayPalette (2 * BoneCount matrices) on humanoid CharacterAssets.
        // When LEAF is installed, extended LEAF rigs (bc > 30) keep SwayPalette untouched because LEAF's ClothChar
        // requires state.Bones.Length == ext.Rig.BoneCount; standard 30-bone humanoids still get full Bank 1.
        public static void BuildAssetPostfix(CharacterAsset __result)
        {
            if (__result == null || __result.Animal || __result.IsIcon || __result.Rig == null) return;
            int bc = __result.Rig.BoneCount;
            if (LeafCompat.Detected && bc > BodyPhysicsMath.DefaultRBoobBone + 1) return;
            if (bc > BodyPhysicsMath.DefaultSpine2Bone && bc <= BodyPhysicsMath.MaxSupportedRigBones)
                __result.SwayPalette = true;
        }

        static void WriteRestBank1Slots(Span<Matrix4x4> bones, int bc, RigBoneMap rigMap, bool preserveBackpackSway)
        {
            if (bones.Length < bc * 2) return;
            // For exact-modulo Bank 1 (bc + b), copying Bank 0 into Bank 1 gives the exact vanilla rest pose.
            // If GearSway is active on a skinned backpack, preserve bc+13..29 and only reset glute bones.
            if (!preserveBackpackSway)
            {
                bones.Slice(0, bc).CopyTo(bones.Slice(bc, bc));
            }
            else
            {
                if ((uint)rigMap.Pelvis < (uint)bc) bones[bc + rigMap.Pelvis] = bones[rigMap.Pelvis];
                if ((uint)rigMap.LThigh < (uint)bc) bones[bc + rigMap.LThigh] = bones[rigMap.LThigh];
                if ((uint)rigMap.RThigh < (uint)bc) bones[bc + rigMap.RThigh] = bones[rigMap.RThigh];
                if ((uint)rigMap.Spine < (uint)bc)  bones[bc + rigMap.Spine]  = bones[rigMap.Spine];
            }
            // Always bind virtual male anatomy slots (bc + 23 / bc + 24) to Pelvis rest pose when disabled/paused/portrait
            if (!rigMap.HasBoobs && (uint)rigMap.Pelvis < (uint)bc)
            {
                if (BodyPhysicsMath.RawSlotMalePartBase < bc) bones[bc + BodyPhysicsMath.RawSlotMalePartBase] = bones[rigMap.Pelvis];
                if (BodyPhysicsMath.RawSlotMalePartTip < bc)  bones[bc + BodyPhysicsMath.RawSlotMalePartTip]  = bones[rigMap.Pelvis];
            }
        }

        // Harmony Postfix on CharacterContent.PrepareMesh:
        // Automatically rigs exact-modulo Bank 1 glute and male pec weights on organic bodies and soft worn clothing,
        // plus fallback native L/R Boob weighting on modded female bodies missing bone 28/29.
        public static void PrepareMeshPostfix(
            string path,
            int? boneCount,
            bool icon,
            bool worn,
            GearSway.Bake? sway,
            object __result)
        {
            try
            {
                if (!_bound || __result == null || !boneCount.HasValue) return;
                int bc = boneCount.Value;
                if (bc <= BodyPhysicsMath.DefaultRThighBone) return;
                if (!LeafCompat.Detected && bc > BodyPhysicsMath.DefaultRBoobBone + 1) LeafCompat.Probe();
                if (LeafCompat.IsInLeafRigDir(path)) return;

                var kind = BodyPhysicsMath.ClassifyMesh(path, worn, sway.HasValue, icon, IncludeHivers);
                if (kind == BodyMeshKind.Excluded) return;

                // On LEAF extended rigs (bc > 30), keep Bank 1 clean so LEAF ClothChar (which requires bones.Length == bc)
                // runs with zero refusals; native Bank 0 female boobs (28/29) still work cleanly.
                bool allowBank1 = !(LeafCompat.Detected && bc > BodyPhysicsMath.DefaultRBoobBone + 1);

                var prepMesh = _gPreparedMesh(__result);
                if (prepMesh == null) return;
                var parts = _gPreparedParts(prepMesh);
                if (parts == null || parts.Length == 0) return;

                bool isWornCloth = kind == BodyMeshKind.WornCloth;
                bool isFemaleHint = kind == BodyMeshKind.OrganicFemaleBody;
                int totalGluteVerts = 0;
                int totalFallbackBoobVerts = 0;
                int totalMalePartVerts = 0;

                for (int pi = 0; pi < parts.Length; pi++)
                {
                    var mp = parts[pi]?.Part;
                    if (mp == null || !mp.Skinned || mp.Vertices == null || mp.Vertices.Length < 24) continue;

                    var src = mp.Vertices;
                    var buf = new PackedVertexBone[src.Length];
                    for (int vi = 0; vi < src.Length; vi++)
                    {
                        buf[vi] = new PackedVertexBone
                        {
                            Position = src[vi].Position,
                            Normal = src[vi].Normal,
                            Bones = src[vi].Bones,
                            Weights = src[vi].Weights,
                        };
                    }

                    int fb = 0;
                    if (isFemaleHint)
                        fb = BodyPhysicsMath.BakeFallbackBoobWeights(buf, bc, isFemaleBodyHint: true);
                    else if (allowBank1 && kind == BodyMeshKind.OrganicMaleBody)
                        fb = BodyPhysicsMath.BakeMalePecWeights(buf, bc, isMaleBody: true);

                    int gl = allowBank1 ? BodyPhysicsMath.BakeGluteWeights(buf, bc, isWornCloth) : 0;
                    int malePartCnt = (allowBank1 && kind == BodyMeshKind.OrganicMaleBody)
                        ? BodyPhysicsMath.BakeMalePartWeights(buf, bc, isMaleBody: true)
                        : 0;

                    if (fb > 0 || gl > 0 || malePartCnt > 0)
                    {
                        for (int vi = 0; vi < src.Length; vi++)
                        {
                            src[vi].Bones = buf[vi].Bones;
                            src[vi].Weights = buf[vi].Weights;
                        }
                        totalFallbackBoobVerts += fb;
                        totalGluteVerts += gl;
                        totalMalePartVerts += malePartCnt;
                    }
                }

                if (totalGluteVerts > 0)
                {
                    System.Threading.Interlocked.Add(ref GluteVerticesRigged, totalGluteVerts);
                    if (isWornCloth) System.Threading.Interlocked.Increment(ref ClothRigged);
                    else System.Threading.Interlocked.Increment(ref BodiesRigged);
                }
                if (totalFallbackBoobVerts > 0)
                    System.Threading.Interlocked.Increment(ref FallbackBoobsRigged);
                if (totalMalePartVerts > 0)
                {
                    System.Threading.Interlocked.Add(ref MalePartVertsRigged, totalMalePartVerts);
                    System.Threading.Interlocked.Increment(ref MalePartMeshesRigged);
                }
            }
            catch (Exception e)
            {
                LastError = "PrepareMeshPostfix(" + path + "): " + e.GetType().Name + ": " + e.Message;
                Log.Error(LastError);
            }
        }

        // Harmony Postfix on CharacterRenderer.BeginPortraitPose(PortraitRequest request, int index):
        // Copies Bank 0 into Bank 1 for portraits so glutes and pecs stay exact in UI portraits.
        public static void BeginPortraitPosePostfix(CharacterRenderer __instance, int index)
        {
            try
            {
                if (!_bound || __instance == null || index < 0) return;
                var liveArr = _gLive(__instance);
                if (liveArr == null || index >= liveArr.Length) return;
                var asset = _gLiveAssetAt(liveArr, index);
                if (asset == null || asset.Animal || asset.IsIcon || asset.Rig == null) return;
                int bc = asset.Rig.BoneCount;
                int palCount = asset.PaletteCount;
                if (bc <= BodyPhysicsMath.DefaultSpine2Bone || palCount < bc * 2) return;

                var pBones = _gPortraitBones(__instance);
                if (pBones != null && pBones.Length >= bc * 2)
                {
                    var rigMap = GetRigMap(asset.Rig);
                    WriteRestBank1Slots(pBones.AsSpan(0, bc * 2), bc, rigMap, preserveBackpackSway: false);

                    var gpuBuf = _gBones(__instance);
                    if (gpuBuf.Pointer != null)
                    {
                        var dst = new Span<Matrix4x4>((void*)gpuBuf.Pointer, palCount);
                        pBones.AsSpan(0, palCount).CopyTo(dst);
                    }
                    System.Threading.Interlocked.Increment(ref PortraitsSynced);
                }
            }
            catch (Exception e)
            {
                LastError = "BeginPortraitPosePostfix: " + e.Message;
            }
        }

        // Harmony Postfix on CharacterRenderer.Sway(in Live l, CharState state, PoseScratch scratch):
        // Steps independent 120 Hz soft-body springs per character (L/R Boob or Male Pec, L/R Glute)
        // and writes native L/R Boob bones [28, 29] plus exact-modulo Bank 1 slots (bc + parentBone).
        public static void SwayPostfix(CharacterRenderer __instance, object state)
        {
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                if (!_bound || __instance == null || state == null) return;
                var asset = _gStateAsset(state);
                if (asset == null || asset.Animal || asset.IsIcon || asset.Rig == null) return;

                var bones = _gStateBones(state);
                int bc = asset.Rig.BoneCount;
                if (bones == null || bc <= 0 || bones.Length < bc) return;

                var rigMap = GetRigMap(asset.Rig);
                bool hasBank1 = bones.Length >= bc * 2 && bc <= BodyPhysicsMath.MaxSupportedRigBones;
                bool hasBackpackSway = false;
                if (asset.Sways != null)
                {
                    for (int si = 0; si < asset.Sways.Count; si++)
                        if (asset.Sways[si].Skinned) { hasBackpackSway = true; break; }
                }

                // Always keep exact-modulo Bank 1 valid (protects off/robot/offscreen/backpack states)
                if (hasBank1)
                    WriteRestBank1Slots(bones, bc, rigMap, hasBackpackSway);

                if (!On) return;

                var profile = GetAssetProfile(asset, rigMap);
                if (profile.IsRobot || (profile.IsHiver && !IncludeHivers)) return;

                bool isRagdoll = _gStateRagdoll(state) != null;
                bool offScreen = _gStateOffScreen(state);
                if (offScreen || (isRagdoll && !RagdollPhysicsOn)) return;

                var pState = CharStates.GetValue(state, static _ =>
                {
                    var s = new CharPhysicsState();
                    lock (RecentLock)
                    {
                        if (RecentStates.Count > 256)
                            RecentStates.RemoveAll(wr => !wr.TryGetTarget(out CharPhysicsState _));
                        RecentStates.Add(new WeakReference<CharPhysicsState>(s));
                    }
                    return s;
                });

                double now = _gMotionSeconds(__instance);
                long posed = _gStatePosed(state);
                bool snap = posed < 0 || double.IsNaN(pState.LastMotionSec);
                float dt = snap ? 0f : (float)(now - pState.LastMotionSec);
                if (dt < 0f && dt > -0.05f) dt = 0f;
                pState.LastMotionSec = now;
                pState.LastPosed = posed;
                pState.LastRace = profile.RaceName;
                pState.LastChestArmor = profile.ChestArmorFactor;
                pState.LastLegArmor = profile.LegArmorFactor;
                pState.LastBoobMass = profile.BoobMassScale;
                pState.LastAssMass = profile.AssMassScale;

                Matrix4x4 world = _gStateWorld(state);
                float chestArmor = ArmorDampingOn ? profile.ChestArmorFactor : 1f;
                float legArmor = ArmorDampingOn ? profile.LegArmorFactor : 1f;

                float breathPhase = (float)(now * 1.95 + (state.GetHashCode() & 63) * 0.17);
                float breathY = 0.012f * MathF.Sin(breathPhase);

                // 1. FEMALE BREAST PHYSICS (native L Boob [28] & R Boob [29] on all female models + synced tops)
                // If LEAF's own Chest controller is enabled, yield female boobs to prevent double-bounce feedback.
                if (profile.HasFemaleBoobs && rigMap.HasBoobs && !LeafCompat.IsLeafChestActive() && (BoobGain > 0.001f || MathF.Abs(BoobSize - 1f) > 0.005f))
                {
                    float effBoobGain = BoobGain * chestArmor;
                    float effBoobMass = profile.BoobMassScale * BoobSize;
                    Matrix4x4 lbWorld = bones[rigMap.LBoob] * world;
                    Matrix4x4 rbWorld = bones[rigMap.RBoob] * world;
                    Vector3 breathImpulse = new(0f, breathY, 0.006f * MathF.Cos(breathPhase));

                    Matrix4x4 dLB = effBoobGain > 0.001f
                        ? BodyPhysicsMath.StepSoftBody(
                            ref pState.LBoob, in lbWorld,
                            BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
                            isLeftSide: true, facesForward: true,
                            dt, in BoobTuning, effBoobGain, effBoobMass, GravityGain, breathImpulse, snap)
                        : Matrix4x4.Identity;

                    Matrix4x4 dRB = effBoobGain > 0.001f
                        ? BodyPhysicsMath.StepSoftBody(
                            ref pState.RBoob, in rbWorld,
                            BodyPhysicsMath.RBoobPivot, BodyPhysicsMath.RBoobLever,
                            isLeftSide: false, facesForward: true,
                            dt, in BoobTuning, effBoobGain, effBoobMass, GravityGain, breathImpulse, snap)
                        : Matrix4x4.Identity;

                    if (MathF.Abs(BoobSize - 1f) > 0.005f)
                    {
                        dLB = BodyPhysicsMath.BuildSizeMatrix(BodyPhysicsMath.LBoobPivot, BoobSize, facesForward: true, isPec: false) * dLB;
                        dRB = BodyPhysicsMath.BuildSizeMatrix(BodyPhysicsMath.RBoobPivot, BoobSize, facesForward: true, isPec: false) * dRB;
                    }

                    bones[rigMap.LBoob] = dLB * bones[rigMap.LBoob];
                    bones[rigMap.RBoob] = dRB * bones[rigMap.RBoob];

                    if (hasBank1)
                    {
                        bones[bc + rigMap.LBoob] = dLB * bones[bc + rigMap.LBoob];
                        bones[bc + rigMap.RBoob] = dRB * bones[bc + rigMap.RBoob];
                    }
                }

                // 2. GLUTE / ASS AND SUBTLE MALE PEC PHYSICS (exact-modulo Bank 1: bc + parentBone)
                if (hasBank1)
                {
                    // 2a. Subtle male muscular pec bounce on bc + Spine1 / bc + Spine2 (skipped if wearing a skinned backpack)
                    if (!hasBackpackSway && !profile.HasFemaleBoobs && !profile.IsHiver && rigMap.HasMalePecBones && (PecGain > 0.001f || MathF.Abs(BoobSize - 1f) > 0.005f))
                    {
                        float effPecGain = PecGain * chestArmor;
                        Matrix4x4 sp2World = bones[rigMap.Spine2] * world;
                        Vector3 breathImpulse = new(0f, breathY * 0.4f, 0.003f * MathF.Cos(breathPhase));

                        Matrix4x4 dLP = effPecGain > 0.001f
                            ? BodyPhysicsMath.StepSoftBody(
                                ref pState.LBoob, in sp2World,
                                BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
                                isLeftSide: true, facesForward: true,
                                dt, in BodyPhysicsMath.MalePecTuning, effPecGain, BoobSize, GravityGain, breathImpulse, snap)
                            : Matrix4x4.Identity;

                        pState.RBoob = pState.LBoob;

                        if (MathF.Abs(BoobSize - 1f) > 0.005f)
                            dLP = BodyPhysicsMath.BuildSizeMatrix(new Vector3(BodyPhysicsMath.MidlineX, 13.92f, 0.50f), BoobSize, facesForward: true, isPec: true) * dLP;

                        bones[bc + rigMap.Spine1] = dLP * bones[rigMap.Spine1];
                        bones[bc + rigMap.Spine2] = dLP * bones[rigMap.Spine2];
                    }

                    // Compute stride kicks once per frame whenever glutes or opt-in male anatomy physics are active
                    bool runGlutes = profile.HasOrganicGlutes && rigMap.HasGluteBones && (AssGain > 0.001f || MathF.Abs(AssSize - 1f) > 0.005f);
                    bool runMalePart = (MalePartPhysics || WetNoodleMode) && !profile.HasFemaleBoobs && !profile.IsHiver
                        && rigMap.Pelvis >= 0 && BodyPhysicsMath.RawSlotMalePartTip < bc
                        && (MalePartGain > 0.001f || MathF.Abs(MalePartSize - 1f) > 0.005f);

                    float lKick = 0f, rKick = 0f;
                    Matrix4x4 pelvisW = default;
                    if ((runGlutes || runMalePart) && rigMap.Pelvis >= 0 && rigMap.LThigh >= 0 && rigMap.RThigh >= 0)
                    {
                        pelvisW = bones[rigMap.Pelvis] * world;
                        Matrix4x4 lThighW = bones[rigMap.LThigh] * world;
                        Matrix4x4 rThighW = bones[rigMap.RThigh] * world;

                        Vector3 lKneeBind = new(0.95f, 7.2f, -0.22f);
                        Vector3 rKneeBind = new(-1.03f, 7.2f, -0.22f);
                        float lThighY = Vector3.Transform(lKneeBind, lThighW).Y - pelvisW.Translation.Y;
                        float rThighY = Vector3.Transform(rKneeBind, rThighW).Y - pelvisW.Translation.Y;
                        if (pState.HasPrevThigh && dt > 1e-4f && !snap)
                        {
                            lKick = Math.Clamp((lThighY - pState.PrevLThighY) / dt * 0.012f, -0.09f, 0.09f);
                            rKick = Math.Clamp((rThighY - pState.PrevRThighY) / dt * 0.012f, -0.09f, 0.09f);
                        }
                        pState.PrevLThighY = lThighY;
                        pState.PrevRThighY = rThighY;
                        pState.HasPrevThigh = true;
                    }
                    else if (runMalePart)
                    {
                        pelvisW = bones[rigMap.Pelvis] * world;
                    }

                    // 2b. Glute / Ass physics on bc + Pelvis / bc + LThigh / bc + RThigh / bc + Spine (females & males)
                    if (runGlutes)
                    {
                        float effAssGain = AssGain * legArmor;
                        float effAssMass = profile.AssMassScale * AssSize;

                        Matrix4x4 dLG = effAssGain > 0.001f
                            ? BodyPhysicsMath.StepSoftBody(
                                ref pState.LGlute, in pelvisW,
                                BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever,
                                isLeftSide: true, facesForward: false,
                                dt, in AssTuning, effAssGain, effAssMass, GravityGain,
                                new Vector3(lKick * 0.25f, lKick, -MathF.Abs(lKick) * 0.35f), snap)
                            : Matrix4x4.Identity;

                        Matrix4x4 dRG = effAssGain > 0.001f
                            ? BodyPhysicsMath.StepSoftBody(
                                ref pState.RGlute, in pelvisW,
                                BodyPhysicsMath.RGlutePivot, BodyPhysicsMath.RGluteLever,
                                isLeftSide: false, facesForward: false,
                                dt, in AssTuning, effAssGain, effAssMass, GravityGain,
                                new Vector3(-rKick * 0.25f, rKick, -MathF.Abs(rKick) * 0.35f), snap)
                            : Matrix4x4.Identity;

                        // Smooth combined pelvis glute delta (averages L & R for central Pelvis/Spine while LThigh & RThigh stay independent)
                        Matrix4x4 dCenter = Matrix4x4.Lerp(dLG, dRG, 0.5f);

                        if (MathF.Abs(AssSize - 1f) > 0.005f)
                        {
                            dLG = BodyPhysicsMath.BuildSizeMatrix(BodyPhysicsMath.LGlutePivot, AssSize, facesForward: false, isPec: false) * dLG;
                            dRG = BodyPhysicsMath.BuildSizeMatrix(BodyPhysicsMath.RGlutePivot, AssSize, facesForward: false, isPec: false) * dRG;
                            dCenter = BodyPhysicsMath.BuildSizeMatrix(new Vector3(BodyPhysicsMath.MidlineX, 9.60f, -0.78f), AssSize, facesForward: false, isPec: false) * dCenter;
                        }

                        bones[bc + rigMap.Pelvis] = dCenter * bones[rigMap.Pelvis];
                        bones[bc + rigMap.LThigh] = dLG * bones[rigMap.LThigh];
                        bones[bc + rigMap.RThigh] = dRG * bones[rigMap.RThigh];
                        if (rigMap.Spine >= 0 && rigMap.Spine < bc) bones[bc + rigMap.Spine] = dCenter * bones[rigMap.Spine];
                    }

                    // 2c. Opt-in Male Anatomy Physics + Wet Noodle Mode (2-link pendulum on bc + 23 / bc + 24; OFF by default)
                    if (runMalePart)
                    {
                        float pantsFactor = (ArmorDampingOn && profile.WearingPants)
                            ? (legArmor <= 0.45f ? 0f : legArmor * 0.25f)
                            : 1.0f;
                        float noodleMul = WetNoodleMode ? 1.45f : 1.0f;
                        float effMaleGain = MalePartGain * pantsFactor * (WetNoodleMode && !MalePartPhysics ? 1.0f : 1.0f);

                        float avgKick = (lKick + rKick) * 0.5f;
                        float sideSlap = (lKick - rKick) * 1.15f * noodleMul;
                        Vector3 impulseBase = new(sideSlap, avgKick * 0.85f, MathF.Abs(avgKick) * 0.45f * noodleMul);

                        ref readonly var tBase = ref (WetNoodleMode ? ref BodyPhysicsMath.MalePartWetNoodleBaseTuning : ref BodyPhysicsMath.MalePartNormalTuning);
                        ref readonly var tTip = ref (WetNoodleMode ? ref BodyPhysicsMath.MalePartWetNoodleTipTuning : ref BodyPhysicsMath.MalePartNormalTuning);

                        Matrix4x4 dBase = effMaleGain > 0.001f
                            ? BodyPhysicsMath.StepSoftBody(
                                ref pState.MalePartBase, in pelvisW,
                                BodyPhysicsMath.MalePartPivot, BodyPhysicsMath.MalePartBaseLever,
                                isLeftSide: true, facesForward: true,
                                dt, in tBase, effMaleGain, MalePartSize, GravityGain, impulseBase, snap)
                            : Matrix4x4.Identity;

                        Vector3 whip = pState.MalePartBase.LastLocalDisp * (WetNoodleMode ? 0.55f : 0.20f);
                        Vector3 impulseTip = impulseBase * 1.35f + new Vector3(whip.X + sideSlap * 0.65f, whip.Y * 0.5f, whip.Z * 0.4f);

                        Matrix4x4 dTip = effMaleGain > 0.001f
                            ? BodyPhysicsMath.StepSoftBody(
                                ref pState.MalePartTip, in pelvisW,
                                BodyPhysicsMath.MalePartPivot, BodyPhysicsMath.MalePartTipLever,
                                isLeftSide: true, facesForward: true,
                                dt, in tTip, effMaleGain, MalePartSize, GravityGain, impulseTip, snap)
                            : Matrix4x4.Identity;

                        if (MathF.Abs(MalePartSize - 1f) > 0.005f)
                        {
                            Matrix4x4 szM = BodyPhysicsMath.BuildMalePartSizeMatrix(BodyPhysicsMath.MalePartPivot, MalePartSize);
                            dBase = szM * dBase;
                            dTip = szM * dTip;
                        }

                        bones[bc + BodyPhysicsMath.RawSlotMalePartBase] = dBase * bones[rigMap.Pelvis];
                        bones[bc + BodyPhysicsMath.RawSlotMalePartTip] = dTip * bones[rigMap.Pelvis];
                    }
                }

                CharactersStepped++;
            }
            catch (Exception e)
            {
                LastError = "SwayPostfix: " + e.GetType().Name + ": " + e.Message;
            }
            finally
            {
                double us = Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
                UsAvg = UsAvg <= 0 ? us : UsAvg * 0.96 + us * 0.04;
                if (us > UsMax) UsMax = us;
            }
        }

        static RigBoneMap GetRigMap(SkeletonRig rig)
        {
            return RigCache.GetValue(rig, static r => new RigBoneMap
            {
                BoneCount = r.BoneCount,
                Pelvis = r.Handle("Bip01 Pelvis") ?? -1,
                LThigh = r.Handle("Bip01 L Thigh") ?? -1,
                RThigh = r.Handle("Bip01 R Thigh") ?? -1,
                Spine = r.Handle("Bip01 Spine") ?? -1,
                Spine1 = r.Handle("Bip01 Spine1") ?? -1,
                Spine2 = r.Handle("Bip01 Spine2") ?? -1,
                LBoob = r.Handle("L Boob") ?? -1,
                RBoob = r.Handle("R Boob") ?? -1,
                HasLeafGlutes = r.Handle("LEAF_glute_L").HasValue,
            });
        }

        static AssetPhysicsProfile GetAssetProfile(CharacterAsset asset, RigBoneMap rigMap)
        {
            return AssetProfiles.GetValue(asset, a =>
            {
                var p = new AssetPhysicsProfile();
                string raceName = a.Appearance?.Race?.Name ?? "";
                p.RaceName = raceName;
                string rl = raceName.ToLowerInvariant();

                p.IsRobot = rl.Contains("skeleton") || rl.Contains("robot") || rl.Contains("p4") || rl.Contains("soldierbot") || rl.Contains("thrall") || rl.Contains("screamer");
                p.IsHiver = rl.Contains("hive") || rl.Contains("stick") || rl.Contains("fog") || rl.Contains("praetorian");

                // Female detection: native L Boob / R Boob bones on female_skeleton
                p.HasFemaleBoobs = !p.IsRobot && !p.IsHiver && rigMap.HasBoobs;
                p.HasOrganicGlutes = !p.IsRobot && rigMap.HasGluteBones;

                // Read character body-shape sliders (chest/breast & hip/pelvis volume) for natural mass scaling
                var shape = a.Shape;
                if (shape?.BoneSize != null)
                {
                    if (rigMap.HasBoobs && rigMap.LBoob < shape.BoneSize.Length)
                    {
                        var bs = shape.BoneSize[rigMap.LBoob];
                        float vol = Math.Clamp((bs.X + bs.Y + bs.Z) * (1f / 3f), 0.55f, 2.2f);
                        if (float.IsFinite(vol) && vol > 0.1f) p.BoobMassScale = vol;
                    }
                    if (rigMap.Pelvis >= 0 && rigMap.Pelvis < shape.BoneSize.Length)
                    {
                        var ps = shape.BoneSize[rigMap.Pelvis];
                        float pVol = Math.Clamp((ps.X + ps.Y + ps.Z) * (1f / 3f), 0.65f, 2.0f);
                        if (float.IsFinite(pVol) && pVol > 0.1f) p.AssMassScale = pVol;
                    }
                }

                // Estimate chest & leg armor stiffness from equipped parts
                float chestMin = 1f;
                float legMin = 1f;
                bool wearingPants = false;
                if (a.Parts != null)
                {
                    for (int i = 0; i < a.Parts.Count; i++)
                    {
                        var ap = a.Parts[i];
                        if (ap == null || ap.IsBody || ap.IsWeapon || !ap.Shared) continue;
                        bool isMetal = false;
                        if (_fPartArmourMetal != null && ap.Material != null)
                        {
                            try { isMetal = Convert.ToBoolean(_fPartArmourMetal.GetValue(ap.Material)); } catch { }
                        }
                        string lbl = (ap.Label ?? "") + " " + (ap.Material?.Description ?? "");
                        chestMin = MathF.Min(chestMin, BodyPhysicsMath.EstimatePartStiffness(lbl, isMetal, forChest: true));
                        float lStiff = BodyPhysicsMath.EstimatePartStiffness(lbl, isMetal, forChest: false);
                        if (lStiff < 0.99f) wearingPants = true;
                        legMin = MathF.Min(legMin, lStiff);
                    }
                }
                p.ChestArmorFactor = chestMin;
                p.LegArmorFactor = legMin;
                p.WearingPants = wearingPants;
                return p;
            });
        }

        public static string StatusJson()
        {
            int liveTracked = 0;
            lock (RecentLock)
            {
                for (int i = 0; i < RecentStates.Count; i++)
                    if (RecentStates[i].TryGetTarget(out _)) liveTracked++;
            }
            return JsonSerializer.Serialize(new
            {
                mod = "timelight-bounce",
                version = Version,
                on = On,
                preset = ActivePreset,
                boob_gain = MathF.Round(BoobGain, 3),
                ass_gain = MathF.Round(AssGain, 3),
                pec_gain = MathF.Round(PecGain, 3),
                male_part_physics = MalePartPhysics,
                wet_noodle = WetNoodleMode,
                male_part_gain = MathF.Round(MalePartGain, 3),
                male_part_size = MathF.Round(MalePartSize, 3),
                boob_size = MathF.Round(BoobSize, 3),
                ass_size = MathF.Round(AssSize, 3),
                gravity_gain = MathF.Round(GravityGain, 3),
                boob_omega = MathF.Round(BoobTuning.Omega, 2),
                boob_zeta = MathF.Round(BoobTuning.Zeta, 3),
                ass_omega = MathF.Round(AssTuning.Omega, 2),
                ass_zeta = MathF.Round(AssTuning.Zeta, 3),
                armor_damping = ArmorDampingOn,
                include_hivers = IncludeHivers,
                ragdoll_physics = RagdollPhysicsOn,
                bodies_rigged = BodiesRigged,
                cloth_rigged = ClothRigged,
                fallback_boobs_rigged = FallbackBoobsRigged,
                glute_verts_rigged = GluteVerticesRigged,
                male_part_meshes_rigged = MalePartMeshesRigged,
                male_part_verts_rigged = MalePartVertsRigged,
                leaf_detected = LeafCompat.Detected,
                leaf_chest_active = LeafCompat.IsLeafChestActive(),
                leaf_glutes_active = LeafCompat.IsLeafGlutesActive(),
                leaf_ext_rigs_seen = LeafExtRigsSeen,
                leaf_mesh_splits = LeafMeshSplits,
                tracked_chars = liveTracked,
                steps = CharactersStepped,
                portraits_synced = PortraitsSynced,
                us_avg = Math.Round(UsAvg, 2),
                us_max = Math.Round(UsMax, 2),
                error = LastError,
            });
        }

        public static string InspectSampleJson()
        {
            var items = new List<object>();
            lock (RecentLock)
            {
                for (int i = RecentStates.Count - 1; i >= 0 && items.Count < 8; i--)
                {
                    if (!RecentStates[i].TryGetTarget(out var st)) continue;
                    items.Add(new
                    {
                        race = st.LastRace,
                        boob_mass = MathF.Round(st.LastBoobMass, 2),
                        ass_mass = MathF.Round(st.LastAssMass, 2),
                        chest_armor = MathF.Round(st.LastChestArmor, 2),
                        leg_armor = MathF.Round(st.LastLegArmor, 2),
                        l_boob = new[] { MathF.Round(st.LBoob.LastLocalDisp.X, 4), MathF.Round(st.LBoob.LastLocalDisp.Y, 4), MathF.Round(st.LBoob.LastLocalDisp.Z, 4) },
                        r_boob = new[] { MathF.Round(st.RBoob.LastLocalDisp.X, 4), MathF.Round(st.RBoob.LastLocalDisp.Y, 4), MathF.Round(st.RBoob.LastLocalDisp.Z, 4) },
                        l_glute = new[] { MathF.Round(st.LGlute.LastLocalDisp.X, 4), MathF.Round(st.LGlute.LastLocalDisp.Y, 4), MathF.Round(st.LGlute.LastLocalDisp.Z, 4) },
                        r_glute = new[] { MathF.Round(st.RGlute.LastLocalDisp.X, 4), MathF.Round(st.RGlute.LastLocalDisp.Y, 4), MathF.Round(st.RGlute.LastLocalDisp.Z, 4) },
                        male_part_tip = new[] { MathF.Round(st.MalePartTip.LastLocalDisp.X, 4), MathF.Round(st.MalePartTip.LastLocalDisp.Y, 4), MathF.Round(st.MalePartTip.LastLocalDisp.Z, 4) },
                    });
                }
            }
            return JsonSerializer.Serialize(items);
        }

        // Fast DynamicMethod helpers (zero per-frame reflection overhead)
        static Func<TInst, TVal> MakeFieldGetter<TInst, TVal>(FieldInfo fi)
        {
            var dm = new DynamicMethod("get_" + fi.Name, typeof(TVal), new[] { typeof(TInst) }, fi.DeclaringType, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, fi);
            il.Emit(OpCodes.Ret);
            return (Func<TInst, TVal>)dm.CreateDelegate(typeof(Func<TInst, TVal>));
        }

        static Func<object, TVal> MakeObjFieldGetter<TVal>(Type owner, FieldInfo fi)
        {
            var dm = new DynamicMethod("oget_" + fi.Name, typeof(TVal), new[] { typeof(object) }, owner, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, owner);
            il.Emit(OpCodes.Ldfld, fi);
            il.Emit(OpCodes.Ret);
            return (Func<object, TVal>)dm.CreateDelegate(typeof(Func<object, TVal>));
        }

        static Func<object, TVal> MakeObjPropGetter<TVal>(Type owner, PropertyInfo pi)
        {
            var dm = new DynamicMethod("opget_" + pi.Name, typeof(TVal), new[] { typeof(object) }, owner, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, owner);
            il.Emit(OpCodes.Callvirt, pi.GetGetMethod(true));
            il.Emit(OpCodes.Ret);
            return (Func<object, TVal>)dm.CreateDelegate(typeof(Func<object, TVal>));
        }

        static Func<Array, int, TVal> MakeStructArrayFieldGetter<TVal>(Type elemType, FieldInfo fi)
        {
            var dm = new DynamicMethod("aget_" + fi.Name, typeof(TVal), new[] { typeof(Array), typeof(int) }, elemType, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, elemType.MakeArrayType());
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldelema, elemType);
            il.Emit(OpCodes.Ldfld, fi);
            il.Emit(OpCodes.Ret);
            return (Func<Array, int, TVal>)dm.CreateDelegate(typeof(Func<Array, int, TVal>));
        }
    }
}
