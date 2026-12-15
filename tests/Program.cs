// Offline verification suite for KLS Eyelashes 0.1.0 against ALL real Kenshi race .mesh files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using KlsEyelashes;

internal static class Program
{
    const string KenshiData = @"G:\SteamLibrary\steamapps\common\Kenshi\data";
    static int _passed, _failed;

    static void Check(bool cond, string msg)
    {
        if (cond) { _passed++; Console.WriteLine("  [PASS] " + msg); }
        else { _failed++; Console.Error.WriteLine("  [FAIL] " + msg); }
    }

    static int Main()
    {
        Console.WriteLine("=== KLS Eyelashes Verification Suite ===");

        TestRaceClassification();
        Check(EyelashMath.IsExcludedMeshPath(@"cache\meitou\human.mesh")
            && EyelashMath.IsExcludedMeshPath("human.LEAFBODY.1.mesh"), "Exclude generated LEAF body variants");
        var key = new LashUploadKey(new LashMeshBlueprint(), LashProfileKind.HumanMale, 1f, 21);
        Check(key != (key with { Blueprint = new LashMeshBlueprint() }), "Different race blueprints never share GPU lashes");
        Check(key != (key with { PinnedHead = 22 }), "Pinned head index selects a distinct upload");
        Check(key != (key with { LengthScale = 1.01f }), "Small lash length changes are preserved");
        TestNaturalLashColor();
        TestRealKenshiMeshes();

        Console.WriteLine($"\nSummary: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    static void TestRaceClassification()
    {
        Console.WriteLine("\n[1] Race & Gender Classification");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\human\human_female.mesh", "Greenlander", true) == LashProfileKind.HumanFemale, "Greenlander Female -> HumanFemale");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\human\human_male.mesh", "Scorchlander", false) == LashProfileKind.HumanMale, "Scorchlander Male -> HumanMale");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\bone\bone_female.mesh", "Shek", true) == LashProfileKind.ShekFemale, "Shek Female -> ShekFemale");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\bone\bone_male.mesh", "Shek", false) == LashProfileKind.ShekMale, "Shek Male -> ShekMale");

        // Strictly excluded non-humanoid races
        Check(EyelashMath.ClassifyProfile(@"character\meshes\stick_person\Stick_person.mesh", "Hive Worker Drone", false) == LashProfileKind.None, "Hiver Worker -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\stick_person\Stick_person2.mesh", "Hive Prince", false) == LashProfileKind.None, "Hiver Prince -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\stick_person\Stick_person3.mesh", "Hive Soldier Drone", false) == LashProfileKind.None, "Hiver Soldier -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\stick_person\Hive_Queen.mesh", "Hive Queen", true) == LashProfileKind.None, "Hive Queen -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\human\human_male.mesh", "Fogman", false) == LashProfileKind.None, "Fogman race name -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\fishman\Fishman.mesh", "Fishman", false) == LashProfileKind.None, "Fishman -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\robot\robot.mesh", "Skeleton", false) == LashProfileKind.None, "Skeleton -> None");
        Check(EyelashMath.ClassifyProfile(@"character\meshes\robot\Skeleton_MkII.mesh", "Skeleton P4", false) == LashProfileKind.None, "Skeleton MkII -> None");
    }

    static void TestNaturalLashColor()
    {
        Console.WriteLine("\n[2] Natural Non-Makeup Hair-Matched Lash Colors");
        var blondeF = EyelashMath.ComputeNaturalLashColor(new Vector3(0.85f, 0.72f, 0.42f), LashProfileKind.HumanFemale);
        var blackF = EyelashMath.ComputeNaturalLashColor(new Vector3(0.04f, 0.04f, 0.04f), LashProfileKind.HumanFemale);
        var greyM = EyelashMath.ComputeNaturalLashColor(new Vector3(0.62f, 0.62f, 0.62f), LashProfileKind.HumanMale);
        var shekF = EyelashMath.ComputeNaturalLashColor(new Vector3(0.10f, 0.10f, 0.12f), LashProfileKind.ShekFemale);

        float lumBlonde = 0.299f * blondeF.X + 0.587f * blondeF.Y + 0.114f * blondeF.Z;
        float lumBlack = 0.299f * blackF.X + 0.587f * blackF.Y + 0.114f * blackF.Z;
        Check(lumBlonde > lumBlack + 0.05f && lumBlonde < 0.34f,
            $"Blonde lash is warm ash-brown, lighter than black hair lash (blondeLum={lumBlonde:0.000}, blackLum={lumBlack:0.000})");
        Check(blackF.X >= 0.055f && blackF.Y >= 0.048f && blackF.Z >= 0.044f,
            $"Dark hair lash stays soft espresso-charcoal (not pure 0,0,0 mascara): ({blackF.X:0.000}, {blackF.Y:0.000}, {blackF.Z:0.000})");
        Check(greyM.X > 0.12f && greyM.X < 0.32f,
            $"Elder grey male lash stays soft muted taupe: ({greyM.X:0.000}, {greyM.Y:0.000}, {greyM.Z:0.000})");
        Check(shekF.Z >= shekF.X * 0.90f && shekF.X < 0.20f,
            $"Shek lash stays cool slate-charcoal: ({shekF.X:0.000}, {shekF.Y:0.000}, {shekF.Z:0.000})");
    }

    static void TestRealKenshiMeshes()
    {
        Console.WriteLine("\n[3] Real Kenshi Ogre .mesh Eyelid Rim Extraction & 3D Geometry");

        var humanoids = new (string Label, string Rel, int Bones, LashProfileKind Kind)[]
        {
            ("Human Female", @"character\meshes\human\human_female.mesh", 28, LashProfileKind.HumanFemale),
            ("Human Male", @"character\meshes\human\human_male.mesh", 30, LashProfileKind.HumanMale),
            ("Shek Female", @"character\meshes\bone\bone_female.mesh", 28, LashProfileKind.ShekFemale),
            ("Shek Male", @"character\meshes\bone\bone_male.mesh", 30, LashProfileKind.ShekMale),
        };

        var strandCounts = new Dictionary<LashProfileKind, int>();

        foreach (var (label, rel, bc, kind) in humanoids)
        {
            string full = Path.Combine(KenshiData, rel);
            if (!File.Exists(full)) { Check(false, $"Missing {label}: {full}"); continue; }

            var (verts, indices) = ParseOgreMeshFirstSub(full, bc);
            var bp = EyelashMath.ExtractBlueprint(verts, indices, bc, rel);
            Check(bp != null, $"{label}: extracted eyelid blueprint cleanly");
            if (bp == null) continue;

            Check(bp.LeftUpper.Length >= 3 && bp.RightUpper.Length >= 3,
                $"{label}: upper rim samples L={bp.LeftUpper.Length}, R={bp.RightUpper.Length}, R={bp.EyeRadius:0.000}");
            string uSpanUp = string.Join(", ", Array.ConvertAll(bp.LeftUpper, s => $"{s.UCoord:0.00}(y={(s.Position.Y - bp.LeftEyeCenter.Y)/bp.EyeRadius:0.00})"));
            string uSpanLo = string.Join(", ", Array.ConvertAll(bp.LeftLower, s => $"{s.UCoord:0.00}(y={(s.Position.Y - bp.LeftEyeCenter.Y)/bp.EyeRadius:0.00})"));
            Console.WriteLine($"    L-Upper U: [{uSpanUp}]");
            Console.WriteLine($"    L-Lower U: [{uSpanLo}]");
            if (kind == LashProfileKind.HumanFemale || kind == LashProfileKind.HumanMale)
            {
                Check(bp.LeftLower.Length >= 3 && bp.RightLower.Length >= 3,
                    $"{label}: lower rim samples >= 3 (L={bp.LeftLower.Length}, R={bp.RightLower.Length})");
            }

            var geom = EyelashMath.BuildLashGeometry(bp, kind, 1.0f);
            Check(geom != null && geom.Vertices.Length > 0 && geom.Indices.Length > 0,
                $"{label}: built 3D lash geometry (strands={geom?.StrandCount}, verts={geom?.Vertices.Length}, tris={geom?.Indices.Length / 3})");
            if (geom == null) continue;

            strandCounts[kind] = geom.StrandCount;

            bool allFinite = true;
            bool weightsValid = true;
            bool nearEyes = true;
            for (int i = 0; i < geom.Vertices.Length; i++)
            {
                var v = geom.Vertices[i];
                if (!float.IsFinite(v.Position.X) || !float.IsFinite(v.Position.Y) || !float.IsFinite(v.Position.Z)
                    || !float.IsFinite(v.Normal.X) || !float.IsFinite(v.Normal.Y) || !float.IsFinite(v.Normal.Z))
                { allFinite = false; break; }

                float wSum = v.Weights.X + v.Weights.Y + v.Weights.Z + v.Weights.W;
                if (!float.IsFinite(wSum) || MathF.Abs(wSum - 1f) > 0.02f) { weightsValid = false; break; }

                float dL = Vector3.Distance(v.Position, bp.LeftEyeCenter);
                float dR = Vector3.Distance(v.Position, bp.RightEyeCenter);
                if (MathF.Min(dL, dR) > bp.EyeRadius * 2.2f) { nearEyes = false; break; }
            }
            Check(allFinite, $"{label}: all lash positions & normals finite");
            Check(weightsValid, $"{label}: all lash vertices carry normalized host eyelid weights");
            Check(nearEyes, $"{label}: every lash vertex stays tightly anchored around eye sockets");
        }

        if (strandCounts.ContainsKey(LashProfileKind.HumanFemale) && strandCounts.ContainsKey(LashProfileKind.HumanMale))
        {
            Check(strandCounts[LashProfileKind.HumanFemale] > strandCounts[LashProfileKind.HumanMale],
                $"Female lash count ({strandCounts[LashProfileKind.HumanFemale]}) > Male lash count ({strandCounts[LashProfileKind.HumanMale]})");
        }
        if (strandCounts.ContainsKey(LashProfileKind.ShekFemale) && strandCounts.ContainsKey(LashProfileKind.ShekMale))
        {
            Check(strandCounts[LashProfileKind.ShekFemale] > strandCounts[LashProfileKind.ShekMale],
                $"Shek Female lash count ({strandCounts[LashProfileKind.ShekFemale]}) > Shek Male lash count ({strandCounts[LashProfileKind.ShekMale]})");
        }

        // Verify ALL non-humanoid meshes return NULL (strictly zero eyelashes!)
        var excludedMeshes = new (string Label, string Rel, int Bones)[]
        {
            ("Hiver Worker (Beep)", @"character\meshes\stick_person\Stick_person.mesh", 30),
            ("Hiver Prince", @"character\meshes\stick_person\Stick_person2.mesh", 30),
            ("Hiver Soldier", @"character\meshes\stick_person\Stick_person3.mesh", 30),
            ("Hive Queen", @"character\meshes\stick_person\Hive_Queen.mesh", 30),
            ("Fishman (Gurgler)", @"character\meshes\fishman\Fishman.mesh", 30),
            ("Skeleton", @"character\meshes\robot\robot.mesh", 30),
            ("Skeleton Variant01", @"character\meshes\robot\Robot_Variant01.mesh", 30),
            ("Skeleton MkII", @"character\meshes\robot\Skeleton_MkII.mesh", 30),
        };

        foreach (var (label, rel, bc) in excludedMeshes)
        {
            string full = Path.Combine(KenshiData, rel);
            if (!File.Exists(full)) continue;
            var (verts, indices) = ParseOgreMeshFirstSub(full, bc);
            var bp = EyelashMath.ExtractBlueprint(verts, indices, bc, rel);
            Check(bp == null, $"Excluded cleanly (ZERO eyelashes): {label}");
            // Also verify geometric rejection even if meshPath were blanked out!
            var bpNoPath = EyelashMath.ExtractBlueprint(verts, indices, bc, "unknown_body.mesh");
            Check(bpNoPath == null, $"Excluded by eye geometry even without path hint: {label}");
        }
    }

    static (LashBodyVertex[] Verts, uint[] Indices) ParseOgreMeshFirstSub(string path, int defaultBones)
    {
        byte[] raw = File.ReadAllBytes(path);
        int pos = 2;
        while (pos < raw.Length && raw[pos] != (byte)'\n') pos++;
        pos++;

        LashBodyVertex[] sharedV = null;
        LashBodyVertex[] subV = null;
        uint[] subIdx = null;
        var boneAss = new Dictionary<int, List<(int Bone, float Weight)>>();

        static string ReadLine(byte[] b, ref int p)
        {
            int s = p;
            while (p < b.Length && b[p] != (byte)'\n') p++;
            string r = Encoding.Latin1.GetString(b, s, p - s);
            if (p < b.Length) p++;
            return r;
        }

        static LashBodyVertex[] ReadGeom(byte[] b, int start, int end)
        {
            int vc = BitConverter.ToInt32(b, start);
            int p = start + 4;
            var elems = new List<(ushort Src, ushort Type, ushort Sem, ushort Off, ushort Idx)>();
            var bufs = new Dictionary<ushort, (ushort Stride, int DataOff)>();
            while (p + 6 <= end)
            {
                ushort cid = BitConverter.ToUInt16(b, p);
                int clen = BitConverter.ToInt32(b, p + 2);
                int cend = Math.Min(end, p + clen);
                int cp = p + 6;
                if (cid == 0x5100)
                {
                    while (cp + 6 <= cend)
                    {
                        ushort ecid = BitConverter.ToUInt16(b, cp);
                        int eclen = BitConverter.ToInt32(b, cp + 2);
                        if (ecid == 0x5110)
                            elems.Add((BitConverter.ToUInt16(b, cp + 6), BitConverter.ToUInt16(b, cp + 8),
                                BitConverter.ToUInt16(b, cp + 10), BitConverter.ToUInt16(b, cp + 12), BitConverter.ToUInt16(b, cp + 14)));
                        cp += Math.Max(eclen, 6);
                    }
                }
                else if (cid == 0x5200)
                {
                    ushort bind = BitConverter.ToUInt16(b, cp);
                    ushort stride = BitConverter.ToUInt16(b, cp + 2);
                    int dp = cp + 4;
                    if (dp + 6 <= cend && BitConverter.ToUInt16(b, dp) == 0x5210)
                        bufs[bind] = (stride, dp + 6);
                }
                p = clen >= 6 ? cend : end;
            }

            var verts = new LashBodyVertex[vc];
            for (int i = 0; i < vc; i++) { verts[i].Bones = 21; verts[i].Weights = new Vector4(1, 0, 0, 0); }
            foreach (var e in elems)
            {
                if (!bufs.TryGetValue(e.Src, out var buf)) continue;
                if (e.Sem == 1 && e.Type == 2)
                    for (int i = 0; i < vc; i++)
                    {
                        int o = buf.DataOff + i * buf.Stride + e.Off;
                        verts[i].Position = new Vector3(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4), BitConverter.ToSingle(b, o + 8));
                    }
                else if (e.Sem == 4 && e.Type == 2)
                    for (int i = 0; i < vc; i++)
                    {
                        int o = buf.DataOff + i * buf.Stride + e.Off;
                        verts[i].Normal = new Vector3(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4), BitConverter.ToSingle(b, o + 8));
                    }
                else if (e.Sem == 7 && e.Idx == 0 && (e.Type == 1 || e.Type == 2))
                    for (int i = 0; i < vc; i++)
                    {
                        int o = buf.DataOff + i * buf.Stride + e.Off;
                        verts[i].Uv = new Vector2(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4));
                    }
            }
            return verts;
        }

        while (pos + 6 <= raw.Length)
        {
            ushort cid = BitConverter.ToUInt16(raw, pos);
            int clen = BitConverter.ToInt32(raw, pos + 2);
            int cend = Math.Min(raw.Length, pos + clen);
            if (cid == 0x3000)
            {
                int p = pos + 7;
                while (p + 6 <= cend)
                {
                    ushort scid = BitConverter.ToUInt16(raw, p);
                    int sclen = BitConverter.ToInt32(raw, p + 2);
                    int scend = Math.Min(cend, p + sclen);
                    int sp = p + 6;
                    if (scid == 0x5000) sharedV = ReadGeom(raw, sp, scend);
                    else if (scid == 0x4000 && subIdx == null)
                    {
                        ReadLine(raw, ref sp);
                        bool useShared = raw[sp++] != 0;
                        int idxCnt = BitConverter.ToInt32(raw, sp); sp += 4;
                        bool idx32 = raw[sp++] != 0;
                        subIdx = new uint[idxCnt];
                        if (idx32) { for (int k = 0; k < idxCnt; k++) { subIdx[k] = BitConverter.ToUInt32(raw, sp); sp += 4; } }
                        else { for (int k = 0; k < idxCnt; k++) { subIdx[k] = BitConverter.ToUInt16(raw, sp); sp += 2; } }
                        while (sp + 6 <= scend)
                        {
                            ushort sscid = BitConverter.ToUInt16(raw, sp);
                            int ssclen = BitConverter.ToInt32(raw, sp + 2);
                            int sscend = Math.Min(scend, sp + ssclen);
                            if (sscid == 0x5000) subV = ReadGeom(raw, sp + 6, sscend);
                            else if (sscid == 0x4100)
                            {
                                int vi = BitConverter.ToInt32(raw, sp + 6);
                                ushort bi = BitConverter.ToUInt16(raw, sp + 10);
                                float bw = BitConverter.ToSingle(raw, sp + 12);
                                if (!boneAss.TryGetValue(vi, out var lst)) { lst = new List<(int, float)>(4); boneAss[vi] = lst; }
                                lst.Add((bi, bw));
                            }
                            sp = ssclen >= 6 ? sscend : scend;
                        }
                        if (useShared) subV = sharedV;
                    }
                    else if (scid == 0x7000)
                    {
                        int vi = BitConverter.ToInt32(raw, sp);
                        ushort bi = BitConverter.ToUInt16(raw, sp + 4);
                        float bw = BitConverter.ToSingle(raw, sp + 6);
                        if (!boneAss.TryGetValue(vi, out var lst)) { lst = new List<(int, float)>(4); boneAss[vi] = lst; }
                        lst.Add((bi, bw));
                    }
                    p = sclen >= 6 ? scend : cend;
                }
            }
            pos = clen >= 6 ? cend : raw.Length;
        }

        var vOut = subV ?? sharedV ?? Array.Empty<LashBodyVertex>();
        foreach (var kv in boneAss)
        {
            if ((uint)kv.Key >= (uint)vOut.Length) continue;
            var lst = kv.Value;
            lst.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            uint pb = 0;
            float[] ww = new float[4];
            float tot = 0f;
            int cnt = Math.Min(4, lst.Count);
            for (int k = 0; k < cnt; k++) { pb |= (uint)(lst[k].Bone & 0xFF) << (k * 8); ww[k] = lst[k].Weight; tot += ww[k]; }
            if (tot > 1e-5f) { for (int k = 0; k < cnt; k++) ww[k] /= tot; vOut[kv.Key].Bones = pb; vOut[kv.Key].Weights = new Vector4(ww[0], ww[1], ww[2], ww[3]); }
        }
        return (vOut, subIdx ?? Array.Empty<uint>());
    }
}
