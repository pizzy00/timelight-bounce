// TimeLight Bounce 1.0.0: Harmony runtime for MeitouClient 0.24.x / 0.25.x / 0.26.x.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
//
// - Enables Meitou's native SwayPalette (2 * BoneCount = 60 matrices) on humanoid CharacterAssets via
//   CharacterContent.Build postfix, immune to JIT inlining of PaletteCount.
// - Maps every virtual glute, male pec, and long-hair bone strictly modulo BoneCount (bc + parentBone)
//   so any engine Bank 0 -> Bank 1 copy (Freeze, PosePortrait, KO/ragdoll, robots) produces the exact
//   vanilla rest pose with zero stretched vertices.
// - Automatically drives native L Boob [28] / R Boob [29] (plus fallback radial rigging for modded female
//   bodies missing bone 28/29 weights), organic female & male glutes + synced soft clothing, subtle male
//   chest pecs, and flowing long hair with desert wind using a 120 Hz sub-stepped spring-mass solver.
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
        public int Neck = -1;
        public int Head = -1;
        public int LBoob = -1;
        public int RBoob = -1;
        public bool HasBoobs => LBoob >= 0 && RBoob >= 0 && LBoob < BoneCount && RBoob < BoneCount;
        public bool HasMalePecBones => !HasBoobs && Spine1 >= 0 && Spine2 >= 0 && BoneCount <= BodyPhysicsMath.MaxSupportedRigBones;
        public bool HasGluteBones => Pelvis >= 0 && LThigh >= 0 && RThigh >= 0 && BoneCount <= BodyPhysicsMath.MaxSupportedRigBones;
        public bool HasHairBones => Head >= 0 && Head < BoneCount && BoneCount <= BodyPhysicsMath.MaxSupportedRigBones;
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
        public string RaceName = "";
    }

    internal sealed class CharPhysicsState
    {
        public SoftBodySpringState LBoob;
        public SoftBodySpringState RBoob;
        public SoftBodySpringState LGlute;
        public SoftBodySpringState RGlute;
        public SoftBodySpringState HairTip;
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
        public const string Version = "1.0.1";
        public static string ModFolder = "";

        // Live runtime settings (tunable via Settings > Mods > TimeLight Bounce, 'bounce' console command, or bounce_config.json)
        public static bool On = true;
        public static string ActivePreset = "lively";
        public static SoftBodyTuning BoobTuning;
        public static SoftBodyTuning AssTuning;
        public static float BoobGain = 1.0f;
        public static float AssGain = 1.0f;
        public static float PecGain = 1.0f;
        public static float HairGain = 1.25f;
        public static float HairWind = 1.0f;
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
        public static long HairRigged;
        public static long FallbackBoobsRigged;
        public static long GluteVerticesRigged;
        public static long HairVerticesRigged;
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
                if (r.TryGetProperty("hair_gain", out var hg) && hg.TryGetSingle(out var hgv))
                    HairGain = Math.Clamp(hgv, 0f, 3.0f);
                if (r.TryGetProperty("hair_wind", out var hw) && hw.TryGetSingle(out var hwv))
                    HairWind = Math.Clamp(hwv, 0f, 3.0f);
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

                Log.Info($"loaded {Path.GetFileName(cfgPath)} preset={ActivePreset} boob={BoobGain:0.00} ass={AssGain:0.00} hair={HairGain:0.00} armor={ArmorDampingOn}");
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
                        hair_gain = MathF.Round(HairGain, 3),
                        hair_wind = MathF.Round(HairWind, 3),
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
                        hair_gain = MathF.Round(HairGain, 3),
                        hair_wind = MathF.Round(HairWind, 3),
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

        // Harmony Postfix on CharacterContent.Build(CharacterAppearance):
        // Enables Meitou's native SwayPalette (2 * BoneCount = 60 matrices) on every humanoid CharacterAsset.
        // Because Meitou's own JIT-inlined PaletteCount reads SwayPalette directly, this guarantees Bank 1 (bc..2*bc-1)
        // is allocated everywhere (PoseLive, Repose, Freeze, Portraits, Motion Vectors) with zero JIT-inlining issues.
        public static void BuildAssetPostfix(CharacterAsset __result)
        {
            if (__result == null || __result.Animal || __result.IsIcon || __result.Rig == null) return;
            int bc = __result.Rig.BoneCount;
            if (bc > BodyPhysicsMath.DefaultSpine2Bone && bc <= BodyPhysicsMath.MaxSupportedRigBones)
                __result.SwayPalette = true;
        }

        static void WriteRestBank1Slots(Span<Matrix4x4> bones, int bc, RigBoneMap rigMap, bool preserveBackpackSway)
        {
            if (bones.Length < bc * 2) return;
            // For exact-modulo Bank 1 (bc + b), copying Bank 0 into Bank 1 gives the exact vanilla rest pose.
            // If GearSway is active on a skinned backpack, preserve bc+13..29 and only reset glute/hair bones.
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
                if ((uint)rigMap.Neck < (uint)bc)   bones[bc + rigMap.Neck]   = bones[rigMap.Neck];
                if ((uint)rigMap.Head < (uint)bc)   bones[bc + rigMap.Head]   = bones[rigMap.Head];
            }
        }

        // Harmony Postfix on CharacterContent.PrepareMesh:
        // Automatically rigs exact-modulo Bank 1 glute/pec/hair weights on organic bodies, soft worn clothing,
        // and long hair meshes, plus fallback native L/R Boob weighting on modded female bodies missing bone 28/29.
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
                if (bc <= BodyPhysicsMath.DefaultRThighBone || bc > BodyPhysicsMath.MaxSupportedRigBones) return;

                var kind = BodyPhysicsMath.ClassifyMesh(path, worn, sway.HasValue, icon, IncludeHivers);
                if (kind == BodyMeshKind.Excluded) return;

                var prepMesh = _gPreparedMesh(__result);
                if (prepMesh == null) return;
                var parts = _gPreparedParts(prepMesh);
                if (parts == null || parts.Length == 0) return;

                bool isWornCloth = kind == BodyMeshKind.WornCloth;
                bool isFemaleHint = kind == BodyMeshKind.OrganicFemaleBody;
                bool isHair = kind == BodyMeshKind.Hair;
                int totalGluteVerts = 0;
                int totalFallbackBoobVerts = 0;
                int totalHairVerts = 0;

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
                    int gl = 0;
                    int hr = 0;
                    if (isHair)
                    {
                        hr = BodyPhysicsMath.BakeHairWeights(buf, bc);
                    }
                    else
                    {
                        if (isFemaleHint)
                            fb = BodyPhysicsMath.BakeFallbackBoobWeights(buf, bc, isFemaleBodyHint: true);
                        else if (kind == BodyMeshKind.OrganicMaleBody)
                            fb = BodyPhysicsMath.BakeMalePecWeights(buf, bc, isMaleBody: true);

                        gl = BodyPhysicsMath.BakeGluteWeights(buf, bc, isWornCloth);
                    }

                    if (fb > 0 || gl > 0 || hr > 0)
                    {
                        for (int vi = 0; vi < src.Length; vi++)
                        {
                            src[vi].Bones = buf[vi].Bones;
                            src[vi].Weights = buf[vi].Weights;
                        }
                        totalFallbackBoobVerts += fb;
                        totalGluteVerts += gl;
                        totalHairVerts += hr;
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
                if (totalHairVerts > 0)
                {
                    System.Threading.Interlocked.Add(ref HairVerticesRigged, totalHairVerts);
                    System.Threading.Interlocked.Increment(ref HairRigged);
                }
            }
            catch (Exception e)
            {
                LastError = "PrepareMeshPostfix(" + path + "): " + e.GetType().Name + ": " + e.Message;
                Log.Error(LastError);
            }
        }

        // Harmony Postfix on CharacterRenderer.BeginPortraitPose(PortraitRequest request, int index):
        // Copies Bank 0 into Bank 1 for portraits so glutes, pecs, and hair stay exact in UI portraits.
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
        // Steps independent 120 Hz soft-body springs per character (L/R Boob or Male Pec, L/R Glute, Long Hair)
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
                if (profile.HasFemaleBoobs && rigMap.HasBoobs && (BoobGain > 0.001f || MathF.Abs(BoobSize - 1f) > 0.005f))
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

                // 2. GLUTE / ASS, SUBTLE MALE PEC, AND LONG HAIR PHYSICS (exact-modulo Bank 1: bc + parentBone)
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

                    // 2b. Glute / Ass physics on bc + Pelvis / bc + LThigh / bc + RThigh / bc + Spine (females & males)
                    if (profile.HasOrganicGlutes && rigMap.HasGluteBones && (AssGain > 0.001f || MathF.Abs(AssSize - 1f) > 0.005f))
                    {
                        float effAssGain = AssGain * legArmor;
                        float effAssMass = profile.AssMassScale * AssSize;
                        Matrix4x4 pelvisW = bones[rigMap.Pelvis] * world;
                        Matrix4x4 lThighW = bones[rigMap.LThigh] * world;
                        Matrix4x4 rThighW = bones[rigMap.RThigh] * world;

                        Vector3 lKneeBind = new(0.95f, 7.2f, -0.22f);
                        Vector3 rKneeBind = new(-1.03f, 7.2f, -0.22f);
                        float lThighY = Vector3.Transform(lKneeBind, lThighW).Y - pelvisW.Translation.Y;
                        float rThighY = Vector3.Transform(rKneeBind, rThighW).Y - pelvisW.Translation.Y;
                        float lKick = 0f, rKick = 0f;
                        if (pState.HasPrevThigh && dt > 1e-4f && !snap)
                        {
                            lKick = Math.Clamp((lThighY - pState.PrevLThighY) / dt * 0.012f, -0.09f, 0.09f);
                            rKick = Math.Clamp((rThighY - pState.PrevRThighY) / dt * 0.012f, -0.09f, 0.09f);
                        }
                        pState.PrevLThighY = lThighY;
                        pState.PrevRThighY = rThighY;
                        pState.HasPrevThigh = true;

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

                    // 2c. Long hair spring-pendulum + desert wind physics on bc + Head / bc + Neck
                    if (rigMap.HasHairBones && HairGain > 0.001f)
                    {
                        Matrix4x4 headW = bones[rigMap.Head] * world;
                        float windPhase = (float)(now * 2.35 + (state.GetHashCode() & 127) * 0.13);
                        Vector3 windImpulse = HairWind > 0.001f
                            ? new Vector3(
                                (0.14f * MathF.Sin(windPhase) + 0.07f * MathF.Cos(windPhase * 1.73f)) * HairWind,
                                (0.04f * MathF.Sin(windPhase * 2.10f)) * HairWind,
                                (-0.16f - 0.10f * MathF.Sin(windPhase * 0.85f)) * HairWind)
                            : Vector3.Zero;

                        Matrix4x4 dHairTip = BodyPhysicsMath.StepSoftBody(
                            ref pState.HairTip, in headW,
                            BodyPhysicsMath.HairPivot, BodyPhysicsMath.HairLever,
                            isLeftSide: true, facesForward: false,
                            dt, in BodyPhysicsMath.HairTuning, HairGain, 1.0f, GravityGain,
                            windImpulse, snap);

                        Matrix4x4 dHairMid = Matrix4x4.Lerp(Matrix4x4.Identity, dHairTip, 0.55f);
                        bones[bc + rigMap.Head] = dHairTip * bones[rigMap.Head];
                        if (rigMap.Neck >= 0 && rigMap.Neck < bc)
                            bones[bc + rigMap.Neck] = dHairMid * bones[rigMap.Neck];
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
                Neck = r.Handle("Bip01 Neck") ?? -1,
                Head = r.Handle("Bip01 Head") ?? -1,
                LBoob = r.Handle("L Boob") ?? -1,
                RBoob = r.Handle("R Boob") ?? -1,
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
                        legMin = MathF.Min(legMin, BodyPhysicsMath.EstimatePartStiffness(lbl, isMetal, forChest: false));
                    }
                }
                p.ChestArmorFactor = chestMin;
                p.LegArmorFactor = legMin;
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
                hair_gain = MathF.Round(HairGain, 3),
                hair_wind = MathF.Round(HairWind, 3),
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
                hair_rigged = HairRigged,
                fallback_boobs_rigged = FallbackBoobsRigged,
                glute_verts_rigged = GluteVerticesRigged,
                hair_verts_rigged = HairVerticesRigged,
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
                        hair_tip = new[] { MathF.Round(st.HairTip.LastLocalDisp.X, 4), MathF.Round(st.HairTip.LastLocalDisp.Y, 4), MathF.Round(st.HairTip.LastLocalDisp.Z, 4) },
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
