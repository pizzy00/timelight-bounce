// TimeLight Bounce: Pure zero-dependency soft-body physics math, mesh classification,
// glute virtual-bank weight baking, fallback breast weight baking, opt-in male anatomy baking, and armor stiffness estimation.
// Designed for 100% deterministic offline unit testing against real Kenshi Ogre meshes.
using System;
using System.Numerics;

namespace TimeLightBounce
{
    internal enum BodyMeshKind
    {
        Excluded = 0,
        OrganicFemaleBody = 1,
        OrganicMaleBody = 2,
        HiverBody = 3,
        WornCloth = 4,
    }

    internal readonly record struct SoftBodyTuning(
        float Omega,         // natural angular frequency (rad/s)
        float Zeta,          // damping ratio (< 1 = underdamped bounce; 0.25..0.55 = organic tissue)
        float Gain,          // overall response multiplier
        float GravitySag,    // world-space gravity sag in Kenshi units (10 units = 1 m)
        float MaxUp,         // max +Y local displacement (Kenshi units)
        float MaxDown,       // max -Y local displacement (Kenshi units)
        float MaxOutward,    // max lateral outward displacement (Kenshi units)
        float MaxInward,     // max lateral inward (toward midline) displacement (Kenshi units)
        float MaxProtrude,   // max outward depth displacement (away from body)
        float MaxCompress,   // max inward depth compression (toward ribcage/pelvis)
        float RotShare,      // fraction of displacement realized as pendulum tilt rotation (0..1)
        float SquashShare);  // subtle volume-preserving squash/stretch (0..0.06)

    internal struct SoftBodySpringState
    {
        public Vector3 WorldPos;
        public Vector3 WorldVel;
        public Vector3 PrevTarget;
        public Vector3 PrevAnchor;
        public Vector3 LastLocalDisp;
        public bool Valid;
    }

    internal struct PackedVertexBone
    {
        public Vector3 Position;
        public Vector3 Normal;
        public uint Bones;
        public Vector4 Weights;
    }

    internal static class BodyPhysicsMath
    {
        // Measured anatomical landmarks from Kenshi female_skeleton.skeleton / male_skeleton.skeleton & real body meshes:
        // Coordinate convention: +Y = Up, +Z = Forward, +X = Character Left, Pelvis/Spine midline Cx = -0.04.
        public const float MidlineX = -0.04f;
        // LEAF cloth requires one palette, even if its rig has the same bone count as hair-only rigs.
        public static int MeshBoneCount(int rigBones, bool leafCloth) => rigBones > 30 && leafCloth ? 255 : rigBones;

        public const int MaxSupportedRigBones = 126; // 2 * 126 = 252 <= 255 (uses Meitou's native SwayPalette Bank 1!)

        // Native vanilla bone indices on female_skeleton.skeleton / male_skeleton.skeleton (30 bones, 0..29)
        public const int DefaultPelvisBone = 1;
        public const int DefaultLThighBone = 2;
        public const int DefaultRThighBone = 7;
        public const int DefaultSpineBone = 12;
        public const int DefaultSpine1Bone = 13;
        public const int DefaultSpine2Bone = 14;
        public const int RawSlotMalePartBase = 23; // Bip01 Jaw (male pelvis virtual base, unused by body meshes; disjoint from eyes [6,11,19,22,27])
        public const int RawSlotMalePartTip = 24;  // Bip01 JawNub (male pelvis virtual tip; 2-link pendulum whip for Wet Noodle mode)
        public const int DefaultLBoobBone = 28;
        public const int DefaultRBoobBone = 29;

        // Exact-modulo virtual soft-body offsets inside Meitou's native SwayPalette Bank 1 (bc + parentBone).
        // Because every remapped bone index equals (bc + originalParentBone), ANY engine path that copies
        // Bank 0 (0..bc-1) into Bank 1 (bc..2*bc-1), including Freeze(), PosePortrait(), Sway() early-return,
        // KO/ragdoll, and robots wearing shared pants, automatically produces the 100% exact vanilla rest pose.
        // Zero chance of stretched vertices under any state.
        public static int MapGluteBank1Bone(int parentBone, int boneCount, bool isLeftSide)
        {
            if (parentBone == DefaultPelvisBone || parentBone == DefaultLThighBone
                || parentBone == DefaultRThighBone || parentBone == DefaultSpineBone)
                return boneCount + parentBone;
            return -1;
        }

        public static int MapPecBank1Bone(int parentBone, int boneCount, bool isLeftSide)
        {
            if (parentBone == DefaultSpine1Bone || parentBone == DefaultSpine2Bone)
                return boneCount + parentBone;
            return -1;
        }

        // Subtle firm muscular pec tuning for male organic models ("not much", crisp recoil on sprint/slash/land)
        public static readonly SoftBodyTuning MalePecTuning = new(
            Omega: 32.0f, Zeta: 0.54f, Gain: 0.38f, GravitySag: 0.008f,
            MaxUp: 0.055f, MaxDown: 0.068f, MaxOutward: 0.045f, MaxInward: 0.022f,
            MaxProtrude: 0.055f, MaxCompress: 0.025f, RotShare: 0.35f, SquashShare: 0.012f);

        // Opt-in Male Anatomy physics (third-party anatomical male body meshes; OFF by default):
        // Centered lateral bounds (MaxOutward == MaxInward) keep roll symmetric during vertical hops while allowing full lateral swing.
        public static readonly SoftBodyTuning MalePartNormalTuning = new(
            Omega: 15.5f, Zeta: 0.30f, Gain: 1.05f, GravitySag: 0.085f,
            MaxUp: 0.24f, MaxDown: 0.28f, MaxOutward: 0.28f, MaxInward: 0.28f,
            MaxProtrude: 0.22f, MaxCompress: 0.14f, RotShare: 0.72f, SquashShare: 0.015f);

        public static readonly SoftBodyTuning MalePartWetNoodleBaseTuning = new(
            Omega: 9.5f, Zeta: 0.16f, Gain: 1.85f, GravitySag: 0.16f,
            MaxUp: 0.52f, MaxDown: 0.48f, MaxOutward: 0.65f, MaxInward: 0.65f,
            MaxProtrude: 0.46f, MaxCompress: 0.22f, RotShare: 0.82f, SquashShare: 0.030f);

        public static readonly SoftBodyTuning MalePartWetNoodleTipTuning = new(
            Omega: 7.2f, Zeta: 0.13f, Gain: 2.15f, GravitySag: 0.20f,
            MaxUp: 0.68f, MaxDown: 0.60f, MaxOutward: 0.85f, MaxInward: 0.85f,
            MaxProtrude: 0.58f, MaxCompress: 0.24f, RotShare: 0.84f, SquashShare: 0.040f);

