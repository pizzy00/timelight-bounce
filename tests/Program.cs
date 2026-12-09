// TimeLight Bounce: deterministic unit tests and optional real Kenshi .mesh verification.
// Pass a folder of extracted Kenshi .mesh files as args[0] or via TIMELIGHT_TEST_MESHES to run real-mesh checks.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using TimeLightBounce;

int pass = 0, fail = 0;

void Check(bool cond, string name, string detail = "")
{
    if (cond) { pass++; Console.WriteLine($"  [PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})")); }
    else { fail++; Console.WriteLine($"  [FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})")); }
}

Console.WriteLine("=== 1. Mesh Classifier Tests ===");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/human/human_female.mesh", false, false, false, false) == BodyMeshKind.OrganicFemaleBody, "human_female -> OrganicFemaleBody");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/bone/bone_female.mesh", false, false, false, false) == BodyMeshKind.OrganicFemaleBody, "bone_female -> OrganicFemaleBody");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/human/human_male.mesh", false, false, false, false) == BodyMeshKind.OrganicMaleBody, "human_male -> OrganicMaleBody");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/bone/bone_male.mesh", false, false, false, false) == BodyMeshKind.OrganicMaleBody, "bone_male -> OrganicMaleBody");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/robot/Skeleton_MkII.mesh", false, false, false, false) == BodyMeshKind.Excluded, "Skeleton_MkII -> Excluded");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/stick_person/Stick_person.mesh", false, false, false, false) == BodyMeshKind.Excluded, "Stick_person (hivers off) -> Excluded");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/stick_person/Stick_person.mesh", false, false, false, true) == BodyMeshKind.HiverBody, "Stick_person (hivers on) -> HiverBody");
Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/RagArmoured_Bottom_F.mesh", true, false, false, false) == BodyMeshKind.WornCloth, "RagArmoured_Bottom_F -> WornCloth");
Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/halfpants_m.mesh", true, false, false, false) == BodyMeshKind.WornCloth, "halfpants_m -> WornCloth");
Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/helmet_05hooded_F.mesh", true, false, false, false) == BodyMeshKind.Excluded, "helmet -> Excluded");
Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/wooden_backpack_f.mesh", true, true, false, false) == BodyMeshKind.Excluded, "backpack (hasSway) -> Excluded");
Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/samurai_legplates_f.mesh", true, false, false, false) == BodyMeshKind.Excluded, "samurai_legplates -> Excluded");
Check(BodyPhysicsMath.ClassifyMesh("data/character/meshes/human/human_female.mesh", false, false, true, false) == BodyMeshKind.Excluded, "icon -> Excluded");

