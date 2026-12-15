// KLS Eyelashes 0.1.0: MeitouClient 0.26.x runtime add-on.
// Hooks CharacterContent.PrepareMesh (Priority.Last, AFTER KlsLivingEyes so eyelid vertices already
// carry Bank-1 upper/lower lid weights) and CharacterContent.AddMorph (Priority.Last) to upload and
// attach lightweight, hair-matched 3D individual-strand eyelash AssetParts onto Human & Shek heads.
// Strictly skips Hivers, Fishmen, Skeletons/Robots, and Animals.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using Meitou.Data.Characters;
using Meitou.Data.Ogre;
using Meitou.Game.Rendering.Characters;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Objects;

namespace KlsEyelashes
{
    internal static class EyelashRuntime
    {
        public static readonly string Version = typeof(EyelashRuntime).Assembly.GetName().Version.ToString(3);

        // Runtime controls
        public static bool On = true;
        public static bool HumanFemaleOn = true;
        public static bool HumanMaleOn = true;
        public static bool ShekFemaleOn = true;
        public static bool ShekMaleOn = true;
        public static float LengthScale = 1.0f;

        // Telemetry
        public static long BlueprintsBuilt;
        public static long MeshesSkipped;
        public static long AssetsAttached;
        public static long AssetsSkippedNonHumanoid;
        public static long LeafClothHeadPinned;
        public static long LastStrandCount;
        public static string LastError = "";

        static readonly ConcurrentDictionary<(string Key, int BoneCount), LashMeshBlueprint> BlueprintByPath = new();
        static readonly ConcurrentDictionary<string, LashMeshBlueprint> BlueprintFallbackByPath = new(StringComparer.OrdinalIgnoreCase);
        static readonly ConditionalWeakTable<CharacterContent, ConcurrentDictionary<LashUploadKey, object>> UploadedMeshCache = new();

        static Func<object, object> _gPreparedMesh;
        static Func<object, PreparedPart[]> _gPreparedParts;
        static Type _tPreparedMesh;
        static Type _tLoadedMesh;
        static MethodInfo _mUpload;
        static PropertyInfo _pLoadedGpu;
        static PropertyInfo _pLoadedCentre;
        static PropertyInfo _pLoadedRadius;
        static ConstructorInfo _cPreparedMesh;
        static bool _bound;