        public static readonly Vector3 MalePartPivot = new(MidlineX, 8.72f, 0.56f);
        public static readonly Vector3 MalePartBaseLever = new(0.0f, -0.35f, 0.52f);
        public static readonly Vector3 MalePartTipLever = new(0.0f, -0.78f, 0.96f);

        // Measured bind pivots & levers (Kenshi units: 10 units = 1 meter)
        public static readonly Vector3 LBoobPivot = new(0.91f, 13.97f, 0.50f);
        public static readonly Vector3 RBoobPivot = new(-0.99f, 13.97f, 0.50f);
        public static readonly Vector3 LBoobLever = new(0.15f, 0.00f, 0.52f);
        public static readonly Vector3 RBoobLever = new(-0.12f, 0.00f, 0.52f);

        public static readonly Vector3 LGlutePivot = new(0.86f, 9.60f, -0.78f);
        public static readonly Vector3 RGlutePivot = new(-0.94f, 9.60f, -0.78f);
        public static readonly Vector3 LGluteLever = new(0.08f, -0.10f, -0.48f);
        public static readonly Vector3 RGluteLever = new(-0.04f, -0.10f, -0.48f);

        // Physics presets: (BoobTuning, AssTuning)
        public static void GetPreset(string name, out SoftBodyTuning boob, out SoftBodyTuning ass)
        {
            switch ((name ?? "lively").Trim().ToLowerInvariant())
            {
                case "subtle":
                    boob = new SoftBodyTuning(25f, 0.44f, 0.72f, 0.040f, 0.13f, 0.16f, 0.10f, 0.05f, 0.11f, 0.05f, 0.52f, 0.018f);
                    ass  = new SoftBodyTuning(27f, 0.48f, 0.68f, 0.025f, 0.10f, 0.12f, 0.08f, 0.03f, 0.10f, 0.04f, 0.44f, 0.016f);
                    break;
                case "realistic":
                    boob = new SoftBodyTuning(21f, 0.36f, 1.00f, 0.065f, 0.18f, 0.23f, 0.14f, 0.065f, 0.15f, 0.065f, 0.56f, 0.026f);
                    ass  = new SoftBodyTuning(23f, 0.40f, 0.95f, 0.040f, 0.14f, 0.17f, 0.11f, 0.045f, 0.14f, 0.055f, 0.48f, 0.022f);
                    break;
                case "anime":
                    boob = new SoftBodyTuning(16.5f, 0.22f, 1.55f, 0.095f, 0.28f, 0.35f, 0.22f, 0.090f, 0.24f, 0.085f, 0.62f, 0.042f);
                    ass  = new SoftBodyTuning(18.5f, 0.25f, 1.45f, 0.060f, 0.22f, 0.27f, 0.16f, 0.060f, 0.21f, 0.070f, 0.54f, 0.036f);
                    break;
                case "lively":
                default:
                    // Default: clearly visible, natural soft-tissue bounce at gameplay camera distances without clipping!
                    boob = new SoftBodyTuning(19.0f, 0.29f, 1.25f, 0.075f, 0.23f, 0.29f, 0.18f, 0.075f, 0.19f, 0.075f, 0.58f, 0.032f);
                    ass  = new SoftBodyTuning(21.0f, 0.33f, 1.18f, 0.048f, 0.18f, 0.22f, 0.14f, 0.050f, 0.17f, 0.065f, 0.50f, 0.028f);
                    break;
            }
        }