Console.WriteLine("\n=== 2. Rotation & Displacement Directionality Tests ===");
BodyPhysicsMath.GetPreset("lively", out var boobT, out var assT);
{
    SoftBodySpringState st = default;
    var bone0 = Matrix4x4.Identity;
    BodyPhysicsMath.StepSoftBody(ref st, in bone0, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
        true, true, 0f, in boobT, 1f, 1f, 0f, Vector3.Zero, true);
    var boneUp = Matrix4x4.CreateTranslation(0f, 0.45f, 0f);
    var dMat = BodyPhysicsMath.StepSoftBody(ref st, in boneUp, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
        true, true, 1f / 60f, in boobT, 1f, 1f, 0f, Vector3.Zero, false);
    var tipIn = BodyPhysicsMath.LBoobPivot + new Vector3(0f, 0f, 0.55f);
    var tipOut = Vector3.Transform(tipIn, dMat);
    Check(tipOut.Y < tipIn.Y - 0.01f, "Breast upward jump -> tip lags DOWN", $"dy={tipOut.Y - tipIn.Y:+0.0000}");

    SoftBodySpringState st2 = default;
    BodyPhysicsMath.StepSoftBody(ref st2, in bone0, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
        true, true, 0f, in boobT, 1f, 1f, 0f, Vector3.Zero, true);
    var boneLeft = Matrix4x4.CreateTranslation(0.45f, 0f, 0f);
    var dMat2 = BodyPhysicsMath.StepSoftBody(ref st2, in boneLeft, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
        true, true, 1f / 60f, in boobT, 1f, 1f, 0f, Vector3.Zero, false);
    var tipOut2 = Vector3.Transform(tipIn, dMat2);
    Check(tipOut2.X < tipIn.X - 0.005f, "Breast leftward jump -> tip lags RIGHT", $"dx={tipOut2.X - tipIn.X:+0.0000}");

    SoftBodySpringState gst = default;
    BodyPhysicsMath.StepSoftBody(ref gst, in bone0, BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever,
        true, false, 0f, in assT, 1f, 1f, 0f, Vector3.Zero, true);
    var gMat = BodyPhysicsMath.StepSoftBody(ref gst, in boneUp, BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever,
        true, false, 1f / 60f, in assT, 1f, 1f, 0f, Vector3.Zero, false);
    var gTipIn = BodyPhysicsMath.LGlutePivot + new Vector3(0f, 0f, -0.55f);
    var gTipOut = Vector3.Transform(gTipIn, gMat);
    Check(gTipOut.Y < gTipIn.Y - 0.01f, "Glute upward jump -> cheek lags DOWN", $"dy={gTipOut.Y - gTipIn.Y:+0.0000}");

    SoftBodySpringState gst2 = default;
    BodyPhysicsMath.StepSoftBody(ref gst2, in bone0, BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever,
        true, false, 0f, in assT, 1f, 1f, 0f, Vector3.Zero, true);
    var gMat2 = BodyPhysicsMath.StepSoftBody(ref gst2, in boneLeft, BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever,
        true, false, 1f / 60f, in assT, 1f, 1f, 0f, Vector3.Zero, false);
    var gTipOut2 = Vector3.Transform(gTipIn, gMat2);
    Check(gTipOut2.X < gTipIn.X - 0.005f, "Glute leftward jump -> cheek lags RIGHT", $"dx={gTipOut2.X - gTipIn.X:+0.0000}");
}

Console.WriteLine("\n=== 3. Stability, Pause, Teleport, Mass Scaling & Armor Damping Tests ===");
{
    SoftBodySpringState st = default;
    bool allFinite = true;
    float maxDisp = 0f;
    for (int f = 0; f < 10000; f++)
    {
        float t = f / 60f;
        float dt = (f % 200 == 0) ? 0f : ((f % 150 == 1) ? 0.05f : 1f / 60f);
        float px = (f == 5000) ? 900f : MathF.Sin(t * 1.4f) * 30f;
        float py = MathF.Sin(t * 11.0f) * 0.55f;
        float yaw = t * 2.1f;
        var world = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(px, py, t * 22f);
        var m = BodyPhysicsMath.StepSoftBody(ref st, in world, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
            true, true, dt, in boobT, 1.2f, 1.3f, 1.0f, Vector3.Zero, snap: false);
        if (!IsMatFinite(m)) { allFinite = false; break; }
        maxDisp = MathF.Max(maxDisp, st.LastLocalDisp.Length());
    }
    Check(allFinite, "10,000-frame sprint + spin + pause + teleport all finite");
    Check(maxDisp > 0.05f && maxDisp < 0.70f, "Displacement lively and strictly bounded", $"maxDisp={maxDisp:0.000}");

    float RunStepAmp(float mass)
    {
        SoftBodySpringState s = default;
        float peak = 0f;
        for (int f = 0; f < 180; f++)
        {
            float t = f / 60f;
            var w = Matrix4x4.CreateTranslation(0f, MathF.Sin(t * 10f) * 0.45f, 0f);
            BodyPhysicsMath.StepSoftBody(ref s, in w, BodyPhysicsMath.LBoobPivot, BodyPhysicsMath.LBoobLever,
                true, true, 1f / 60f, in boobT, 1f, mass, 1f, Vector3.Zero, f == 0);
            peak = MathF.Max(peak, MathF.Abs(s.LastLocalDisp.Y));
        }
        return peak;
    }
    float smallAmp = RunStepAmp(0.70f);
    float bigAmp = RunStepAmp(1.60f);
    Check(bigAmp > smallAmp * 1.25f, "Fuller body slider bounces deeper than smaller slider", $"small={smallAmp:0.000} big={bigAmp:0.000}");

    float cloth = BodyPhysicsMath.EstimatePartStiffness("Armour 'Assassin's Rags'", false, true);
    float leather = BodyPhysicsMath.EstimatePartStiffness("Armour 'Drifter's Leather Jacket'", false, true);
    float plate = BodyPhysicsMath.EstimatePartStiffness("Armour 'Samurai Armour'", true, true);
    Check(cloth > leather && leather > plate && plate <= 0.45f, "Armor stiffness ordering cloth > leather > plate",
        $"cloth={cloth:0.00} leather={leather:0.00} plate={plate:0.00}");

    var szM = BodyPhysicsMath.BuildSizeMatrix(BodyPhysicsMath.LBoobPivot, 1.5f, true, false);
    var ptOut = Vector3.Transform(BodyPhysicsMath.LBoobPivot + new Vector3(0f, 0f, 0.5f), szM);
    Check(ptOut.Z > BodyPhysicsMath.LBoobPivot.Z + 0.65f, "BuildSizeMatrix inflates forward cleanly", $"dz={ptOut.Z - (BodyPhysicsMath.LBoobPivot.Z + 0.5f):+0.000}");
}