        public static void ConfigureFromModFolder(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder)) return;
                string cfgPath = Path.Combine(folder, "eyelashes_config.json");
                if (!File.Exists(cfgPath)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(cfgPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("on", out var on) && (on.ValueKind == JsonValueKind.True || on.ValueKind == JsonValueKind.False))
                    On = on.GetBoolean();
                if (r.TryGetProperty("human_female", out var hf) && (hf.ValueKind == JsonValueKind.True || hf.ValueKind == JsonValueKind.False))
                    HumanFemaleOn = hf.GetBoolean();
                if (r.TryGetProperty("human_male", out var hm) && (hm.ValueKind == JsonValueKind.True || hm.ValueKind == JsonValueKind.False))
                    HumanMaleOn = hm.GetBoolean();
                if (r.TryGetProperty("shek_female", out var sf) && (sf.ValueKind == JsonValueKind.True || sf.ValueKind == JsonValueKind.False))
                    ShekFemaleOn = sf.GetBoolean();
                if (r.TryGetProperty("shek_male", out var sm) && (sm.ValueKind == JsonValueKind.True || sm.ValueKind == JsonValueKind.False))
                    ShekMaleOn = sm.GetBoolean();
                if (r.TryGetProperty("length_scale", out var ls) && ls.TryGetSingle(out var lsv))
                    LengthScale = Math.Clamp(lsv, 0.5f, 1.6f);
            }
            catch (Exception e)
            {
                Log.Error("eyelashes_config.json load failed: " + e.Message);
            }
        }

        public static bool BindInternalAccessors()
        {
            if (_bound) return true;
            try
            {
                var cc = typeof(CharacterContent);
                var prepType = AccessTools.Inner(cc, "Prepared") ?? throw new MissingMemberException("CharacterContent.Prepared");
                _tPreparedMesh = AccessTools.Inner(cc, "PreparedMesh") ?? throw new MissingMemberException("CharacterContent.PreparedMesh");
                _tLoadedMesh = AccessTools.Inner(cc, "LoadedMesh") ?? throw new MissingMemberException("CharacterContent.LoadedMesh");
                var pMesh = AccessTools.Property(prepType, "Mesh") ?? throw new MissingMemberException("Prepared.Mesh");
                var pParts = AccessTools.Property(_tPreparedMesh, "Parts") ?? throw new MissingMemberException("PreparedMesh.Parts");
                _gPreparedMesh = MakeObjPropGetter<object>(prepType, pMesh);
                _gPreparedParts = MakeObjPropGetter<PreparedPart[]>(_tPreparedMesh, pParts);

                _mUpload = cc.GetMethod("Upload", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?? throw new MissingMethodException("CharacterContent.Upload");
                _pLoadedGpu = _tLoadedMesh.GetProperty("Gpu", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? throw new MissingMemberException("LoadedMesh.Gpu");
                _pLoadedCentre = _tLoadedMesh.GetProperty("Centre", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? throw new MissingMemberException("LoadedMesh.Centre");
                _pLoadedRadius = _tLoadedMesh.GetProperty("Radius", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? throw new MissingMemberException("LoadedMesh.Radius");
                _cPreparedMesh = _tPreparedMesh.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0];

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

        static string NormalizePathKey(string path)
            => string.IsNullOrEmpty(path) ? "" : path.Replace('\\', '/').Trim().ToLowerInvariant();

        static int _livingEyesProbe; // 0 = unknown, 1 = absent, 2 = loaded
        static bool IsLivingEyesLoaded()
        {
            if (_livingEyesProbe != 0) return _livingEyesProbe == 2;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    if (asms[i].GetType("KlsLivingEyes.LivingEyesRuntime", throwOnError: false) != null)
                    {
                        _livingEyesProbe = 2;
                        return true;
                    }
                }
                _livingEyesProbe = 1;
            }
            catch { return false; }
            return false;
        }

        static volatile int _leafProbeState; // 0 = unknown, 1 = absent, 2 = loaded
        static object _leafByRigTable;
        static MethodInfo _leafByRigTryGetValue;
        static FieldInfo _leafExtSegmentsField;

        static bool EnsureLeafProbe()
        {
            // Probe once when character preparation starts, after mod initialization.
            if (_leafProbeState != 0) return _leafProbeState == 2;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var rigStore = asms[i].GetType("PZA.LEAF.Meitou.Cloth.RigStore", throwOnError: false);
                    if (rigStore == null) continue;
                    var fByRig = rigStore.GetField("ByRig", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    var table = fByRig?.GetValue(null);
                    if (table != null)
                    {
                        var extType = asms[i].GetType("PZA.LEAF.Meitou.Cloth.ExtRig", throwOnError: false);
                        _leafByRigTable = table;
                        _leafByRigTryGetValue = table.GetType().GetMethod("TryGetValue");
                        _leafExtSegmentsField = extType?.GetField("Segments", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    _leafProbeState = 2;
                    return true;
                }
                _leafProbeState = 1;
            }
            catch { return false; }
            return false;
        }

        static bool HasLeafClothSegments(SkeletonRig rig)
        {
            if (rig == null || rig.BoneCount <= 30) return false;
            if (!EnsureLeafProbe()) return false;
            try
            {
                if (_leafByRigTable != null && _leafByRigTryGetValue != null && _leafExtSegmentsField != null)
                {
                    var args = new object[] { rig, null };
                    if (_leafByRigTryGetValue.Invoke(_leafByRigTable, args) is bool found && found && args[1] != null)
                    {
                        if (_leafExtSegmentsField.GetValue(args[1]) is Array segs)
                            return segs.Length > 0;
                    }
                    return false;
                }
            }
            catch { }

            try
            {
                var byHandle = rig.ByHandle;
                int bc = Math.Min(rig.BoneCount, byHandle?.Length ?? 0);
                for (int b = 30; b < bc; b++)
                {
                    string name = byHandle[b]?.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.StartsWith("LEAF_cloth_", StringComparison.OrdinalIgnoreCase)
                        || (name.StartsWith("LEAF_chain_", StringComparison.OrdinalIgnoreCase)
                            && !name.StartsWith("LEAF_chain_okr_", StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
            }
            catch { }
            return false;
        }

        // Runs at Priority.Last on CharacterContent.PrepareMesh (AFTER KlsLivingEyes so eyelid rim vertices
        // ALREADY carry Bank-1 upper/lower eyelid virtual bone weights!).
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
                if (!_bound || __result == null || !boneCount.HasValue || icon || worn || sway.HasValue) return;
                int bc = boneCount.Value;
                if (bc < 28 || bc > 255) return;
                if (EyelashMath.IsExcludedMeshPath(path)) return;

                var prepMesh = _gPreparedMesh(__result);
                if (prepMesh == null) return;
                var parts = _gPreparedParts(prepMesh);
                if (parts == null || parts.Length == 0) return;

                LashMeshBlueprint bp = null;
                for (int pi = 0; pi < parts.Length; pi++)
                {
                    var mp = parts[pi]?.Part;
                    if (mp == null || !mp.Skinned || mp.Vertices == null || mp.Indices == null || mp.Vertices.Length < 400)
                        continue;

                    var src = mp.Vertices;
                    var buf = new LashBodyVertex[src.Length];
                    for (int vi = 0; vi < src.Length; vi++)
                    {
                        buf[vi] = new LashBodyVertex
                        {
                            Position = src[vi].Position,
                            Normal = src[vi].Normal,
                            Uv = src[vi].Uv,
                            Colour = src[vi].Colour,
                            Bones = src[vi].Bones,
                            Weights = src[vi].Weights,
                        };
                    }

                    bp = EyelashMath.ExtractBlueprint(buf, mp.Indices, bc, path);
                    if (bp != null) break;
                }

                if (bp != null && !string.IsNullOrEmpty(path))
                {
                    string key = NormalizePathKey(path);
                    if (bc <= 124) BlueprintByPath[(key, bc)] = bp;
                    BlueprintFallbackByPath.TryAdd(key, bp);
                    string fn = Path.GetFileName(key);
                    System.Threading.Interlocked.Increment(ref BlueprintsBuilt);
                    Log.Info($"Extracted eyelid lash rim on '{fn}' bc={bc} profile={bp.DefaultKind} upL={bp.LeftUpper.Length} loL={bp.LeftLower.Length} upR={bp.RightUpper.Length} loR={bp.RightLower.Length}");
                }
                else
                {
                    System.Threading.Interlocked.Increment(ref MeshesSkipped);
                }
            }
            catch (Exception e)
            {
                LastError = "PrepareMeshPostfix(" + path + "): " + e.Message;
                Log.Error(LastError);
            }
        }

        static bool IsProfileEnabled(LashProfileKind kind) => kind switch
        {
            LashProfileKind.HumanFemale => HumanFemaleOn,
            LashProfileKind.HumanMale => HumanMaleOn,
            LashProfileKind.ShekFemale => ShekFemaleOn,
            LashProfileKind.ShekMale => ShekMaleOn,
            _ => false,
        };

        // Allocate a fresh PartMaterial per character so MeitouClient's appearance blending
        // (CharacterRenderer.Blend mutating HairColour / RecordEpoch) can never cross-mutate another character.
        static PartMaterial CreateLashMaterial(Vector3 hairColour, LashProfileKind kind)
        {
            Vector3 col = EyelashMath.ComputeNaturalLashColor(hairColour, kind);
            return new PartMaterial
            {
                Shading = 2, // Native MeitouClient Hair shading (uses HairColour * DiffuseChannel, zero texture needed!)
                Description = "kls-eyelashes-3d",
                HairColour = col,
                DiffuseChannel = new Vector4(1f, 0f, 0f, 0f),
                AlphaChannel = new Vector4(1f, 0f, 0f, 0f),
                GlossMult = 0.04f,
                DoubleSided = true,
                Strands = false,
                Skin = false,
            };
        }

        static object BuildAndUploadLashMesh(CharacterContent content, LashPartGeometry geom, bool pinToHead = false, int headBone = 21)
        {
            var mv = new Vertex[geom.Vertices.Length];
            for (int i = 0; i < geom.Vertices.Length; i++)
            {
                var lv = geom.Vertices[i];
                mv[i] = new Vertex
                {
                    Position = lv.Position,
                    Normal = lv.Normal,
                    Uv = lv.Uv,
                    Tangent = lv.Tangent,
                    Colour = lv.Colour,
                    Bones = pinToHead ? (uint)headBone : lv.Bones,
                    Weights = pinToHead ? new Vector4(1f, 0f, 0f, 0f) : lv.Weights,
                };
            }

            var mp = new ModelPart
            {
                SubMeshIndex = 0,
                MaterialName = "kls-eyelashes-3d",
                Vertices = mv,
                Indices = geom.Indices,
                HasUv = true,
                HasTangents = true,
                HasColours = true,
                Skinned = true,
            };

            var model = new Model();
            model.Parts.Add(mp);

            Vector3 centre = (geom.Min + geom.Max) * 0.5f;
            float radius = 0.01f;
            for (int i = 0; i < mv.Length; i++)
            {
                float d = (mv[i].Position - centre).Length();
                if (d > radius) radius = d;
            }

            var decoded = new DecodedObjectMesh
            {
                Model = model,
                Levels = new List<MeshLodLevel> { new MeshLodLevel(0f, new List<uint[]> { geom.Indices }, null) },
                Manual = new Dictionary<int, DecodedObjectMesh>(),
                Centre = centre,
                Radius = radius,
            };

            var preparedPart = ObjectMeshCache.PreparePart(decoded, mp, keepLevels: false);
            var partsArr = new PreparedPart[] { preparedPart };
            var distArr = new float[] { 0f };

            var ctorParams = _cPreparedMesh.GetParameters();
            var args = new object[ctorParams.Length];
            for (int i = 0; i < ctorParams.Length; i++)
            {
                string pn = ctorParams[i].Name ?? "";
                var pt = ctorParams[i].ParameterType;
                if (pn == "Parts") args[i] = pt.IsArray ? (object)partsArr : new List<PreparedPart>(partsArr);
                else if (pn == "Distances") args[i] = pt.IsArray ? (object)distArr : new List<float>(distArr);
                else if (pn == "FirstMaterialName") args[i] = "kls-eyelashes-3d";
                else if (pn == "Centre") args[i] = centre;
                else if (pn == "Radius") args[i] = radius;
                else if (pn == "FileRadius") args[i] = radius;
                else args[i] = pt.IsValueType ? Activator.CreateInstance(pt) : null;
            }

            object preparedMesh = _cPreparedMesh.Invoke(args);
            return _mUpload.Invoke(content, new[] { preparedMesh });
        }

        // Harmony Postfix on CharacterContent.AddMorph(CharacterAsset asset, CharacterAppearance c, LoadedMesh body, string bodyPath)
        public static void AddMorphPostfix(CharacterContent __instance, CharacterAsset asset, CharacterAppearance c, string bodyPath)
        {
            try
            {
                if (!_bound || !On || __instance == null || asset == null || c == null) return;
                if (asset.Animal || asset.IsIcon || asset.Rig == null) return;

                // Prevent duplicate attachment
                for (int pi = 0; pi < asset.Parts.Count; pi++)
                {
                    if (asset.Parts[pi]?.Label == "kls_eyelashes_3d") return;
                }

                string path = !string.IsNullOrEmpty(bodyPath) ? bodyPath : (c.BodyMesh ?? "");
                string raceName = c.Race?.Name ?? c.Race?.StringId ?? "";
                var kind = EyelashMath.ClassifyProfile(path, raceName, c.Female);
                if (kind == LashProfileKind.None)
                {
                    System.Threading.Interlocked.Increment(ref AssetsSkippedNonHumanoid);
                    return;
                }
                if (!IsProfileEnabled(kind)) return;

                int bc = asset.Rig.BoneCount;
                LashMeshBlueprint bp = null;
                string key = NormalizePathKey(path);
                if (!BlueprintByPath.TryGetValue((key, bc), out bp)
                    && !BlueprintFallbackByPath.TryGetValue(key, out bp)) return;

                var cache = UploadedMeshCache.GetOrCreateValue(__instance);
                // AddMorph runs BEFORE LivingEyesRuntime.BuildAssetPostfix sets asset.SwayPalette = true,
                // so check for LivingEyes directly and yield to head-pinning on LEAF-cloth rigs where
                // LivingEyes keeps SwayPalette off so LEAF ClothChar runs with zero refused frames.
                bool hasLeafCloth = HasLeafClothSegments(asset.Rig);
                bool hasLivingEyes = IsLivingEyesLoaded() && bc >= 28 && bc <= 124 && !hasLeafCloth;
                bool pinToHead = hasLeafCloth || (!hasLivingEyes && !asset.SwayPalette) || bc > 124 || bp.BoneCount != bc;
                if (hasLeafCloth) System.Threading.Interlocked.Increment(ref LeafClothHeadPinned);
                int headBone = asset.HeadBone >= 0 ? asset.HeadBone : 21;
                if (pinToHead && (uint)headBone >= (uint)bc) return;
                float scale = LengthScale;
                var cacheKey = new LashUploadKey(bp, kind, scale, pinToHead ? headBone : -1);

                if (!cache.TryGetValue(cacheKey, out var loadedObj))
                {
                    var geom = EyelashMath.BuildLashGeometry(bp, kind, scale);
                    if (geom == null) return;
                    LastStrandCount = geom.StrandCount;
                    loadedObj = BuildAndUploadLashMesh(__instance, geom, pinToHead, headBone);
                    if (loadedObj != null) cache[cacheKey] = loadedObj;
                }
                if (loadedObj == null) return;

                var gpu = _pLoadedGpu.GetValue(loadedObj) as GpuObjectMesh;
                if (gpu == null) return;
                var centre = (Vector3)_pLoadedCentre.GetValue(loadedObj);
                var radius = (float)_pLoadedRadius.GetValue(loadedObj);
                var mat = CreateLashMaterial(c.HairColour, kind);

                asset.Parts.Add(new AssetPart
                {
                    Label = "kls_eyelashes_3d",
                    Mesh = gpu,
                    Shared = true,
                    Bone = -1,
                    OnHead = true,
                    Material = mat,
                    BoundsCentre = centre,
                    BoundsRadius = MathF.Max(radius, 0.35f),
                    Morphed = asset.MorphBase != 0,
                });
                System.Threading.Interlocked.Increment(ref AssetsAttached);
            }
            catch (Exception e)
            {
                LastError = "AddMorphPostfix: " + e.GetType().Name + ": " + e.Message;
                Log.Error(LastError);
            }
        }

        public static string BuildStatusJson()
        {
            return JsonSerializer.Serialize(new
            {
                ok = true,
                version = Version,
                on = On,
                human_female = HumanFemaleOn,
                human_male = HumanMaleOn,
                shek_female = ShekFemaleOn,
                shek_male = ShekMaleOn,
                length_scale = Math.Round(LengthScale, 2),
                blueprints = BlueprintsBuilt,
                meshes_skipped = MeshesSkipped,
                attached = AssetsAttached,
                skipped_non_humanoid = AssetsSkippedNonHumanoid,
                leaf_detected = _leafProbeState == 2,
                leaf_cloth_pinned = LeafClothHeadPinned,
                strands_per_head = LastStrandCount,
                error = LastError,
            });
        }

        static Func<object, TProp> MakeObjPropGetter<TProp>(Type ownerType, PropertyInfo pi)
        {
            var dm = new DynamicMethod("pget_" + pi.Name, typeof(TProp), new[] { typeof(object) }, ownerType, true);
            var il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, ownerType);
            il.Emit(OpCodes.Callvirt, pi.GetGetMethod(true));
            il.Emit(OpCodes.Ret);
            return (Func<object, TProp>)dm.CreateDelegate(typeof(Func<object, TProp>));
        }
    }
}
