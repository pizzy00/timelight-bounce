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
        int malePart = BodyPhysicsMath.BakeMalePartWeights(mv, 30, true);
        Check(pecs > 80 && glutes > 200, $"{mfile}: male pec + glute co-rigging", $"pecs={pecs} glutes={glutes}");
        Check(malePart == 0, $"{mfile}: vanilla underwear male mesh leaves male part count=0", $"mp={malePart}");
    }
    foreach (var ffile in new[] { "human_female.mesh", "bone_female.mesh" })
    {
        string full = Path.Combine(meshDir, ffile);
        if (!File.Exists(full)) continue;
        var fv = LoadOgreMeshVerts(full);
        int malePecsOnFemale = BodyPhysicsMath.BakeMalePecWeights(fv, 30, true);
        int malePartOnFemale = BodyPhysicsMath.BakeMalePartWeights(fv, 30, true);
        Check(malePecsOnFemale == 0, $"{ffile}: BakeMalePecWeights rejects female meshes (even generic filename)", $"pecs={malePecsOnFemale}");
        Check(malePartOnFemale == 0, $"{ffile}: BakeMalePartWeights rejects female meshes", $"mp={malePartOnFemale}");
    }
    VerifyRealMesh("Skeleton_MkII.mesh", worn: false, expectGlutes: false, expectFallbackBoob: false);
    VerifyRealMesh("Assasian1_cloth_F.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("RagArmoured_Bottom_F.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("halfpants_m.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
    VerifyRealMesh("trousers_m.mesh", worn: true, expectGlutes: true, expectFallbackBoob: false);
}

Console.WriteLine("\n=== 5. Hair, Beard & LEAF Mesh Exclusion Tests ===");
{
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkhaircut03F.mesh", true, false, false, false) == BodyMeshKind.Excluded, "arkhaircut03F (worn) -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkhaircut08Fem.mesh", false, false, false, false) == BodyMeshKind.Excluded, "arkhaircut08Fem (unworn) -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/Haircut_Female05.mesh", true, false, false, false) == BodyMeshKind.Excluded, "Haircut_Female05 -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/arkbeard01.mesh", true, false, false, false) == BodyMeshKind.Excluded, "arkbeard01 -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/character/hair/meshes/dog_fur.mesh", true, false, false, false) == BodyMeshKind.Excluded, "dog_fur -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("mods/LEAF/cache/meitou/poncho_f_30.mesh", true, false, false, false) == BodyMeshKind.Excluded, "LEAF cache/meitou cloth -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("C:\\mods\\LEAF\\cache\\meitou\\human_female.leafbody.a1b2c3d4e5f6.mesh", false, false, false, false) == BodyMeshKind.Excluded, "LEAF .leafbody. -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("mods/LEAF/cache/meitou/pants_f.leafglute.1234567890ab.mesh", true, false, false, false) == BodyMeshKind.Excluded, "LEAF .leafglute. -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("mods/LEAF/cache/meitou/poncho.at64.mesh", true, false, false, false) == BodyMeshKind.Excluded, "LEAF shifted .at64.mesh -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("mods/LEAF/cache/meitou/cloak.hand.mesh", true, false, false, false) == BodyMeshKind.Excluded, "LEAF .hand.mesh -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("mods/LEAF/cache/meitou/leaf_beads_0_30.mesh", true, false, false, false) == BodyMeshKind.Excluded, "LEAF beads -> Excluded");
    Check(BodyPhysicsMath.ClassifyMesh("data/items/armour/meshes/coat_at_waist.mesh", true, false, false, false) == BodyMeshKind.WornCloth, "Normal mesh with 'at' in name -> WornCloth");

    // Verify Bank 1 glutes/pecs cleanly skip on >126-bone LEAF rigs while staying active on 85-bone LEAF rigs
    var dummy = new PackedVertexBone[50];
    for (int i = 0; i < 50; i++)
        dummy[i] = new PackedVertexBone { Position = new Vector3(0.9f, 9.5f, -1.5f), Normal = new Vector3(0f, 0f, -1f), Bones = 1u, Weights = new Vector4(1f, 0f, 0f, 0f) };
    Check(BodyPhysicsMath.BakeGluteWeights(dummy, 140, false) == 0, "140-bone LEAF rig skips Bank 1 glute baking cleanly");
    Check(BodyPhysicsMath.BakeMalePecWeights(dummy, 140, true) == 0, "140-bone LEAF rig skips Bank 1 male pec baking cleanly");
    int gl85 = BodyPhysicsMath.BakeGluteWeights(dummy, 85, false);
    Check(gl85 == 50 && ((dummy[0].Bones >> 8) & 0xFFu) == 86u, "85-bone LEAF rig bakes Bank 1 glute at 85+1=86 (disjoint from LEAF 30..84)", $"gl85={gl85} b1={(dummy[0].Bones >> 8) & 0xFFu}");
}

Console.WriteLine("\n=== 6. Opt-In Male Anatomy & Wet Noodle Physics Tests ===");
{
    var takenSlots = new HashSet<int> { 1, 2, 7, 12, 13, 14, 6, 11, 19, 22, 27 };
    Check(!takenSlots.Contains(BodyPhysicsMath.RawSlotMalePartBase) && !takenSlots.Contains(BodyPhysicsMath.RawSlotMalePartTip),
        "Male anatomy slots (23, 24) are 100% disjoint from glutes, pecs, and LivingEyes");

    // Synthetic anatomical male body mesh (front pelvis protrusion Z = 0.60..1.65)
    var anatMesh = new PackedVertexBone[48];
    for (int i = 0; i < 48; i++)
    {
        float u = i / 47f;
        float z = 0.55f + 1.10f * u;
        float y = 8.70f - 0.85f * u;
        anatMesh[i] = new PackedVertexBone
        {
            Position = new Vector3(BodyPhysicsMath.MidlineX, y, z),
            Normal = new Vector3(0f, 0f, 1f),
            Bones = 1u,
            Weights = new Vector4(1f, 0f, 0f, 0f),
        };
    }
    var origAnat = (PackedVertexBone[])anatMesh.Clone();
    int mpRigged = BodyPhysicsMath.BakeMalePartWeights(anatMesh, 30, isMaleBody: true);
    Check(mpRigged >= 28 && mpRigged < 48, "Anatomical male mesh rigs protruding shaft/tip and keeps root welded", $"rigged={mpRigged}/48");
    Check(anatMesh[0].Bones == 1u && MathF.Abs(anatMesh[0].Weights.X - 1f) < 1e-4f, "Root vertex stays 100% welded to Pelvis [1]");

    bool weightsSumOk = true, restMatch = true;
    var testPal = new Matrix4x4[60];
    var rng2 = new Random(99);
    for (int b = 0; b < 30; b++)
        testPal[b] = testPal[30 + b] = Matrix4x4.CreateFromYawPitchRoll((float)rng2.NextDouble() * 0.5f, (float)rng2.NextDouble() * 0.4f, 0f)
                   * Matrix4x4.CreateTranslation((float)rng2.NextDouble(), (float)rng2.NextDouble(), (float)rng2.NextDouble());
    testPal[30 + BodyPhysicsMath.RawSlotMalePartBase] = testPal[BodyPhysicsMath.DefaultPelvisBone];
    testPal[30 + BodyPhysicsMath.RawSlotMalePartTip] = testPal[BodyPhysicsMath.DefaultPelvisBone];

    for (int i = 0; i < 48; i++)
    {
        float sum = anatMesh[i].Weights.X + anatMesh[i].Weights.Y + anatMesh[i].Weights.Z + anatMesh[i].Weights.W;
        if (MathF.Abs(sum - 1f) > 1e-3f) weightsSumOk = false;
        if (Vector3.Distance(SkinVert(anatMesh[i], testPal), SkinVert(origAnat[i], testPal)) > 1e-4f)
            restMatch = false;
    }
    int tipB1 = (int)((anatMesh[47].Bones >> 8) & 0xFFu);
    int tipB2 = (int)((anatMesh[47].Bones >> 16) & 0xFFu);
    Check(tipB1 == 53 && tipB2 == 54 && anatMesh[47].Weights.Z > anatMesh[47].Weights.Y,
        "Tip vertex blends predominantly to Bank 1 slot 54 (bc+24)", $"wBase={anatMesh[47].Weights.Y:0.00} wTip={anatMesh[47].Weights.Z:0.00}");
    Check(weightsSumOk && restMatch, "Male anatomy weights normalized and Pelvis rest pose is bit-for-bit exact");

    // Female body with high chest protrusion must still be rejected by BakeMalePartWeights
    var femAnat = (PackedVertexBone[])origAnat.Clone();
    femAnat[0].Position = new Vector3(0.9f, 13.9f, 1.45f);
    Check(BodyPhysicsMath.BakeMalePartWeights(femAnat, 30, isMaleBody: true) == 0, "BakeMalePartWeights rejects meshes with female chest protrusion");

    // 5,000-frame Wet Noodle vs Normal stability + larger whip amplitude check
    float RunMaleSim(in SoftBodyTuning tun)
    {
        SoftBodySpringState st = default;
        float peak = 0f;
        for (int f = 0; f < 5000; f++)
        {
            float t = f / 60f;
            float dt = (f % 200 == 0) ? 0f : 1f / 60f;
            float px = (f == 2500) ? 500f : 0f;
            var pw = Matrix4x4.CreateRotationY(t * 2.2f) * Matrix4x4.CreateTranslation(px, MathF.Sin(t * 10f) * 0.45f, t * 18f);
            var imp = new Vector3(MathF.Sin(t * 8f) * 0.18f, MathF.Cos(t * 10f) * 0.08f, 0.05f);
            var m = BodyPhysicsMath.StepSoftBody(ref st, in pw, BodyPhysicsMath.MalePartPivot, BodyPhysicsMath.MalePartTipLever,
                true, true, dt, in tun, 1.0f, 1.0f, 1.0f, imp, f == 0);
            if (!IsMatFinite(m)) return -1f;
            peak = MathF.Max(peak, st.LastLocalDisp.Length());
        }
        return peak;
    }
    float normPeak = RunMaleSim(in BodyPhysicsMath.MalePartNormalTuning);
    float wetPeak = RunMaleSim(in BodyPhysicsMath.MalePartWetNoodleTipTuning);
    Check(normPeak > 0.08f && wetPeak > normPeak * 1.35f, "Wet Noodle mode produces lively floppy whip (> Normal mode) and 5,000-frame stability",
        $"norm={normPeak:0.000} wet={wetPeak:0.000}");

    // Centered vertical hop keeps roll symmetric (zero sideways drift)
    SoftBodySpringState symM = default;
    var m0 = Matrix4x4.Identity;
    BodyPhysicsMath.StepSoftBody(ref symM, in m0, BodyPhysicsMath.MalePartPivot, BodyPhysicsMath.MalePartTipLever, true, true, 0f, in BodyPhysicsMath.MalePartWetNoodleTipTuning, 1f, 1f, 0f, Vector3.Zero, true);
    var mUp = Matrix4x4.CreateTranslation(0f, 0.45f, 0f);
    var mm = BodyPhysicsMath.StepSoftBody(ref symM, in mUp, BodyPhysicsMath.MalePartPivot, BodyPhysicsMath.MalePartTipLever, true, true, 1f / 60f, in BodyPhysicsMath.MalePartWetNoodleTipTuning, 1f, 1f, 0f, Vector3.Zero, false);
    var mL = Vector3.Transform(BodyPhysicsMath.MalePartPivot + new Vector3(0.3f, 0f, 0.9f), mm);
    var mR = Vector3.Transform(BodyPhysicsMath.MalePartPivot + new Vector3(-0.3f, 0f, 0.9f), mm);
    Check(MathF.Abs(mL.Y - mR.Y) < 1e-4f, "Male anatomy vertical bounce has zero asymmetric roll", $"dyLR={MathF.Abs(mL.Y - mR.Y):0.00000}");
}

Console.WriteLine("\n=== Runtime regression checks ===");
{
    Check(BodyPhysicsMath.MeshBoneCount(30, false) == 30, "Vanilla cache key unchanged");
    Check(BodyPhysicsMath.MeshBoneCount(63, false) == 63 && BodyPhysicsMath.MeshBoneCount(63, true) == 255,
        "Hair-only and cloth cache keys are disjoint at equal bone counts");
    var pal = new Matrix4x4[126];
    for (int i = 0; i < pal.Length; i++) pal[i] = Matrix4x4.CreateTranslation(i, 0, 0);
    BodyPhysicsMath.RestMalePart(pal, 63);
    bool clean = true;
    for (int i = 0; i < pal.Length; i++)
        clean &= pal[i].M41 == (i == 86 || i == 87 ? 1 : i);
    Check(clean, "Extended rig resets only the two weighted slots, preserving eyes and gear");
    BodyPhysicsMath.RestMalePart(pal.AsSpan(0, 30), 30);
    Check(pal[23].M41 == 23, "No virtual slot writes for a single-bank pose");
    Check(BodyPhysicsMath.EstimatePartStiffness("ARMOUR Samurai Legplates", true, true) == 1f
        && BodyPhysicsMath.EstimatePartStiffness("ARMOUR Samurai Legplates", true, false) == 0.35f,
        "Leg armor only dampens lower-body physics");
    var st = new SoftBodySpringState { Valid = true, LastLocalDisp = Vector3.One };
    var invalid = Matrix4x4.CreateTranslation(float.NaN, 0f, 0f);
    Matrix4x4 Step(Matrix4x4 m) => BodyPhysicsMath.StepSoftBody(ref st, m,
        BodyPhysicsMath.LGlutePivot, BodyPhysicsMath.LGluteLever, true, false, 1f/60, assT, 1, 1, 1, Vector3.Zero, false);
    Check(Step(invalid) == Matrix4x4.Identity && !st.Valid && st.LastLocalDisp == Vector3.Zero,
        "Invalid translation cannot contaminate the skinning palette");
    Check(IsMatFinite(Step(Matrix4x4.Identity)) && st.Valid, "Spring recovers after invalid frame");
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
    int ChunkLength(int offset, int end)
    {
        if (end > data.Length || offset < 0 || offset > end - 6)
            throw new InvalidDataException($"Truncated chunk in {path} at {offset}");
        int length = BitConverter.ToInt32(data, offset + 2);
        // Some exported submeshes underreport the parent size. Require forward progress
        // and a complete chunk in the file, while tolerating that exporter quirk.
        if (length < 6 || length > data.Length - offset)
            throw new InvalidDataException($"Invalid chunk length {length} in {path} at {offset}");
        return length;
    }

    int pos = 2;
    while (pos < data.Length && data[pos] != '\n') pos++;
    pos++;
    ushort cid = BitConverter.ToUInt16(data, pos);
    int clen = ChunkLength(pos, data.Length);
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
            int l2 = ChunkLength(q, end);
            int ce = q + l2;
            if (c2 == 0x5100)
            {
                int r = q + 6;
                while (r + 6 <= ce)
                {
                    ushort ec = BitConverter.ToUInt16(data, r);
                    int el = ChunkLength(r, ce);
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
        int l = ChunkLength(p, mend);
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
                    int sl = ChunkLength(q, ce);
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
                // OGRE submesh lengths can end inside the last weight record.
                // Continue at its actual end instead of interpreting a float as a chunk header.
                if (q > ce) ce = q;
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