string meshDir = args.Length > 0 ? args[0] : (Environment.GetEnvironmentVariable("TIMELIGHT_TEST_MESHES") ?? "");
if (!string.IsNullOrEmpty(meshDir) && Directory.Exists(meshDir))
{
    Console.WriteLine("\n=== 4. REAL KENSHI .MESH VERIFICATION ===");
    void VerifyRealMesh(string file, bool worn, bool expectGlutes, bool expectFallbackBoob, bool stripBoobsFirst = false)
    {
        string full = Path.Combine(meshDir, file);
        if (!File.Exists(full)) { Console.WriteLine($"  [SKIP] missing {file}"); return; }
        var verts = LoadOgreMeshVerts(full);
        var origCopy = (PackedVertexBone[])verts.Clone();
        if (stripBoobsFirst)
        {
            for (int i = 0; i < verts.Length; i++)
            {
                bool hadBoob = false;
                for (int k = 0; k < 4; k++)
                {
                    int b = (int)((verts[i].Bones >> (8 * k)) & 0xFFu);
                    if (verts[i].Weights[k] > 0f && (b == 28 || b == 29)) hadBoob = true;
                }
                if (hadBoob)
                {
                    verts[i].Bones = 14u;
                    verts[i].Weights = new Vector4(1f, 0f, 0f, 0f);
                }
            }
        }

        int bc = 30;
        bool isFemale = file.Contains("female", StringComparison.OrdinalIgnoreCase);
        int fb = isFemale && !worn ? BodyPhysicsMath.BakeFallbackBoobWeights(verts, bc, true) : 0;
        int gl = BodyPhysicsMath.BakeGluteWeights(verts, bc, worn);

        bool sumsOk = true, indicesOk = true, noHandLeak = true, restPoseIdentical = true;
        int leftCnt = 0, rightCnt = 0;
        var restPalette = new Matrix4x4[bc * 2];
        var rng = new Random(42);
        for (int b = 0; b < bc; b++)
        {
            var m = Matrix4x4.CreateFromYawPitchRoll((float)(rng.NextDouble() - 0.5) * 0.6f, (float)(rng.NextDouble() - 0.5) * 0.6f, 0f)
                  * Matrix4x4.CreateTranslation((float)rng.NextDouble() * 2f, (float)rng.NextDouble() * 2f, (float)rng.NextDouble() * 2f);
            restPalette[b] = restPalette[bc + b] = m;
        }

        for (int i = 0; i < verts.Length; i++)
        {
            float wsum = verts[i].Weights.X + verts[i].Weights.Y + verts[i].Weights.Z + verts[i].Weights.W;
            float origSum = origCopy[i].Weights.X + origCopy[i].Weights.Y + origCopy[i].Weights.Z + origCopy[i].Weights.W;
            if (origSum > 0.01f && MathF.Abs(wsum - 1f) > 1e-3f) sumsOk = false;

            bool usesGluteBank = false;
            for (int k = 0; k < 4; k++)
            {
                if (verts[i].Weights[k] <= 0f) continue;
                int b = (int)((verts[i].Bones >> (8 * k)) & 0xFFu);
                if (b < 0 || b >= bc * 2) indicesOk = false;
                if (b >= bc) { usesGluteBank = true; if (verts[i].Position.X > BodyPhysicsMath.MidlineX) leftCnt++; else rightCnt++; }
                if (usesGluteBank && b < bc && (b == 17 || b == 18 || b == 25 || b == 26 || b == 27 || b == 28 || b == 29))
                    noHandLeak = false;
            }

            if (usesGluteBank && !stripBoobsFirst)
            {
                Vector3 pNew = SkinVert(verts[i], restPalette);
                Vector3 pOld = SkinVert(origCopy[i], restPalette);
                if (Vector3.Distance(pNew, pOld) > 1e-4f) restPoseIdentical = false;
            }
        }

        string tag = stripBoobsFirst ? file + " [stripped->fallback]" : file;
        Check(expectGlutes ? gl > 15 : gl == 0, $"{tag}: glute count", $"gl={gl} L={leftCnt} R={rightCnt}");
        Check(expectFallbackBoob ? fb > 200 : fb == 0, $"{tag}: fallback boob count", $"fb={fb}");
        Check(sumsOk && indicesOk && noHandLeak, $"{tag}: weights sum=1, bone<60, zero hand/arm leak");
        if (expectGlutes && !stripBoobsFirst)
            Check(restPoseIdentical, $"{tag}: identity rest pose matches vanilla");
    }

    VerifyRealMesh("human_female.mesh", worn: false, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("human_female.mesh", worn: false, expectGlutes: true, expectFallbackBoob: true, stripBoobsFirst: true);
    VerifyRealMesh("bone_female.mesh", worn: false, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("human_male.mesh", worn: false, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("bone_male.mesh", worn: false, expectGlutes: true, expectFallbackBoob: false);
    foreach (var mfile in new[] { "human_male.mesh", "bone_male.mesh" })
    {
        string full = Path.Combine(meshDir, mfile);
        if (!File.Exists(full)) continue;
        var mv = LoadOgreMeshVerts(full);
        int pecs = BodyPhysicsMath.BakeMalePecWeights(mv, 30, true);
        int glutes = BodyPhysicsMath.BakeGluteWeights(mv, 30, false);
        Check(pecs > 80 && glutes > 200, $"{mfile}: male pec + glute co-rigging", $"pecs={pecs} glutes={glutes}");
    }
    foreach (var ffile in new[] { "human_female.mesh", "bone_female.mesh" })
    {
        string full = Path.Combine(meshDir, ffile);
        if (!File.Exists(full)) continue;
        var fv = LoadOgreMeshVerts(full);
        int malePecsOnFemale = BodyPhysicsMath.BakeMalePecWeights(fv, 30, true);
        Check(malePecsOnFemale == 0, $"{ffile}: BakeMalePecWeights rejects female meshes (even generic filename)", $"pecs={malePecsOnFemale}");
    }
    VerifyRealMesh("Skeleton_MkII.mesh", worn: false, expectGlutes: false, expectFallbackBoob: false);
    VerifyRealMesh("Assasian1_cloth_F.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("RagArmoured_Bottom_F.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("halfpants_m.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("trousers_m.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
}

Console.WriteLine("\n=== 5. Long Hair Physics Tests ===");
{
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkhaircut03F.mesh", true, false, false, false) == BodyMeshKind.Hair, "arkhaircut03F -> Hair");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkhaircut08Fem.mesh", false, false, false, false) == BodyMeshKind.Hair, "arkhaircut08Fem -> Hair");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/Haircut_Female05.mesh", true, false, false, false) == BodyMeshKind.Hair, "Haircut_Female05 -> Hair");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkbeard01.mesh", true, false, false, false) == BodyMeshKind.Excluded, "arkbeard01 -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/dog_fur.mesh", true, false, false, false) == BodyMeshKind.Excluded, "dog_fur -> Excluded");

    var longHair = new PackedVertexBone[60];
    for (int i = 0; i < 60; i++)
    {
        float y = 13.2f + (7.5f * i / 59f);
        longHair[i] = new PackedVertexBone { Position = new Vector3(0f, y, -1.2f), Normal = new Vector3(0f, 0f, -1f), Bones = 21u, Weights = new Vector4(1f, 0f, 0f, 0f) };
    }
    int riggedLong = BodyPhysicsMath.BakeHairWeights(longHair, 30);
    Check(riggedLong >= 30 && riggedLong < 55, "Long hair rigs hanging strands and keeps crown pinned", $"rigged={riggedLong}/60");
    Check(longHair[59].Bones == 21u && longHair[59].Weights.X == 1f, "Crown vertex stays 100% pinned to Bank 0 Head");
    Check(((longHair[0].Bones >> 8) & 0xFFu) == 51u && longHair[0].Weights.Y > 0.85f, "Tip vertex blends smoothly to Bank 1 Head (bc+21=51)", $"tipW={longHair[0].Weights.Y:0.00}");

    var shortHair = new PackedVertexBone[40];
    for (int i = 0; i < 40; i++)
    {
        float y = 17.1f + (2.4f * i / 39f);
        shortHair[i] = new PackedVertexBone { Position = new Vector3(0f, y, -0.8f), Normal = new Vector3(0f, 0f, -1f), Bones = 21u, Weights = new Vector4(1f, 0f, 0f, 0f) };
    }
    int riggedShort = BodyPhysicsMath.BakeHairWeights(shortHair, 30);
    Check(riggedShort == 0, "Short hair (dy=2.4) stays crisp and untouched", $"rigged={riggedShort}");

    SoftBodySpringState hst = default;
    bool hFinite = true;
    float hMax = 0f;
    for (int f = 0; f < 5000; f++)
    {
        float t = f / 60f;
        float dt = (f % 150 == 0) ? 0f : 1f / 60f;
        var headW = Matrix4x4.CreateRotationY(t * 2.4f) * Matrix4x4.CreateTranslation(MathF.Sin(t) * 20f, MathF.Sin(t * 10f) * 0.4f, t * 18f);
        var wind = new Vector3(0.14f * MathF.Sin(t * 2.35f), 0.04f * MathF.Sin(t * 4.9f), -0.18f);
        var m = BodyPhysicsMath.StepSoftBody(ref hst, in headW, BodyPhysicsMath.HairPivot, BodyPhysicsMath.HairLever, true, false, dt, in BodyPhysicsMath.HairTuning, 1.25f, 1.0f, 1.0f, wind, f == 0);
        if (!IsMatFinite(m)) { hFinite = false; break; }
        hMax = MathF.Max(hMax, hst.LastLocalDisp.Length());
    }
    Check(hFinite && hMax > 0.10f && hMax < 1.20f, "Hair spring + wind 5,000-frame stability & lively swing", $"hMax={hMax:0.000}");
    Check(BodyPhysicsMath.MapHairBank1Bone(BodyPhysicsMath.DefaultSpine2Bone, 30) == -1, "MapHairBank1Bone excludes Spine2 (zero male pec / backpack collision)");

    // Centered hair vertical bounce must stay 100% left/right symmetric (zero roll drift)
    SoftBodySpringState sym = default;
    var h0 = Matrix4x4.Identity;
    BodyPhysicsMath.StepSoftBody(ref sym, in h0, BodyPhysicsMath.HairPivot, BodyPhysicsMath.HairLever, true, false, 0f, in BodyPhysicsMath.HairTuning, 1.25f, 1f, 0f, Vector3.Zero, true);
    var hUp = Matrix4x4.CreateTranslation(0f, 0.55f, 0f);
    var hm = BodyPhysicsMath.StepSoftBody(ref sym, in hUp, BodyPhysicsMath.HairPivot, BodyPhysicsMath.HairLever, true, false, 1f / 60f, in BodyPhysicsMath.HairTuning, 1.25f, 1f, 0f, Vector3.Zero, false);
    var tipL = Vector3.Transform(BodyPhysicsMath.HairPivot + new Vector3(0.5f, -2.5f, -0.5f), hm);
    var tipR = Vector3.Transform(BodyPhysicsMath.HairPivot + new Vector3(-0.5f, -2.5f, -0.5f), hm);
    Check(MathF.Abs(tipL.Y - tipR.Y) < 1e-4f, "Centered hair vertical bounce has zero asymmetric roll", $"dyLR={MathF.Abs(tipL.Y - tipR.Y):0.00000}");
}