        public static float Smoothstep(float e0, float e1, float x)
        {
            if (MathF.Abs(e1 - e0) < 1e-6f) return x >= e1 ? 1f : 0f;
            float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Detect generated rig meshes created by LEAF (cloth, hair, cape, bead, sash, body-extra, and shifted rig copies)
        /// so TimeLight Bounce never overwrites LEAF's custom bone assignments.
        /// </summary>
        public static bool IsLeafGeneratedMesh(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Replace('\\', '/');
            int slash = p.LastIndexOf('/');
            string file = slash >= 0 ? p.Substring(slash + 1) : p;

            if (ContainsAny(p, "/cache/meitou/", "/rigfiles/"))
                return true;
            if (ContainsAny(file, ".leafbody.", ".leafglute.", ".leafhair.", ".hand.mesh", ".sash.mesh", "leaf_beads_"))
                return true;

            // LEAF shifted multi-garment copies end with ".at<digits>.mesh" (e.g. "poncho.at64.mesh")
            int atIdx = file.LastIndexOf(".at", StringComparison.OrdinalIgnoreCase);
            if (atIdx > 0 && file.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase))
            {
                int digitsStart = atIdx + 3;
                int digitsEnd = file.Length - 5;
                if (digitsEnd > digitsStart)
                {
                    bool allDigits = true;
                    for (int i = digitsStart; i < digitsEnd; i++)
                    {
                        if (file[i] < '0' || file[i] > '9') { allDigits = false; break; }
                    }
                    if (allDigits) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Classify a mesh path during PrepareMesh so robots, weapons, headgear, boots, gloves, backpacks,
        /// LEAF-generated meshes, and rigid plate leg armor are never deformed while ALL female bodies, organic male bodies, and soft clothing are rigged.
        /// </summary>
        public static BodyMeshKind ClassifyMesh(string path, bool worn, bool hasSway, bool isIcon, bool includeHivers)
        {
            if (isIcon || hasSway || string.IsNullOrEmpty(path)) return BodyMeshKind.Excluded;
            if (IsLeafGeneratedMesh(path)) return BodyMeshKind.Excluded;
            string p = path.Replace('\\', '/');
            int slash = p.LastIndexOf('/');
            string file = slash >= 0 ? p.Substring(slash + 1) : p;

            // Never touch Brutality generated overlays, wounds, gore decals, stumps, or detached limbs
            if (ContainsAny(p, "overlay", "scar", "bruise", "blood_trail", "wound_patch", "stump", "severed", "cap_", "kls_oral"))
                return BodyMeshKind.Excluded;

            // Never touch robots / skeletons / animals / non-humanoids
            if (ContainsAny(p, "/robot/", "skeleton_mk", "robot_", "robot.mesh", "robotic_", "prosthetic", "fishman", "whistler", "animal", "beak", "bonedog", "garru", "bull", "goat", "crab", "spider", "leviathan", "gorillo", "dog_fur", "gorilla_fur", "insect_spikes"))
                return BodyMeshKind.Excluded;

            // Never touch hair, beards, eyebrows, or head attachments
            if (ContainsAny(p, "/hair/", "haircut", "arkhair") || ContainsAny(file, "beard", "eyebrow"))
                return BodyMeshKind.Excluded;

            if (worn)
            {
                // Skip non-body gear (helmets, hats, masks, boots, sandals, shackles, weapons, backpacks, lanterns, hair, beards)
                if (ContainsAny(file, "helmet", "hat", "headgear", "mask", "hood", "turban", "bandana", "zukin", "jingasa", "tricorner",
                        "boot", "sandal", "shoe", "shackle", "backpack", "pack", "lantern", "weapon", "sword", "katana", "sabre",
                        "crossbow", "bolt", "quiver", "hair", "beard", "eyebrow", "horn", "glasses", "goggle", "earring"))
                    return BodyMeshKind.Excluded;

                // Skip rigid heavy metal plate leg armor (glute physics shouldn't bend solid steel tassets)
                if (ContainsAny(file, "legplate", "plate_leg", "samurai_leg", "crab_leg", "unholy_leg", "plated_leg"))
                    return BodyMeshKind.Excluded;

                return BodyMeshKind.WornCloth;
            }

            // Body meshes (!worn)
            if (ContainsAny(p, "stick_person", "hive_queen", "/stick_person/", "hiver"))
                return includeHivers ? BodyMeshKind.HiverBody : BodyMeshKind.Excluded;

            // Exclude detached limb meshes inside data/character/meshes/human/
            if (ContainsAny(file, "left_arm", "right_arm", "left_leg", "right_leg", "tough arm", "tough leg", "arm_l", "arm_r", "leg_l", "leg_r"))
                return BodyMeshKind.Excluded;

            if (ContainsAny(file, "female", "_f.mesh", "_f_"))
                return BodyMeshKind.OrganicFemaleBody;

            if (ContainsAny(file, "male", "_m.mesh", "_m_", "human_", "bone_"))
                return BodyMeshKind.OrganicMaleBody;

            // Modded or numeric cached body meshes (e.g. Brutality wounded body "2519.mesh"):
            // Geometry check inside BakeGluteWeights / BakeFallbackBoobWeights will verify organic glutes / breasts!
            return BodyMeshKind.OrganicMaleBody;
        }

        static bool ContainsAny(string haystack, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        /// <summary>
        /// Compute smooth anatomical glute softness weight g in [0, 0.94] and side (+1 = Left, -1 = Right, 0 = outside).
        /// Strictly requires posterior-facing normal and Pelvis/Thigh/Spine bone dominance (caller checks bones) so hands/arms are never touched.
        /// </summary>
        public static float EvaluateGluteWeight(Vector3 pos, Vector3 normal, bool isWornCloth, out int side)
        {
            side = 0;
            // Must sit in the pelvis/glute height band (Kenshi units: Pelvis bind Y=9.93, glute peak Y=9.50)
            if (pos.Y < 8.05f || pos.Y > 10.95f) return 0f;
            float dx = pos.X - MidlineX;
            float ax = MathF.Abs(dx);
            float maxAx = isWornCloth ? 2.20f : 1.98f;
            if (ax < 0.05f || ax > maxAx) return 0f;

            // Must sit behind the coronal midplane (posterior side, -Z)
            float zStart = isWornCloth ? -0.60f : -0.52f;
            if (pos.Z > zStart) return 0f;

            // Normal must face backward (-Z), preventing front crotch / front thigh bleed
            float nBack = Smoothstep(-0.06f, -0.46f, normal.Z);
            if (nBack <= 0.001f) return 0f;

            // Smooth midline cleft taper so left & right cheeks stay crisp and never cross over each other
            float cleft = Smoothstep(0.05f, 0.34f, ax);

            // Smooth vertical envelope (tapers cleanly to 0 at waist Y=10.9 and lower gluteal fold Y=8.05)
            float vy = (pos.Y - 9.48f) / 0.86f;
            float envY = MathF.Exp(-0.5f * vy * vy)
                       * Smoothstep(8.05f, 8.58f, pos.Y)
                       * (1f - Smoothstep(10.35f, 10.95f, pos.Y));

            // Smooth lateral Gaussian centered at each cheek peak (|x - Cx| = 0.94)
            float vx = (ax - 0.94f) / (isWornCloth ? 0.72f : 0.62f);
            float envX = MathF.Exp(-0.5f * vx * vx) * (1f - Smoothstep(maxAx - 0.40f, maxAx, ax));

            // Posterior depth ramp (furthest posterior vertices get strongest soft-tissue bounce)
            float depth = Smoothstep(zStart, isWornCloth ? -1.32f : -1.16f, pos.Z);

            float w = 0.94f * cleft * envY * envX * depth * nBack;
            if (w < 0.015f) return 0f;

            side = dx > 0f ? 1 : -1;
            return Math.Clamp(w, 0f, 0.94f);
        }

        /// <summary>
        /// Check if a mesh actually has organic glute geometry (rejects flat metal Skeleton chassis even when mesh arrives under numeric cache ID).
        /// </summary>
        public static bool HasOrganicGluteAsset(ReadOnlySpan<PackedVertexBone> verts, int boneCount)
        {
            if (verts.Length < 40 || boneCount <= DefaultRThighBone) return false;
            float minZ = 0f;
            int gluteCandidates = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                ref readonly var v = ref verts[i];
                if (v.Position.Y < 8.2f || v.Position.Y > 10.7f) continue;
                float ax = MathF.Abs(v.Position.X - MidlineX);
                if (ax < 0.15f || ax > 1.85f) continue;
                if (v.Position.Z > -0.60f || v.Normal.Z > -0.15f) continue;
                if (PelvisThighWeight(v.Bones, v.Weights, boneCount) < 0.70f) continue;
                gluteCandidates++;
                if (v.Position.Z < minZ) minZ = v.Position.Z;
            }
            // Organic Kenshi humanoids (human/Shek male & female) reach Z <= -1.60; pants reach Z <= -1.70.
            // Metal Skeleton_MkII only reaches Z = -1.12!
            return gluteCandidates >= 12 && minZ <= -1.26f;
        }

        /// <summary>Sum of vertex weights on Pelvis (1), L Thigh (2), R Thigh (7), and lower Spine (12).</summary>
        public static float PelvisThighWeight(uint packedBones, Vector4 weights, int boneCount)
        {
            float sum = 0f;
            for (int k = 0; k < 4; k++)
            {
                float w = weights[k];
                if (w <= 0f) continue;
                int b = (int)((packedBones >> (8 * k)) & 0xFFu);
                if (b >= boneCount) return -1f; // already remapped or out-of-range
                if (b == DefaultPelvisBone || b == DefaultLThighBone || b == DefaultRThighBone || b == DefaultSpineBone)
                    sum += w;
            }
            return sum;
        }

        /// <summary>
        /// Bake smooth Left/Right Glute virtual weights into Meitou's native SwayPalette Bank 1 (bc + 3..11).
        /// Preserves original bone blends bit-for-bit at rest while staying 100% immune to PaletteCount JIT-inlining.
        /// Returns number of glute vertices rigged.
        /// </summary>
        public static int BakeGluteWeights(Span<PackedVertexBone> verts, int boneCount, bool isWornCloth)
        {
            if (boneCount <= DefaultSpineBone || boneCount > MaxSupportedRigBones) return 0;
            if (!isWornCloth && !HasOrganicGluteAsset(verts, boneCount)) return 0;

            int rigged = 0;
            Span<int> bs = stackalloc int[4];
            Span<float> ws = stackalloc float[4];

            for (int i = 0; i < verts.Length; i++)
            {
                ref var v = ref verts[i];
                float g = EvaluateGluteWeight(v.Position, v.Normal, isWornCloth, out int side);
                if (g <= 0f || side == 0) continue;

                // Strictly verify vertex is weighted to Pelvis/Thigh/Spine (NEVER touch hanging arms/hands!)
                float ptW = PelvisThighWeight(v.Bones, v.Weights, boneCount);
                if (ptW < 0.70f) continue;

                int n = 0;
                for (int k = 0; k < 4; k++)
                {
                    float wk = v.Weights[k];
                    if (wk <= 1e-5f) continue;
                    int bk = (int)((v.Bones >> (8 * k)) & 0xFFu);
                    bool merged = false;
                    for (int m = 0; m < n; m++)
                    {
                        if (bs[m] == bk) { ws[m] += wk; merged = true; break; }
                    }
                    if (!merged && n < 4)
                    {
                        bs[n] = bk;
                        ws[n] = wk;
                        n++;
                    }
                }
                if (n == 0) continue;

                for (int a = 0; a < n - 1; a++)
                    for (int b = a + 1; b < n; b++)
                        if (ws[b] > ws[a])
                        {
                            (bs[a], bs[b]) = (bs[b], bs[a]);
                            (ws[a], ws[b]) = (ws[b], ws[a]);
                        }

                float sumW = 0f;
                for (int m = 0; m < n; m++) sumW += ws[m];
                if (sumW <= 1e-5f) continue;
                float invSum = 1f / sumW;
                for (int m = 0; m < n; m++) ws[m] *= invSum;

                bool isLeft = side > 0;
                int v0 = MapGluteBank1Bone(bs[0], boneCount, isLeft);
                if (v0 < 0) continue;

                uint newBones = 0u;
                Vector4 newWeights = Vector4.Zero;

                if (n == 1)
                {
                    newBones = (uint)bs[0] | ((uint)v0 << 8);
                    newWeights = new Vector4(1f - g, g, 0f, 0f);
                }
                else if (n == 2)
                {
                    int v1 = MapGluteBank1Bone(bs[1], boneCount, isLeft);
                    if (v1 >= 0)
                    {
                        newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16) | ((uint)v1 << 24);
                        newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1] * (1f - g), ws[1] * g);
                    }
                    else
                    {
                        newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16);
                        newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1], 0f);
                    }
                }
                else if (n == 3)
                {
                    newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16) | ((uint)bs[2] << 24);
                    newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1], ws[2]);
                }
                else
                {
                    if (g < 0.45f) continue;
                    newBones = (uint)v0 | ((uint)bs[1] << 8) | ((uint)bs[2] << 16) | ((uint)bs[3] << 24);
                    newWeights = new Vector4(ws[0], ws[1], ws[2], ws[3]);
                }

                v.Bones = newBones;
                v.Weights = newWeights;
                rigged++;
            }

            return rigged;
        }

        /// <summary>
        /// Fallback for third-party modded female body meshes that use female_skeleton (30 bones)
        /// but forgot to skin-weight vertices onto native L Boob [28] / R Boob [29].
        /// If the mesh already has native bone 28/29 weights (like vanilla human_female & bone_female), returns 0 untouched.
        /// </summary>
        public static int BakeFallbackBoobWeights(Span<PackedVertexBone> verts, int boneCount, bool isFemaleBodyHint)
        {
            if (!isFemaleBodyHint || boneCount <= DefaultRBoobBone) return 0;

            // Check if mesh already has native L Boob [28] or R Boob [29] weights
            for (int i = 0; i < verts.Length; i++)
            {
                uint b = verts[i].Bones;
                Vector4 w = verts[i].Weights;
                for (int k = 0; k < 4; k++)
                {
                    if (w[k] > 0.05f)
                    {
                        int idx = (int)((b >> (8 * k)) & 0xFFu);
                        if (idx == DefaultLBoobBone || idx == DefaultRBoobBone)
                            return 0; // Already natively rigged to L Boob / R Boob!
                    }
                }
            }

            // Verify actual female breast protrusion (front chest Z > +1.05) so flat male chests aren't falsely rigged
            float maxChestZ = 0f;
            for (int i = 0; i < verts.Length; i++)
            {
                var p = verts[i].Position;
                if (p.Y >= 13.0f && p.Y <= 14.9f && MathF.Abs(p.X - MidlineX) <= 1.7f && p.Z > maxChestZ)
                    maxChestZ = p.Z;
            }
            if (maxChestZ < 1.05f) return 0;

            int rigged = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                ref var v = ref verts[i];
                var p = v.Position;
                if (p.Y < 12.95f || p.Y > 14.95f || p.Z < 0.25f) continue;
                float dx = p.X - MidlineX;
                float ax = MathF.Abs(dx);
                if (ax < 0.08f || ax > 1.75f) continue;
                if (v.Normal.Z < -0.10f) continue;

                // Must be Spine1/Spine2 weighted (not arms/clavicles)
                float spW = 0f;
                for (int k = 0; k < 4; k++)
                {
                    if (v.Weights[k] <= 0f) continue;
                    int bk = (int)((v.Bones >> (8 * k)) & 0xFFu);
                    if (bk == DefaultSpine2Bone || bk == 13) spW += v.Weights[k];
                }
                if (spW < 0.65f) continue;

                float sideX = dx > 0f ? 1.02f : -1.02f;
                float rx = (dx - sideX) / 0.62f;
                float ry = (p.Y - 13.95f) / 0.68f;
                float g = 0.92f
                        * MathF.Exp(-0.5f * (rx * rx + ry * ry))
                        * Smoothstep(0.08f, 0.34f, ax)
                        * Smoothstep(0.25f, 0.78f, p.Z);
                if (g < 0.02f) continue;

                int boobBone = dx > 0f ? DefaultLBoobBone : DefaultRBoobBone;
                // Blend cleanly between Spine2 and native L/R Boob bone
                v.Bones = (uint)DefaultSpine2Bone | ((uint)boobBone << 8);
                v.Weights = new Vector4(1f - g, g, 0f, 0f);
                rigged++;
            }

            return rigged;
        }

        /// <summary>
        /// Bake subtle anatomical male chest pec weights into Meitou's native SwayPalette Bank 1 (bc + 0, 1, 2, 7).
        /// Zero overlap with glute slots (bc + 3..6, 8..11) and zero overlap with GearSway backpacks or KlsLipSync!
        /// </summary>
        public static int BakeMalePecWeights(Span<PackedVertexBone> verts, int boneCount, bool isMaleBody)
        {
            if (!isMaleBody || boneCount <= DefaultSpine2Bone || boneCount > MaxSupportedRigBones) return 0;

            // Never touch female bodies even if they arrive under a generic/numeric cache filename:
            // reject any mesh with chest-region bone 28/29 (L/R Boob) weights or pronounced female bust protrusion
            // (measured: vanilla male maxChestZ = 0.78, vanilla female maxChestZ = 1.43).
            float maxChestZ = 0f;
            for (int i = 0; i < verts.Length; i++)
            {
                var p = verts[i].Position;
                if (p.Y < 12.9f || p.Y > 15.0f || MathF.Abs(p.X - MidlineX) > 1.75f) continue;
                if (p.Z > maxChestZ) maxChestZ = p.Z;
                if (p.Z > 0.25f)
                {
                    uint b = verts[i].Bones;
                    Vector4 w = verts[i].Weights;
                    for (int k = 0; k < 4; k++)
                    {
                        if (w[k] > 0.05f)
                        {
                            int idx = (int)((b >> (8 * k)) & 0xFFu);
                            if (idx == DefaultLBoobBone || idx == DefaultRBoobBone)
                                return 0;
                        }
                    }
                }
            }
            if (maxChestZ >= 1.12f) return 0;

            int rigged = 0;
            Span<int> bs = stackalloc int[4];
            Span<float> ws = stackalloc float[4];

            for (int i = 0; i < verts.Length; i++)
            {
                ref var v = ref verts[i];
                var p = v.Position;
                if (p.Y < 12.85f || p.Y > 14.85f || p.Z < 0.12f || v.Normal.Z < 0.12f) continue;
                float dx = p.X - MidlineX;
                float ax = MathF.Abs(dx);
                if (ax < 0.08f || ax > 1.78f) continue;

                // Strictly Spine1 [13] / Spine2 [14] dominant (never arms/clavicles)
                float spW = 0f;
                int n = 0;
                bool outOfRange = false;
                for (int k = 0; k < 4; k++)
                {
                    float wk = v.Weights[k];
                    if (wk <= 1e-5f) continue;
                    int bk = (int)((v.Bones >> (8 * k)) & 0xFFu);
                    if (bk >= boneCount) { outOfRange = true; break; }
                    if (bk == DefaultSpine1Bone || bk == DefaultSpine2Bone) spW += wk;
                    bool merged = false;
                    for (int m = 0; m < n; m++) if (bs[m] == bk) { ws[m] += wk; merged = true; break; }
                    if (!merged && n < 4) { bs[n] = bk; ws[n] = wk; n++; }
                }
                if (outOfRange || spW < 0.65f || n == 0) continue;

                float cleft = Smoothstep(0.08f, 0.36f, ax);
                float vy = (p.Y - 13.82f) / 0.58f;
                float envY = MathF.Exp(-0.5f * vy * vy) * Smoothstep(12.85f, 13.25f, p.Y) * (1f - Smoothstep(14.45f, 14.85f, p.Y));
                float vx = (ax - 0.92f) / 0.58f;
                float envX = MathF.Exp(-0.5f * vx * vx) * (1f - Smoothstep(1.45f, 1.78f, ax));
                float depth = Smoothstep(0.12f, 0.52f, p.Z);
                float nf = Smoothstep(0.12f, 0.48f, v.Normal.Z);
                float g = 0.86f * cleft * envY * envX * depth * nf;
                if (g < 0.02f) continue;

                for (int a = 0; a < n - 1; a++)
                    for (int b = a + 1; b < n; b++)
                        if (ws[b] > ws[a]) { (bs[a], bs[b]) = (bs[b], bs[a]); (ws[a], ws[b]) = (ws[b], ws[a]); }

                float sumW = 0f;
                for (int m = 0; m < n; m++) sumW += ws[m];
                if (sumW <= 1e-5f) continue;
                for (int m = 0; m < n; m++) ws[m] /= sumW;

                bool isLeft = dx > 0f;
                int v0 = MapPecBank1Bone(bs[0], boneCount, isLeft);
                if (v0 < 0) continue;

                uint newBones = 0u;
                Vector4 newWeights = Vector4.Zero;
                if (n == 1)
                {
                    newBones = (uint)bs[0] | ((uint)v0 << 8);
                    newWeights = new Vector4(1f - g, g, 0f, 0f);
                }
                else if (n == 2)
                {
                    int v1 = MapPecBank1Bone(bs[1], boneCount, isLeft);
                    if (v1 >= 0)
                    {
                        newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16) | ((uint)v1 << 24);
                        newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1] * (1f - g), ws[1] * g);
                    }
                    else
                    {
                        newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16);
                        newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1], 0f);
                    }
                }
                else if (n == 3)
                {
                    newBones = (uint)bs[0] | ((uint)v0 << 8) | ((uint)bs[1] << 16) | ((uint)bs[2] << 24);
                    newWeights = new Vector4(ws[0] * (1f - g), ws[0] * g, ws[1], ws[2]);
                }
                else
                {
                    if (g < 0.45f) continue;
                    newBones = (uint)v0 | ((uint)bs[1] << 8) | ((uint)bs[2] << 16) | ((uint)bs[3] << 24);
                    newWeights = new Vector4(ws[0], ws[1], ws[2], ws[3]);
                }
                v.Bones = newBones;
                v.Weights = newWeights;
                rigged++;
            }

            return rigged;
        }

        /// <summary>
        /// Detect protruding front-pelvis geometry on third-party anatomical male body meshes and bake
        /// 2-link pendulum weights onto Bank 1 slots (bc + 23 base, bc + 24 tip), parented smoothly to Pelvis [1].
        /// Returns 0 on vanilla underwear-clad male bodies (measured maxFrontZ = 0.651) and rejects female meshes.
        /// </summary>
        public static int BakeMalePartWeights(Span<PackedVertexBone> verts, int boneCount, bool isMaleBody)
        {
            if (!isMaleBody || boneCount <= RawSlotMalePartTip || boneCount > MaxSupportedRigBones) return 0;

            // Reject female bodies even under generic/numeric cache filenames
            float maxChestZ = 0f;
            for (int i = 0; i < verts.Length; i++)
            {
                var p = verts[i].Position;
                if (p.Y < 12.9f || p.Y > 15.0f || MathF.Abs(p.X - MidlineX) > 1.75f) continue;
                if (p.Z > maxChestZ) maxChestZ = p.Z;
                if (p.Z > 0.25f)
                {
                    uint b = verts[i].Bones;
                    Vector4 w = verts[i].Weights;
                    for (int k = 0; k < 4; k++)
                    {
                        if (w[k] > 0.05f)
                        {
                            int idx = (int)((b >> (8 * k)) & 0xFFu);
                            if (idx == DefaultLBoobBone || idx == DefaultRBoobBone)
                                return 0;
                        }
                    }
                }
            }
            if (maxChestZ >= 1.12f) return 0;

            // Inspect front pelvis vertices for anatomical protrusion beyond vanilla male shorts (maxFrontZ = 0.651)
            float maxFrontZ = 0f;
            int protruding = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                ref readonly var v = ref verts[i];
                var p = v.Position;
                if (p.Y < 6.0f || p.Y > 9.8f || MathF.Abs(p.X - MidlineX) > 0.68f || p.Z <= 0.20f) continue;
                if (PelvisThighWeight(v.Bones, v.Weights, boneCount) < 0.60f) continue;
                if (p.Z > maxFrontZ) maxFrontZ = p.Z;
                if (p.Z > 0.76f) protruding++;
            }
            if (maxFrontZ < 0.84f || protruding < 12) return 0;

            float zSpan = MathF.Max(maxFrontZ - 0.62f, 0.35f);
            int slotBase = boneCount + RawSlotMalePartBase;
            int slotTip = boneCount + RawSlotMalePartTip;
            int rigged = 0;

            for (int i = 0; i < verts.Length; i++)
            {
                ref var v = ref verts[i];
                var p = v.Position;
                if (p.Y < 5.8f || p.Y > 9.75f) continue;
                float ax = MathF.Abs(p.X - MidlineX);
                if (ax > 0.68f || p.Z <= 0.62f || v.Normal.Z < -0.35f) continue;
                if (PelvisThighWeight(v.Bones, v.Weights, boneCount) < 0.60f) continue;

                float t = Math.Clamp((p.Z - 0.62f) / zSpan, 0f, 1f);
                if (p.Y < 8.4f)
                    t = Math.Clamp(t + Math.Clamp((8.4f - p.Y) * 0.14f, 0f, 0.28f), 0f, 1f);

                float g = 0.96f * Smoothstep(0.05f, 0.45f, t) * (1f - Smoothstep(0.42f, 0.68f, ax));
                if (g < 0.02f) continue;

                float tipShare = Smoothstep(0.28f, 0.88f, t);
                float wTip = g * tipShare;
                float wBase = g * (1f - tipShare);
                float wRoot = 1f - g;
                float sum = wRoot + wBase + wTip;
                if (sum <= 1e-5f) continue;
                float inv = 1f / sum;

                v.Bones = (uint)DefaultPelvisBone | ((uint)slotBase << 8) | ((uint)slotTip << 16);
                v.Weights = new Vector4(wRoot * inv, wBase * inv, wTip * inv, 0f);
                rigged++;
            }

            return rigged;
        }

        /// <summary>
        /// Build an optional anatomical size scale matrix around MalePartPivot (1.0 = identity).
        /// </summary>
        public static Matrix4x4 BuildMalePartSizeMatrix(Vector3 bindPivot, float sizeScale)
        {
            float grow = Math.Clamp(sizeScale, 0.60f, 2.20f) - 1f;
            if (MathF.Abs(grow) < 1e-4f) return Matrix4x4.Identity;
            float sxy = 1f + grow * 0.42f;
            float sz = 1f + grow * 0.90f;
            float dz = grow * 0.12f;
            float dy = -MathF.Max(0f, grow) * 0.08f;
            return Matrix4x4.CreateTranslation(-bindPivot)
                 * Matrix4x4.CreateScale(sxy, sxy, sz)
                 * Matrix4x4.CreateTranslation(bindPivot + new Vector3(0f, dy, dz));
        }

        /// <summary>
        /// Build an optional uniform/anatomical size-boost matrix around bindPivot (1.0 = identity/vanilla).
        /// </summary>
        public static Matrix4x4 BuildSizeMatrix(Vector3 bindPivot, float sizeScale, bool facesForward, bool isPec)
        {
            float grow = Math.Clamp(sizeScale, 0.55f, 2.40f) - 1f;
            if (MathF.Abs(grow) < 1e-4f) return Matrix4x4.Identity;
            float sx, sy, sz, dz, dy;
            if (facesForward)
            {
                float m = isPec ? 0.34f : 0.52f;
                sx = 1f + grow * m * 0.85f;
                sy = 1f + grow * m * 0.90f;
                sz = 1f + grow * m * 1.35f;
                dz = grow * (isPec ? 0.14f : 0.24f);
                dy = -MathF.Max(0f, grow) * (isPec ? 0.02f : 0.12f);
            }
            else
            {
                sx = 1f + grow * 0.36f;
                sy = 1f + grow * 0.32f;
                sz = 1f + grow * 0.65f;
                dz = -grow * 0.36f;
                dy = -MathF.Max(0f, grow) * 0.06f;
            }
            return Matrix4x4.CreateTranslation(-bindPivot)
                 * Matrix4x4.CreateScale(sx, sy, sz)
                 * Matrix4x4.CreateTranslation(bindPivot + new Vector3(0f, dy, dz));
        }
        public static bool ExtractBasis(in Matrix4x4 m, out Vector3 right, out Vector3 up, out Vector3 forward, out float scale)
        {
            Vector3 rx = new(m.M11, m.M12, m.M13);
            Vector3 ry = new(m.M21, m.M22, m.M23);
            Vector3 rz = new(m.M31, m.M32, m.M33);
            float lx = rx.Length(), ly = ry.Length(), lz = rz.Length();
            if (!float.IsFinite(lx) || !float.IsFinite(ly) || !float.IsFinite(lz) || lx < 1e-4f || ly < 1e-4f || lz < 1e-4f)
            {
                right = Vector3.UnitX; up = Vector3.UnitY; forward = Vector3.UnitZ; scale = 1f;
                return false;
            }
            scale = (lx + ly + lz) * (1f / 3f);
            right = rx / lx;
            up = ry / ly;
            forward = rz / lz;
            return true;
        }

        /// <summary>
        /// Step a 120 Hz sub-stepped second-order damped spring-mass soft-body oscillator in world space
        /// and return the bind-space local delta Matrix4x4 (rotation around pivot + translation + subtle squash).
        /// </summary>
        /// <param name="state">Persistent spring state for this breast or glute cheek.</param>
        /// <param name="boneToWorld">Live boneToWorld = state.Bones[anchorBone] * l.World.</param>
        /// <param name="bindPivot">Anatomical root pivot in bind space (e.g. LBoobPivot or LGlutePivot).</param>
        /// <param name="bindLever">Vector from pivot to mass center in bind space (+Z for breasts, -Z for glutes).</param>
        /// <param name="isLeftSide">True for left (+X), false for right (-X) to apply asymmetric inward/outward clamp.</param>
        /// <param name="facesForward">True for breasts (+Z), false for glutes (-Z).</param>
        /// <param name="dt">Elapsed game-time seconds (0 = paused, freezes cleanly in place).</param>
        /// <param name="tuning">Spring frequency, damping, limits, gravity.</param>
        /// <param name="gainMul">User gain * armor stiffness multiplier (0..3).</param>
        /// <param name="massScale">Slider-driven volume scale (1.0 = default; >1 = fuller/heavier/deeper bounce).</param>
        /// <param name="gravityMul">User gravity multiplier.</param>
        /// <param name="extraImpulseLocal">Optional extra local acceleration impulse (e.g. breathing or stride kick).</param>
        /// <param name="snap">True on first frame or teleport.</param>
        public static Matrix4x4 StepSoftBody(
            ref SoftBodySpringState state,
            in Matrix4x4 boneToWorld,
            Vector3 bindPivot,
            Vector3 bindLever,
            bool isLeftSide,
            bool facesForward,
            float dt,
            in SoftBodyTuning tuning,
            float gainMul,
            float massScale,
            float gravityMul,
            Vector3 extraImpulseLocal,
            bool snap)
        {
            if (gainMul <= 0.001f || !IsFinite(boneToWorld.Translation) || !IsFinite(extraImpulseLocal)
                || !ExtractBasis(in boneToWorld, out var right, out var up, out var forward, out float worldScale))
            {
                state.Valid = false;
                state.LastLocalDisp = Vector3.Zero;
                return Matrix4x4.Identity;
            }

            Vector3 anchorWorld = Vector3.Transform(bindPivot, boneToWorld);
            Vector3 restWorld = Vector3.Transform(bindPivot + bindLever, boneToWorld);
            float leverLen = MathF.Max(bindLever.Length() * worldScale, 0.10f);

            // Mass scaling from body sliders: fuller tissue has lower resonant frequency & slightly lower damping ratio
            float clampedMass = Math.Clamp(massScale, 0.55f, 2.20f);
            float invSqrtMass = 1f / MathF.Sqrt(clampedMass);
            float omega = Math.Clamp(tuning.Omega * invSqrtMass, 8f, 45f);
            float zeta = Math.Clamp(tuning.Zeta * MathF.Pow(clampedMass, -0.22f), 0.14f, 0.95f);
            float k = omega * omega;
            float c = 2f * zeta * omega;

            float effGain = Math.Clamp(tuning.Gain * gainMul * MathF.Pow(clampedMass, 0.35f), 0f, 3.0f);
            float gravMag = tuning.GravitySag * gravityMul * worldScale * Math.Clamp(effGain, 0f, 1.8f);

            // World-space gravity pulls strictly along -Y, projected smoothly so standing/leaning/ragdoll all sag accurately
            Vector3 targetWorld = restWorld - new Vector3(0f, gravMag, 0f);
            if (extraImpulseLocal.LengthSquared() > 1e-10f)
            {
                targetWorld += (right * extraImpulseLocal.X + up * extraImpulseLocal.Y + forward * extraImpulseLocal.Z) * worldScale;
            }

            // Reset cleanly on first frame, snap/teleport, non-finite state, or huge single-frame warp
            bool badDt = !float.IsFinite(dt) || dt < 0f || dt > 0.25f;
            float jumpDistSq = state.Valid ? Vector3.DistanceSquared(anchorWorld, state.PrevAnchor) : 0f;
            if (!state.Valid || snap || badDt || !IsFinite(state.WorldPos) || !IsFinite(state.WorldVel) || jumpDistSq > 144f * worldScale * worldScale)
            {
                state.WorldPos = targetWorld;
                state.WorldVel = Vector3.Zero;
                state.PrevTarget = targetWorld;
                state.PrevAnchor = anchorWorld;
                state.Valid = true;
                return BuildDeltaMatrix(ref state, restWorld, right, up, forward, worldScale, bindPivot, bindLever, isLeftSide, facesForward, in tuning, effGain);
            }

            if (dt > 1e-6f)
            {
                const float MaxSubStep = 1f / 120f;
                int steps = Math.Clamp((int)MathF.Ceiling(dt / MaxSubStep), 1, 24);
                float h = dt / steps;

                // Anchor velocity (smoothed slightly by clamping extreme animation single-frame pops)
                Vector3 targetVel = (targetWorld - state.PrevTarget) / dt;
                float maxAnchorSpeed = 95f * worldScale;
                float tvLen = targetVel.Length();
                if (tvLen > maxAnchorSpeed)
                    targetVel *= maxAnchorSpeed / tvLen;

                // Soft inertial amplification: slightly boost acceleration response relative to targetVel
                // so quick footsteps and turns visibly excite the spring
                float maxR = 0.85f * leverLen * Math.Clamp(effGain, 0.5f, 2.0f);
                Vector3 prevT = state.PrevTarget;
                for (int s = 1; s <= steps; s++)
                {
                    float frac = (float)s / steps;
                    Vector3 subTarget = Vector3.Lerp(prevT, targetWorld, frac);
                    Vector3 acc = k * (subTarget - state.WorldPos) + c * (targetVel - state.WorldVel);
                    state.WorldVel += acc * h;
                    state.WorldPos += state.WorldVel * h;

                    // Hard safety sphere inside sub-step so extreme ragdoll flings can never diverge
                    Vector3 rel = state.WorldPos - subTarget;
                    float r2 = rel.LengthSquared();
                    if (r2 > maxR * maxR)
                    {
                        float r = MathF.Sqrt(r2);
                        Vector3 dir = rel / r;
                        state.WorldPos = subTarget + dir * maxR;
                        float outV = Vector3.Dot(state.WorldVel - targetVel, dir);
                        if (outV > 0f) state.WorldVel -= dir * (outV * 1.15f);
                    }
                }

                state.PrevTarget = targetWorld;
                state.PrevAnchor = anchorWorld;
            }

            return BuildDeltaMatrix(ref state, restWorld, right, up, forward, worldScale, bindPivot, bindLever, isLeftSide, facesForward, in tuning, effGain);
        }

        static Matrix4x4 BuildDeltaMatrix(
            ref SoftBodySpringState state,
            Vector3 restWorld,
            Vector3 right, Vector3 up, Vector3 forward,
            float worldScale,
            Vector3 bindPivot,
            Vector3 bindLever,
            bool isLeftSide,
            bool facesForward,
            in SoftBodyTuning tuning,
            float effGain)
        {
            Vector3 dWorld = state.WorldPos - restWorld;
            float invScale = 1f / MathF.Max(worldScale, 1e-4f);

            // Project world displacement into bind-space local axes (+X left, +Y up, +Z forward)
            float lx = Vector3.Dot(dWorld, right) * invScale * effGain;
            float ly = Vector3.Dot(dWorld, up) * invScale * effGain;
            float lz = Vector3.Dot(dWorld, forward) * invScale * effGain;

            // Asymmetric anatomical soft-tissue clamp (never cross midline or sink into ribcage/pelvis!)
            float limitScale = Math.Clamp(effGain, 0.25f, 2.2f);
            float maxL = (isLeftSide ? tuning.MaxOutward : tuning.MaxInward) * limitScale;
            float maxR = (isLeftSide ? tuning.MaxInward : tuning.MaxOutward) * limitScale;
            float maxU = tuning.MaxUp * limitScale;
            float maxD = tuning.MaxDown * limitScale;
            float maxPosZ = (facesForward ? tuning.MaxProtrude : tuning.MaxCompress) * limitScale;
            float maxNegZ = (facesForward ? tuning.MaxCompress : tuning.MaxProtrude) * limitScale;

            // Soft tanh saturation so motion decelerates smoothly into anatomical bounds rather than hitting a hard wall
            lx = lx >= 0f ? SoftClampPos(lx, maxL) : -SoftClampPos(-lx, maxR);
            ly = ly >= 0f ? SoftClampPos(ly, maxU) : -SoftClampPos(-ly, maxD);
            lz = lz >= 0f ? SoftClampPos(lz, maxPosZ) : -SoftClampPos(-lz, maxNegZ);

            state.LastLocalDisp = new Vector3(lx, ly, lz);

            if (lx * lx + ly * ly + lz * lz < 1e-10f)
                return Matrix4x4.Identity;

            // Split displacement into pendulum tilt rotation (rotates normals/lighting!) + linear soft shift
            float leverZ = MathF.Max(MathF.Abs(bindLever.Z), 0.35f);
            float rotShare = Math.Clamp(tuning.RotShare, 0f, 0.85f);
            float linShare = 1f - rotShare;

            // Verify right-handed signs:
            // Forward-facing (+Z): +pitch around +X tilts +Z toward -Y (down); +yaw around +Y swings +Z toward +X (left).
            // Rear-facing (-Z):    -pitch around +X tilts -Z toward -Y (down); -yaw around +Y swings -Z toward +X (left).
            float sign = facesForward ? 1f : -1f;
            float pitch = Math.Clamp(sign * (-ly * rotShare / leverZ), -0.42f, 0.42f);
            float yaw   = Math.Clamp(sign * ( lx * rotShare / leverZ), -0.35f, 0.35f);
            bool isCentered = MathF.Abs(tuning.MaxOutward - tuning.MaxInward) < 1e-4f;
            float roll  = isCentered ? 0f : Math.Clamp((isLeftSide ? 1f : -1f) * ly * 0.14f, -0.15f, 0.15f);

            // Subtle volume-preserving squash & stretch
            float sq = Math.Clamp(-ly * tuning.SquashShare / MathF.Max(maxD, 0.05f), -0.055f, 0.055f);
            float sy = 1f - sq;
            float sxz = 1f + sq * 0.48f;

            Vector3 shift = new(lx * linShare, ly * linShare, lz);

            // Row-vector order: v_out = v_bind * T(-pivot) * S * R * T(pivot + shift)
            return Matrix4x4.CreateTranslation(-bindPivot)
                 * Matrix4x4.CreateScale(sxz, sy, sxz)
                 * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll)
                 * Matrix4x4.CreateTranslation(bindPivot + shift);
        }

        static float SoftClampPos(float v, float maxVal)
        {
            if (maxVal <= 1e-5f || v <= 0f) return 0f;
            return maxVal * MathF.Tanh(v / maxVal);
        }

        // Only call for a body whose uploaded vertices reference these two virtual slots.
        public static void RestMalePart(Span<Matrix4x4> bones, int boneCount)
        {
            if (boneCount <= RawSlotMalePartTip || boneCount > MaxSupportedRigBones || bones.Length < 2 * boneCount) return;
            bones[boneCount + RawSlotMalePartBase] = bones[DefaultPelvisBone];
            bones[boneCount + RawSlotMalePartTip] = bones[DefaultPelvisBone];
        }

        static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

        /// <summary>
        /// Estimate armor stiffness multiplier (1.0 = bare/cloth, ~0.55 = leather/chain, ~0.18 = heavy rigid plate)
        /// from a part's label and material metal flags.
        /// </summary>
        public static float EstimatePartStiffness(string label, bool isArmourMetal, bool forChest)
        {
            if (string.IsNullOrEmpty(label)) return 1f;
            string s = label.ToLowerInvariant();

            // Check if this part even covers the region we care about
            bool isLeg = s.Contains("pant") || s.Contains("leg") || s.Contains("short") || s.Contains("skirt")
                      || s.Contains("kilt") || s.Contains("trouser") || s.Contains("hakama") || s.Contains("bottom") || s.Contains("loin");
            bool isChest = s.Contains("armour") || s.Contains("armor") || s.Contains("shirt") || s.Contains("vest")
                        || s.Contains("coat") || s.Contains("jacket") || s.Contains("tunic") || s.Contains("plate")
                        || s.Contains("chest") || s.Contains("top") || s.Contains("gi") || s.Contains("robe")
                        || s.Contains("rag") || s.Contains("cloth") || s.Contains("chain") || s.Contains("hauberk");

            // Generic labels such as "ARMOUR Samurai Legplates" must not damp the chest.
            if (forChest && (!isChest || (isLeg && !s.Contains("robe") && !s.Contains("coat")))) return 1f;
            if (!forChest && !isLeg && !s.Contains("robe") && !s.Contains("coat")) return 1f;

            // Rigid heavy plate armor
            if (s.Contains("unholy") || s.Contains("samurai armour") || s.Contains("samurai legplate")
                || s.Contains("crab armour") || s.Contains("holy chest") || s.Contains("plate jacket")
                || s.Contains("heart protector") || s.Contains("armoured plate") || s.Contains("legplate"))
                return 0.35f;

            if (isArmourMetal && (s.Contains("plate") || s.Contains("iron") || s.Contains("steel") || s.Contains("metal")))
                return 0.42f;

            // Medium armor (chainmail, leather, mercenary plate, drifter leather)
            if (s.Contains("chain") || s.Contains("mail") || s.Contains("leather") || s.Contains("studded")
                || s.Contains("mercenary") || s.Contains("heart") || s.Contains("plated"))
                return 0.72f;

            // Light cloth / rags / shirts / gi / robes / shorts / pants
            return 0.96f;
        }
    }
}

