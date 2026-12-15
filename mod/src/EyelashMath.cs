// KLS Eyelashes 0.1.0: Pure engine-independent geometry & anatomy math for realistic, non-makeup
// individual 3D eyelash strands on Kenshi Human and Shek heads (strictly excluding Hivers, Fishmen,
// Skeletons/Robots, and Animals).
// Every lash strand roots directly onto the real anatomical eyelid skin margin and inherits that
// exact skin vertex's Bones, Weights (syncing 100% with KlsLivingEyes blinking & quirks), MorphSlot
// (tracking ALL Kenshi face sliders), and HeadHideBits (hiding cleanly on decapitation).
using System;
using System.Collections.Generic;
using System.Numerics;

namespace KlsEyelashes
{
    public enum LashProfileKind : byte
    {
        None = 0,
        HumanFemale = 1,
        HumanMale = 2,
        ShekFemale = 3,
        ShekMale = 4,
    }

    public struct LashBodyVertex
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 Uv;
        public Vector4 Colour;
        public uint Bones;
        public Vector4 Weights;
    }

    public struct LashOutVertex
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 Uv;
        public Vector4 Tangent;
        public Vector4 Colour;
        public uint Bones;
        public Vector4 Weights;
    }

    public readonly record struct LashProfileTuning(
        int UpperCount,
        float UpperMinLenR,
        float UpperMaxLenR,
        float UpperBaseWidth,
        float UpperUpCurl,
        float UpperOutFan,
        int LowerCount,
        float LowerMinLenR,
        float LowerMaxLenR,
        float LowerBaseWidth,
        float LowerDownDrop,
        float RootInsetR);

    public sealed class LashRimSample
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector4 Colour;
        public uint Bones;
        public Vector4 Weights;
        public float UCoord; // inner corner -> outer corner along eye opening
    }

    public sealed class LashMeshBlueprint
    {
        public LashProfileKind DefaultKind;
        public int BoneCount;
        public Vector3 LeftEyeCenter;
        public Vector3 RightEyeCenter;
        public float EyeRadius;
        public LashRimSample[] LeftUpper = Array.Empty<LashRimSample>();
        public LashRimSample[] LeftLower = Array.Empty<LashRimSample>();
        public LashRimSample[] RightUpper = Array.Empty<LashRimSample>();
        public LashRimSample[] RightLower = Array.Empty<LashRimSample>();
    }

    // Blueprint identity includes the resolved source mesh and the original skin weights.
    // A pinned mesh also bakes its head index into every vertex.
    internal readonly record struct LashUploadKey(
        LashMeshBlueprint Blueprint, LashProfileKind Profile, float LengthScale, int PinnedHead);

    public sealed class LashPartGeometry
    {
        public LashOutVertex[] Vertices = Array.Empty<LashOutVertex>();
        public uint[] Indices = Array.Empty<uint>();
        public Vector3 Min;
        public Vector3 Max;
        public int StrandCount;
    }

    public static class EyelashMath
    {
        public static bool IsExcludedMeshPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Replace('\\', '/').ToLowerInvariant();
            if (p.StartsWith("cache/meitou/", StringComparison.Ordinal) || p.Contains("/cache/meitou/")
                || p.Contains(".leafbody.") || p.Contains("/robot/") || p.Contains("robot_") || p.Contains("skeleton_mk")
                || p.Contains("stick_person") || p.Contains("hive_queen") || p.Contains("hiver")
                || p.Contains("fishman") || p.Contains("gurgler")
                || p.Contains("/animal/") || p.Contains("/hair/") || p.Contains("haircut")
                || p.Contains("beard") || p.Contains("helmet") || p.Contains("armour") || p.Contains("armor")
                || p.Contains("clothing") || p.Contains("weapon") || p.Contains("stump")
                || p.Contains("limb") || p.Contains("left_arm") || p.Contains("right_arm")
                || p.Contains("left_leg") || p.Contains("right_leg") || p.Contains("backpack")
                || p.Contains("kls-oral") || p.Contains("kls-eyelash") || p.Contains("brutality") || p.Contains("overlay"))
                return true;
            return false;
        }

        public static bool IsExcludedRaceName(string raceName)
        {
            if (string.IsNullOrEmpty(raceName)) return false;
            string r = raceName.ToLowerInvariant();
            if (r.Contains("hive") || r.Contains("deadhive") || r.Contains("fog")
                || r.Contains("skeleton") || r.Contains("robot")
                || r.Contains("p4") || r.Contains("soldierbot") || r.Contains("screamer")
                || r.Contains("thrall") || r.Contains("fish") || r.Contains("gurgler")
                || r.Contains("animal") || r.Contains("queen"))
                return true;
            return false;
        }

        public static LashProfileKind ClassifyProfile(string meshPath, string raceName, bool isFemale)
        {
            if (IsExcludedMeshPath(meshPath) || IsExcludedRaceName(raceName))
                return LashProfileKind.None;

            string p = (meshPath ?? "").Replace('\\', '/').ToLowerInvariant();
            string r = (raceName ?? "").ToLowerInvariant();
            bool isShek = p.Contains("bone_male") || p.Contains("bone_female") || p.Contains("/bone/") || r.Contains("shek");
            bool meshFemale = p.Contains("female") || isFemale;
            if (p.Contains("male") && !p.Contains("female")) meshFemale = false;

            if (isShek)
                return meshFemale ? LashProfileKind.ShekFemale : LashProfileKind.ShekMale;
            return meshFemale ? LashProfileKind.HumanFemale : LashProfileKind.HumanMale;
        }

        /// <summary>
        /// Natural, grounded wasteland eyelash proportions (zero makeup/mascara clumps, zero false-lash bar).
        /// Lengths are fractions of the eyeball sphere radius R (human R ~ 0.150..0.167 units).
        /// </summary>
        public static LashProfileTuning GetTuning(LashProfileKind kind) => kind switch
        {
            // Human Female: delicate, fine, softly tapered individual hairs, gentle natural lift (NOT doll-curled or mascara-thick)
            LashProfileKind.HumanFemale => new LashProfileTuning(
                UpperCount: 24, UpperMinLenR: 0.22f, UpperMaxLenR: 0.35f,
                UpperBaseWidth: 0.0060f, UpperUpCurl: 0.28f, UpperOutFan: 0.32f,
                LowerCount: 10, LowerMinLenR: 0.11f, LowerMaxLenR: 0.17f,
                LowerBaseWidth: 0.0040f, LowerDownDrop: 0.28f, RootInsetR: 0.014f),

            // Human Male: shorter, sparser, straighter masculine lash fringe (subtle natural eye definition, zero makeup look)
            LashProfileKind.HumanMale => new LashProfileTuning(
                UpperCount: 15, UpperMinLenR: 0.14f, UpperMaxLenR: 0.22f,
                UpperBaseWidth: 0.0050f, UpperUpCurl: 0.07f, UpperOutFan: 0.18f,
                LowerCount: 6, LowerMinLenR: 0.07f, LowerMaxLenR: 0.11f,
                LowerBaseWidth: 0.0032f, LowerDownDrop: 0.22f, RootInsetR: 0.014f),

            // Shek Female: subtle rugged natural upper fringe, minimal curl, clean lower lid
            LashProfileKind.ShekFemale => new LashProfileTuning(
                UpperCount: 15, UpperMinLenR: 0.16f, UpperMaxLenR: 0.25f,
                UpperBaseWidth: 0.0052f, UpperUpCurl: 0.12f, UpperOutFan: 0.22f,
                LowerCount: 0, LowerMinLenR: 0f, LowerMaxLenR: 0f,
                LowerBaseWidth: 0f, LowerDownDrop: 0f, RootInsetR: 0.014f),

            // Shek Male: very sparse, gritty short upper lash definition, clean lower lid
            LashProfileKind.ShekMale => new LashProfileTuning(
                UpperCount: 11, UpperMinLenR: 0.11f, UpperMaxLenR: 0.17f,
                UpperBaseWidth: 0.0046f, UpperUpCurl: 0.04f, UpperOutFan: 0.14f,
                LowerCount: 0, LowerMinLenR: 0f, LowerMaxLenR: 0f,
                LowerBaseWidth: 0f, LowerDownDrop: 0f, RootInsetR: 0.014f),

            _ => default,
        };

        /// <summary>
        /// Compute a soft, natural, hair-matched eyelash RGB (never harsh pure black mascara on blondes or elders!).
        /// </summary>
        public static Vector3 ComputeNaturalLashColor(Vector3 hairRgb, LashProfileKind kind)
        {
            bool isShek = kind == LashProfileKind.ShekFemale || kind == LashProfileKind.ShekMale;
            if (!float.IsFinite(hairRgb.X) || !float.IsFinite(hairRgb.Y) || !float.IsFinite(hairRgb.Z)
                || (hairRgb.X + hairRgb.Y + hairRgb.Z) < 0.01f)
            {
                return isShek ? new Vector3(0.11f, 0.11f, 0.13f) : new Vector3(0.14f, 0.11f, 0.09f);
            }

            Vector3 hc = new Vector3(
                Math.Clamp(hairRgb.X, 0f, 1f),
                Math.Clamp(hairRgb.Y, 0f, 1f),
                Math.Clamp(hairRgb.Z, 0f, 1f));

            float lum = 0.299f * hc.X + 0.587f * hc.Y + 0.114f * hc.Z;
            // Desaturate crazy neon/dyed hair gently toward natural brown/slate root tone
            Vector3 grey = new Vector3(lum, lum, lum);
            Vector3 muted = Vector3.Lerp(grey, hc, isShek ? 0.35f : 0.58f);

            // Real eyelashes are moderately darker than light hair (blonde -> warm ash-brown, red -> chestnut,
            // dark brown/black -> soft dark espresso-charcoal, grey -> muted salt-and-pepper taupe).
            float targetLum = isShek
                ? Math.Clamp(0.070f + lum * 0.16f, 0.068f, 0.21f)
                : Math.Clamp(0.068f + lum * 0.25f, 0.065f, 0.27f);

            Vector3 baseWarm = isShek
                ? new Vector3(0.085f, 0.085f, 0.105f)
                : new Vector3(0.13f, 0.095f, 0.072f);

            Vector3 scaled = lum > 0.02f ? muted * (targetLum / lum) : baseWarm;
            Vector3 finalCol = Vector3.Lerp(baseWarm, scaled, 0.68f);

            // Slight natural warmth/softness (males slightly dustier/softer than females, never jet-black eyeliner!)
            if (kind == LashProfileKind.HumanMale || kind == LashProfileKind.ShekMale)
                finalCol = Vector3.Lerp(finalCol, new Vector3(0.14f, 0.12f, 0.105f), 0.14f);

            return new Vector3(
                Math.Clamp(finalCol.X, 0.055f, 0.32f),
                Math.Clamp(finalCol.Y, 0.048f, 0.29f),
                Math.Clamp(finalCol.Z, 0.044f, 0.27f));
        }

        static uint HashUint(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }

        static float Rand01(ref uint state)
        {
            state = HashUint(state + 0x9e3779b9u);
            return (state & 0x00FFFFFFu) / 16777216f;
        }

        static bool FitSphere(ReadOnlySpan<Vector3> pts, out Vector3 center, out float radius, out float meanResidual)
        {
            center = Vector3.Zero;
            radius = 0f;
            meanResidual = 999f;
            int n = pts.Length;
            if (n < 8) return false;

            Vector3 mean = Vector3.Zero;
            for (int i = 0; i < n; i++) mean += pts[i];
            mean /= n;

            // A fixed 4 x 5 augmented matrix, reused for every vertex of this dome.
            Span<double> a = stackalloc double[20];
            a.Clear();
            Span<double> row = stackalloc double[4];
            row[3] = 1.0;
            for (int i = 0; i < n; i++)
            {
                Vector3 q = pts[i] - mean;
                double x = 2.0 * q.X, y = 2.0 * q.Y, z = 2.0 * q.Z, rhs = q.X * q.X + q.Y * q.Y + q.Z * q.Z;
                row[0] = x; row[1] = y; row[2] = z;
                for (int r = 0; r < 4; r++)
                {
                    for (int c = 0; c < 4; c++) a[r * 5 + c] += row[r] * row[c];
                    a[r * 5 + 4] += row[r] * rhs;
                }
            }

            for (int col = 0; col < 4; col++)
            {
                int piv = col;
                double best = Math.Abs(a[col * 5 + col]);
                for (int r = col + 1; r < 4; r++)
                {
                    double v = Math.Abs(a[r * 5 + col]);
                    if (v > best) { best = v; piv = r; }
                }
                if (best < 1e-10) return false;
                if (piv != col)
                    for (int c = col; c < 5; c++) (a[col * 5 + c], a[piv * 5 + c]) = (a[piv * 5 + c], a[col * 5 + c]);
                double inv = 1.0 / a[col * 5 + col];
                for (int c = col; c < 5; c++) a[col * 5 + c] *= inv;
                for (int r = 0; r < 4; r++)
                {
                    if (r == col) continue;
                    double f = a[r * 5 + col];
                    for (int c = col; c < 5; c++) a[r * 5 + c] -= f * a[col * 5 + c];
                }
            }

            double cx = a[4], cy = a[9], cz = a[14], d = a[19];
            double r2 = d + cx * cx + cy * cy + cz * cz;
            if (!double.IsFinite(r2) || r2 <= 1e-6) return false;

            center = mean + new Vector3((float)cx, (float)cy, (float)cz);
            radius = (float)Math.Sqrt(r2);
            double errSum = 0.0;
            for (int i = 0; i < n; i++)
                errSum += Math.Abs((pts[i] - center).Length() - radius);
            meanResidual = (float)(errSum / n);
            return float.IsFinite(radius) && float.IsFinite(meanResidual);
        }

        /// <summary>
        /// Analyze a Kenshi body mesh, reject non-humanoids (Hivers/Fishmen/Robots), detect exact
        /// eyeball spheres, and extract the true anatomical upper and lower eyelid lash-line polylines
        /// carrying the exact skin Bones, Weights, MorphSlot (Colour.X), and HeadHideBits (Colour.Y).
        /// </summary>
        public static LashMeshBlueprint ExtractBlueprint(
            LashBodyVertex[] verts,
            uint[] indices,
            int boneCount,
            string meshPath)
        {
            if (verts == null || indices == null || verts.Length < 400 || indices.Length < 600)
                return null;
            if (boneCount < 28 || boneCount > 255)
                return null;
            if (IsExcludedMeshPath(meshPath))
                return null;

            var defaultKind = ClassifyProfile(meshPath, "", meshPath != null && meshPath.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0);
            if (defaultKind == LashProfileKind.None) return null;

            int vCount = verts.Length;
            float yMax = float.NegativeInfinity;
            for (int i = 0; i < vCount; i++)
                if (verts[i].Position.Y > yMax) yMax = verts[i].Position.Y;
            float yCut = yMax - 4.5f;

            var keyToWeld = new Dictionary<(int, int, int), int>(2048);
            var origToWeld = new int[vCount];
            Array.Fill(origToWeld, -1);
            var weldToOrig = new List<List<int>>(2048);

            for (int i = 0; i < vCount; i++)
            {
                if (verts[i].Uv.Y >= 0f || verts[i].Position.Y < yCut) continue;
                var p = verts[i].Position;
                var k = ((int)MathF.Round(p.X * 500f), (int)MathF.Round(p.Y * 500f), (int)MathF.Round(p.Z * 500f));
                if (!keyToWeld.TryGetValue(k, out int wid))
                {
                    wid = weldToOrig.Count;
                    keyToWeld[k] = wid;
                    weldToOrig.Add(new List<int>(6));
                }
                origToWeld[i] = wid;
                weldToOrig[wid].Add(i);
            }

            int nW = weldToOrig.Count;
            if (nW < 100) return null;

            var adj = new List<int>[nW];
            for (int i = 0; i < nW; i++) adj[i] = new List<int>(8);

            int triCount = indices.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                int ia = (int)indices[t * 3];
                int ib = (int)indices[t * 3 + 1];
                int ic = (int)indices[t * 3 + 2];
                if ((uint)ia >= (uint)vCount || (uint)ib >= (uint)vCount || (uint)ic >= (uint)vCount) continue;
                int wa = origToWeld[ia], wb = origToWeld[ib], wc = origToWeld[ic];
                if (wa < 0 || wb < 0 || wc < 0) continue;
                if (wa != wb) { adj[wa].Add(wb); adj[wb].Add(wa); }
                if (wb != wc) { adj[wb].Add(wc); adj[wc].Add(wb); }
                if (wc != wa) { adj[wc].Add(wa); adj[wa].Add(wc); }
            }

            var visited = new bool[nW];
            var queue = new Queue<int>(256);
            var candidates = new List<(Vector3 Center, Vector3 Forward, float Radius, float Resid, int WeldCount, List<int> WeldVerts)>();

            for (int start = 0; start < nW; start++)
            {
                if (visited[start] || adj[start].Count == 0) continue;
                visited[start] = true;
                queue.Enqueue(start);
                var wList = new List<int>(64);
                while (queue.Count > 0)
                {
                    int u = queue.Dequeue();
                    wList.Add(u);
                    var nbrs = adj[u];
                    for (int k = 0; k < nbrs.Count; k++)
                    {
                        int v = nbrs[k];
                        if (!visited[v]) { visited[v] = true; queue.Enqueue(v); }
                    }
                }

                if (wList.Count < 24 || wList.Count > 220) continue;

                var pts = new Vector3[wList.Count];
                Vector3 nSum = Vector3.Zero;
                for (int i = 0; i < wList.Count; i++)
                {
                    var ov = weldToOrig[wList[i]];
                    pts[i] = verts[ov[0]].Position;
                    nSum += verts[ov[0]].Normal;
                }

                if (!FitSphere(pts, out var ctr, out float rad, out float resid)) continue;
                if (rad < 0.11f || rad > 0.24f || resid > 0.022f || ctr.Z < 0.35f) continue;

                Vector3 fwd = nSum.LengthSquared() > 1e-6f ? Vector3.Normalize(nSum) : Vector3.UnitZ;
                if (fwd.Z < 0.55f) continue;

                candidates.Add((ctr, fwd, rad, resid, wList.Count, wList));
            }

            if (candidates.Count < 2) return null;

            int bestA = -1, bestB = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    var a = candidates[i];
                    var b = candidates[j];
                    float dy = MathF.Abs(a.Center.Y - b.Center.Y);
                    float dz = MathF.Abs(a.Center.Z - b.Center.Z);
                    float dr = MathF.Abs(a.Radius - b.Radius);
                    float midX = 0.5f * (a.Center.X + b.Center.X);
                    float sepX = MathF.Abs(a.Center.X - b.Center.X);
                    // Strictly humanoid inter-pupillary distance (excludes Hivers > 0.78 & Fishmen!)
                    if (dy > 0.08f || dz > 0.08f || dr > 0.03f) continue;
                    if (MathF.Abs(midX + 0.045f) > 0.16f || sepX < 0.42f || sepX > 0.78f) continue;
                    if (Math.Abs(a.WeldCount - b.WeldCount) > 6) continue;

                    float score = dy * 20f + dz * 20f + dr * 30f + (a.Resid + b.Resid) * 100f;
                    if (score < bestScore) { bestScore = score; bestA = i; bestB = j; }
                }
            }

            if (bestA < 0) return null;

            var cA = candidates[bestA];
            var cB = candidates[bestB];
            var leftC = cA.Center.X > cB.Center.X ? cA : cB;
            var rightC = cA.Center.X > cB.Center.X ? cB : cA;

            var isEyeWeld = new bool[nW];
            for (int i = 0; i < leftC.WeldVerts.Count; i++) isEyeWeld[leftC.WeldVerts[i]] = true;
            for (int i = 0; i < rightC.WeldVerts.Count; i++) isEyeWeld[rightC.WeldVerts[i]] = true;

            var weldPos = new Vector3[nW];
            var weldNrm = new Vector3[nW];
            for (int w = 0; w < nW; w++)
            {
                var ov = weldToOrig[w];
                weldPos[w] = verts[ov[0]].Position;
                Vector3 ns = Vector3.Zero;
                for (int k = 0; k < ov.Count; k++) ns += verts[ov[k]].Normal;
                weldNrm[w] = ns.LengthSquared() > 1e-6f ? Vector3.Normalize(ns) : Vector3.UnitZ;
            }

            LashRimSample[] ExtractRim(Vector3 eyeCenter, float R, bool isLeftEye, bool isUpper)
            {
                float xSign = isLeftEye ? 1f : -1f; // +1 means increasing u goes inner -> outer corner!
                var raw = new List<(LashRimSample Sample, float RadialRatio, float AbsY)>();

                for (int w = 0; w < nW; w++)
                {
                    if (isEyeWeld[w]) continue;
                    Vector3 d = weldPos[w] - eyeCenter;
                    float dist = d.Length();
                    if (dist < R * 0.92f || dist > R * 1.40f) continue;
                    if (d.Z < R * 0.25f) continue;

                    float uLocal = (d.X * xSign) / R; // inner corner ~ -0.75, outer corner ~ +1.02
                    if (uLocal < -0.82f || uLocal > 1.04f) continue;

                    if (isUpper)
                    {
                        if (d.Y <= 0.002f || d.Y > R * 0.72f) continue;
                        if (weldNrm[w].Y > -0.10f) continue;
                    }
                    else
                    {
                        if (d.Y >= -0.002f || d.Y < -R * 0.54f) continue;
                        if (weldNrm[w].Y < 0.06f) continue;
                    }

                    // Confirm this vertex lies on the eyelid margin bordering the inner eye socket pocket
                    var nbrs = adj[w];
                    float minNbR = dist;
                    float minNbZ = d.Z;
                    for (int k = 0; k < nbrs.Count; k++)
                    {
                        int nb = nbrs[k];
                        Vector3 dn = weldPos[nb] - eyeCenter;
                        float nr = dn.Length();
                        if (nr < minNbR) minNbR = nr;
                        if (dn.Z < minNbZ) minNbZ = dn.Z;
                    }
                    if (minNbR > R * 1.12f && (d.Z - minNbZ) < R * 0.14f) continue;

                    // Pick representative original vertex with highest morph slot / valid weights
                    var ov = weldToOrig[w];
                    int bestOrig = ov[0];
                    for (int k = 0; k < ov.Count; k++)
                    {
                        if (BitConverter.SingleToUInt32Bits(verts[ov[k]].Colour.X) > 0u)
                        { bestOrig = ov[k]; break; }
                    }

                    var srcV = verts[bestOrig];
                    raw.Add((new LashRimSample
                    {
                        Position = srcV.Position,
                        Normal = weldNrm[w],
                        Colour = srcV.Colour,
                        Bones = srcV.Bones,
                        Weights = srcV.Weights,
                        UCoord = uLocal,
                    }, dist / R, MathF.Abs(d.Y)));
                }

                if (raw.Count < 3) return Array.Empty<LashRimSample>();

                // Sort inner -> outer and deduplicate closely spaced vertices in the same U-column
                // preferring the crisp outer lash-line ridge (radial ratio closest to 1.10, closer to opening)
                raw.Sort((a, b) => a.Sample.UCoord.CompareTo(b.Sample.UCoord));
                var filtered = new List<LashRimSample>(12);
                const float MinUStep = 0.18f;

                int idx = 0;
                while (idx < raw.Count)
                {
                    int end = idx + 1;
                    while (end < raw.Count && (raw[end].Sample.UCoord - raw[idx].Sample.UCoord) < MinUStep)
                        end++;

                    int bestJ = idx;
                    float bestPenalty = float.MaxValue;
                    for (int j = idx; j < end; j++)
                    {
                        float rPen = MathF.Abs(raw[j].RadialRatio - 1.10f) * 2.5f;
                        float yPen = (raw[j].AbsY / R) * 1.2f;
                        float pen = rPen + yPen;
                        if (pen < bestPenalty) { bestPenalty = pen; bestJ = j; }
                    }
                    filtered.Add(raw[bestJ].Sample);
                    idx = end;
                }

                return filtered.Count >= 3 ? filtered.ToArray() : Array.Empty<LashRimSample>();
            }

            float avgR = 0.5f * (leftC.Radius + rightC.Radius);
            var lUp = ExtractRim(leftC.Center, leftC.Radius, isLeftEye: true, isUpper: true);
            var lLo = ExtractRim(leftC.Center, leftC.Radius, isLeftEye: true, isUpper: false);
            var rUp = ExtractRim(rightC.Center, rightC.Radius, isLeftEye: false, isUpper: true);
            var rLo = ExtractRim(rightC.Center, rightC.Radius, isLeftEye: false, isUpper: false);

            if (lUp.Length < 3 || rUp.Length < 3) return null;

            return new LashMeshBlueprint
            {
                DefaultKind = defaultKind,
                BoneCount = boneCount,
                LeftEyeCenter = leftC.Center,
                RightEyeCenter = rightC.Center,
                EyeRadius = avgR,
                LeftUpper = lUp,
                LeftLower = lLo,
                RightUpper = rUp,
                RightLower = rLo,
            };
        }

        /// <summary>
        /// Build a lightweight, crisp 3D individual-strand eyelash mesh for a given blueprint & gender/race profile.
        /// Each lash is a fine 3-segment curved tapered ribbon rooted directly on the eyelid skin polyline.
        /// </summary>
        public static LashPartGeometry BuildLashGeometry(
            LashMeshBlueprint bp,
            LashProfileKind kind,
            float lengthScale = 1.0f)
        {
            if (bp == null || kind == LashProfileKind.None) return null;
            var tuning = GetTuning(kind);
            if (tuning.UpperCount <= 0) return null;

            float scale = Math.Clamp(lengthScale, 0.5f, 1.6f);
            var outV = new List<LashOutVertex>(768);
            var outI = new List<uint>(1536);
            int strandCount = 0;

            uint rng = 0x51A7E29Du ^ ((uint)kind * 7919u);

            void BuildRow(LashRimSample[] rim, Vector3 eyeCenter, bool isLeftEye, bool isUpper,
                int count, float minLenR, float maxLenR, float baseWidth, float vertCurl, float outFan)
            {
                if (rim == null || rim.Length < 3 || count <= 0) return;

                // Compute cumulative arc length along the eyelid rim polyline
                var cumLen = new float[rim.Length];
                cumLen[0] = 0f;
                for (int i = 1; i < rim.Length; i++)
                    cumLen[i] = cumLen[i - 1] + Vector3.Distance(rim[i - 1].Position, rim[i].Position);
                float totalLen = cumLen[rim.Length - 1];
                if (totalLen < 1e-4f) return;

                float xSign = isLeftEye ? 1f : -1f; // +X for left eye outer corner, -X for right eye outer corner
                float R = bp.EyeRadius;

                for (int s = 0; s < count; s++)
                {
                    // Natural irregular spacing (avoids robotic uniform picket-fence look!)
                    float baseT = (count == 1) ? 0.5f : (s / (float)(count - 1));
                    float jitterT = (Rand01(ref rng) - 0.5f) * (0.44f / MathF.Max(count, 1));
                    float t = Math.Clamp(0.03f + baseT * 0.94f + jitterT, 0.02f, 0.98f);

                    float targetArc = t * totalLen;
                    int seg = 0;
                    while (seg < rim.Length - 2 && cumLen[seg + 1] < targetArc) seg++;
                    float segLen = MathF.Max(cumLen[seg + 1] - cumLen[seg], 1e-5f);
                    float u = Math.Clamp((targetArc - cumLen[seg]) / segLen, 0f, 1f);

                    var a = rim[seg];
                    var b = rim[seg + 1];
                    // Smooth Catmull-Rom curve along the eyelid rim polyline so mid-segment roots hug the curved lid
                    Vector3 cm0 = rim[Math.Max(seg - 1, 0)].Position;
                    Vector3 cm1 = a.Position;
                    Vector3 cm2 = b.Position;
                    Vector3 cm3 = rim[Math.Min(seg + 2, rim.Length - 1)].Position;
                    float u2 = u * u, u3 = u2 * u;
                    Vector3 rootPos = 0.5f * (
                        (2f * cm1)
                        + (-cm0 + cm2) * u
                        + (2f * cm0 - 5f * cm1 + 4f * cm2 - cm3) * u2
                        + (-cm0 + 3f * cm1 - 3f * cm2 + cm3) * u3);
                    Vector3 rimTan = 0.5f * (
                        (-cm0 + cm2)
                        + 2f * (2f * cm0 - 5f * cm1 + 4f * cm2 - cm3) * u
                        + 3f * (-cm0 + 3f * cm1 - 3f * cm2 + cm3) * u2);
                    if (rimTan.LengthSquared() > 1e-8f) rimTan = Vector3.Normalize(rimTan);
                    else rimTan = new Vector3(xSign, 0f, 0f);

                    // Inherit EXACT Bones, Weights, MorphSlot (Colour.X), and HeadHideBits (Colour.Y) from the nearest rim vertex!
                    var hostV = u < 0.5f ? a : b;

                    // Tuck root very slightly into lid skin so there is NEVER a visible gap from any close-up angle
                    Vector3 radialOut = rootPos - eyeCenter;
                    if (radialOut.LengthSquared() > 1e-8f) radialOut = Vector3.Normalize(radialOut);
                    else radialOut = Vector3.UnitZ;
                    rootPos -= radialOut * (R * tuning.RootInsetR);

                    // Anatomical length envelope: shortest near inner tear duct (t=0), longest around outer 2/3 (t ~ 0.68), tapering at outer corner
                    float env = isUpper
                        ? MathF.Pow(MathF.Sin(Math.Clamp(t * 0.92f + 0.08f, 0f, 1f) * MathF.PI), 0.72f) * (0.76f + 0.32f * t)
                        : MathF.Sin(Math.Clamp(t, 0.05f, 0.95f) * MathF.PI);
                    float lenJitter = 0.84f + 0.32f * Rand01(ref rng);
                    float len = R * (minLenR + (maxLenR - minLenR) * Math.Clamp(env, 0f, 1f)) * lenJitter * scale;

                    // Natural growth direction: forward (+Z) + outward fan toward temple (xSign) + subtle natural vertical angle
                    float fanAmount = (t - 0.32f) * outFan + (Rand01(ref rng) - 0.5f) * 0.14f;
                    float pitchJitter = (Rand01(ref rng) - 0.5f) * 0.12f;

                    Vector3 dirRoot, dirMid, dirTip;
                    if (isUpper)
                    {
                        // Real upper lashes exit forward & slightly downward/level at root, then curve gently upward toward tip!
                        dirRoot = Vector3.Normalize(new Vector3(xSign * (0.06f + fanAmount * 0.55f), -0.08f + pitchJitter * 0.5f, 0.98f));
                        dirMid = Vector3.Normalize(new Vector3(xSign * (0.10f + fanAmount * 0.85f), vertCurl * 0.45f + pitchJitter, 0.95f));
                        dirTip = Vector3.Normalize(new Vector3(xSign * (0.14f + fanAmount * 1.15f), vertCurl * 1.05f + pitchJitter, 0.86f));
                    }
                    else
                    {
                        // Real lower lashes exit forward & gently downward
                        dirRoot = Vector3.Normalize(new Vector3(xSign * (0.04f + fanAmount * 0.45f), -0.16f + pitchJitter * 0.4f, 0.96f));
                        dirMid = Vector3.Normalize(new Vector3(xSign * (0.07f + fanAmount * 0.70f), -vertCurl * 0.85f + pitchJitter, 0.90f));
                        dirTip = Vector3.Normalize(new Vector3(xSign * (0.10f + fanAmount * 0.95f), -vertCurl * 1.35f + pitchJitter, 0.80f));
                    }

                    Vector3 p0 = rootPos;
                    Vector3 p1 = p0 + dirRoot * (len * 0.36f);
                    Vector3 p2 = p1 + dirMid * (len * 0.34f);
                    Vector3 p3 = p2 + dirTip * (len * 0.30f);

                    // Ribbon width axis aligned along eyelid tangent (with slight natural twist so strands catch light from side angles too)
                    float twist = (Rand01(ref rng) - 0.5f) * 0.45f;
                    Vector3 sideAxis = Vector3.Normalize(rimTan + Vector3.UnitY * twist);
                    Vector3 n0 = Vector3.Normalize(Vector3.Cross(dirRoot, sideAxis));
                    if (n0.Y < 0f && isUpper) n0 = -n0;
                    if (n0.Y > 0f && !isUpper) n0 = -n0;

                    float w0 = baseWidth * (0.85f + 0.30f * Rand01(ref rng));
                    float w1 = w0 * 0.68f;
                    float w2 = w0 * 0.34f;
                    float w3 = w0 * 0.10f; // razor-fine natural hair tip

                    uint baseIdx = (uint)outV.Count;
                    void EmitPair(Vector3 center, float halfW, Vector3 nrm, float vCoord)
                    {
                        Vector4 tan4 = new Vector4(sideAxis, 1f);
                        outV.Add(new LashOutVertex
                        {
                            Position = center - sideAxis * halfW,
                            Normal = nrm,
                            Uv = new Vector2(0f, vCoord),
                            Tangent = tan4,
                            Colour = hostV.Colour,
                            Bones = hostV.Bones,
                            Weights = hostV.Weights,
                        });
                        outV.Add(new LashOutVertex
                        {
                            Position = center + sideAxis * halfW,
                            Normal = nrm,
                            Uv = new Vector2(1f, vCoord),
                            Tangent = tan4,
                            Colour = hostV.Colour,
                            Bones = hostV.Bones,
                            Weights = hostV.Weights,
                        });
                    }

                    EmitPair(p0, w0 * 0.5f, n0, 0.0f);
                    EmitPair(p1, w1 * 0.5f, n0, 0.35f);
                    EmitPair(p2, w2 * 0.5f, n0, 0.70f);
                    EmitPair(p3, w3 * 0.5f, n0, 1.0f);

                    for (uint k = 0; k < 3; k++)
                    {
                        uint r0 = baseIdx + k * 2;
                        uint r1 = r0 + 1;
                        uint r2 = r0 + 2;
                        uint r3 = r0 + 3;
                        outI.Add(r0); outI.Add(r2); outI.Add(r1);
                        outI.Add(r1); outI.Add(r2); outI.Add(r3);
                    }
                    strandCount++;
                }
            }

            BuildRow(bp.LeftUpper, bp.LeftEyeCenter, true, true, tuning.UpperCount, tuning.UpperMinLenR, tuning.UpperMaxLenR, tuning.UpperBaseWidth, tuning.UpperUpCurl, tuning.UpperOutFan);
            BuildRow(bp.RightUpper, bp.RightEyeCenter, false, true, tuning.UpperCount, tuning.UpperMinLenR, tuning.UpperMaxLenR, tuning.UpperBaseWidth, tuning.UpperUpCurl, tuning.UpperOutFan);
            if (tuning.LowerCount > 0)
            {
                BuildRow(bp.LeftLower, bp.LeftEyeCenter, true, false, tuning.LowerCount, tuning.LowerMinLenR, tuning.LowerMaxLenR, tuning.LowerBaseWidth, tuning.LowerDownDrop, tuning.UpperOutFan * 0.7f);
                BuildRow(bp.RightLower, bp.RightEyeCenter, false, false, tuning.LowerCount, tuning.LowerMinLenR, tuning.LowerMaxLenR, tuning.LowerBaseWidth, tuning.LowerDownDrop, tuning.UpperOutFan * 0.7f);
            }

            if (outV.Count == 0 || outI.Count == 0) return null;

            Vector3 min = outV[0].Position, max = outV[0].Position;
            for (int i = 1; i < outV.Count; i++)
            {
                min = Vector3.Min(min, outV[i].Position);
                max = Vector3.Max(max, outV[i].Position);
            }

            return new LashPartGeometry
            {
                Vertices = outV.ToArray(),
                Indices = outI.ToArray(),
                Min = min,
                Max = max,
                StrandCount = strandCount,
            };
        }
    }
}