Console.WriteLine($"\n=== SUMMARY: {pass} passed, {fail} failed ===");
return fail == 0 ? 0 : 1;

static bool IsMatFinite(Matrix4x4 m) =>
    float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M13) && float.IsFinite(m.M14) &&
    float.IsFinite(m.M21) && float.IsFinite(m.M22) && float.IsFinite(m.M23) && float.IsFinite(m.M24) &&
    float.IsFinite(m.M31) && float.IsFinite(m.M32) && float.IsFinite(m.M33) && float.IsFinite(m.M34) &&
    float.IsFinite(m.M41) && float.IsFinite(m.M42) && float.IsFinite(m.M43) && float.IsFinite(m.M44);

static Vector3 SkinVert(PackedVertexBone v, Matrix4x4[] pal)
{
    Matrix4x4 sk = default;
    for (int k = 0; k < 4; k++)
    {
        float w = v.Weights[k];
        if (w > 0f) sk += pal[(v.Bones >> (8 * k)) & 0xFFu] * w;
    }
    return Vector3.Transform(v.Position, sk);
}

static PackedVertexBone[] LoadOgreMeshVerts(string path)
{
    byte[] data = File.ReadAllBytes(path);
    int pos = 2;
    while (pos < data.Length && data[pos] != '\n') pos++;
    pos++;
    ushort cid = BitConverter.ToUInt16(data, pos);
    int clen = BitConverter.ToInt32(data, pos + 2);
    int mend = pos + clen;
    int p = pos + 7;

    Vector3[] positions = null;
    Vector3[] normals = null;
    var wmap = new Dictionary<int, List<(int b, float w)>>();

    void ParseGeom(int start, int end)
    {
        int q = start;
        int vc = BitConverter.ToInt32(data, q); q += 4;
        var decl = new List<(int src, int sem, int off)>();
        var vbufs = new Dictionary<int, (int vs, int off)>();
        while (q + 6 <= end)
        {
            ushort c2 = BitConverter.ToUInt16(data, q);
            int l2 = BitConverter.ToInt32(data, q + 2);
            int ce = q + l2;
            if (c2 == 0x5100)
            {
                int r = q + 6;
                while (r + 6 <= ce)
                {
                    ushort ec = BitConverter.ToUInt16(data, r);
                    int el = BitConverter.ToInt32(data, r + 2);
                    if (ec == 0x5110)
                        decl.Add((BitConverter.ToUInt16(data, r + 6), BitConverter.ToUInt16(data, r + 10), BitConverter.ToUInt16(data, r + 12)));
                    r += el;
                }
            }
            else if (c2 == 0x5200)
            {
                int r = q + 6;
                int bi = BitConverter.ToUInt16(data, r);
                int vs = BitConverter.ToUInt16(data, r + 2);
                vbufs[bi] = (vs, r + 4 + 6);
            }
            q = ce;
        }
        positions = new Vector3[vc];
        normals = new Vector3[vc];
        foreach (var d in decl)
        {
            if (d.sem == 1)
            {
                var (vs, bo) = vbufs[d.src];
                for (int i = 0; i < vc; i++)
                    positions[i] = new Vector3(BitConverter.ToSingle(data, bo + i * vs + d.off),
                                               BitConverter.ToSingle(data, bo + i * vs + d.off + 4),
                                               BitConverter.ToSingle(data, bo + i * vs + d.off + 8));
            }
            else if (d.sem == 4)
            {
                var (vs, bo) = vbufs[d.src];
                for (int i = 0; i < vc; i++)
                    normals[i] = new Vector3(BitConverter.ToSingle(data, bo + i * vs + d.off),
                                             BitConverter.ToSingle(data, bo + i * vs + d.off + 4),
                                             BitConverter.ToSingle(data, bo + i * vs + d.off + 8));
            }
        }
    }

    while (p + 6 <= mend)
    {
        ushort c = BitConverter.ToUInt16(data, p);
        int l = BitConverter.ToInt32(data, p + 2);
        int ce = p + l;
        if (c == 0x5000) ParseGeom(p + 6, ce);
        else if (c == 0x7000)
        {
            int vi = BitConverter.ToInt32(data, p + 6);
            int bi = BitConverter.ToUInt16(data, p + 10);
            float w = BitConverter.ToSingle(data, p + 12);
            if (!wmap.TryGetValue(vi, out var wl)) wmap[vi] = wl = new List<(int, float)>(4);
            wl.Add((bi, w));
        }
        else if (c == 0x4000 && positions == null)
        {
            int q = p + 6;
            while (q < ce && data[q] != '\n') q++;
            q++;
            byte us = data[q++];
            int ic = BitConverter.ToInt32(data, q); q += 4;
            byte i32 = data[q++];
            q += ic * (i32 != 0 ? 4 : 2);
            if (us == 0)
            {
                while (q + 6 <= ce)
                {
                    ushort sc = BitConverter.ToUInt16(data, q);
                    int sl = BitConverter.ToInt32(data, q + 2);
                    if (sc == 0x5000) ParseGeom(q + 6, q + sl);
                    else if (sc == 0x4100)
                    {
                        int vi = BitConverter.ToInt32(data, q + 6);
                        int bi = BitConverter.ToUInt16(data, q + 10);
                        float w = BitConverter.ToSingle(data, q + 12);
                        if (!wmap.TryGetValue(vi, out var wl)) wmap[vi] = wl = new List<(int, float)>(4);
                        wl.Add((bi, w));
                    }
                    q += sl;
                }
            }
        }
        p = ce;
    }

    var res = new PackedVertexBone[positions?.Length ?? 0];
    for (int i = 0; i < res.Length; i++)
    {
        uint pb = 0;
        Vector4 pw = Vector4.Zero;
        if (wmap.TryGetValue(i, out var wl))
        {
            wl.Sort((a, b) => b.w.CompareTo(a.w));
            int n = Math.Min(wl.Count, 4);
            float sum = 0f;
            for (int k = 0; k < n; k++) sum += wl[k].w;
            if (sum > 1e-6f)
            {
                for (int k = 0; k < n; k++)
                {
                    pb |= ((uint)wl[k].b & 0xFFu) << (8 * k);
                    pw[k] = wl[k].w / sum;
                }
            }
        }
        res[i] = new PackedVertexBone { Position = positions[i], Normal = normals[i], Bones = pb, Weights = pw };
    }
    return res;
}
