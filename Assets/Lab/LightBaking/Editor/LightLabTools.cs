using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace APC.Lab.Editor
{
    /// <summary>
    /// 라이트 베이킹 실험실 (2026-12-01). 실행 중에 조립되는 부지를 정적 씬으로 옮겨 유니티 기본 굽기를 돌려 본다.
    /// 1) Game 씬 Play 중 [부지 스냅샷] — 보이는 MeshRenderer를 기록, 런타임 메시 · 재질은 에셋으로 저장 (Snap/)
    /// 2) [실험 씬 만들기] — 메시마다 UV2(라이트맵 UV) 사본, 납작하고 넓은 바닥은 평면 투영 UV2, 정적 씬 LightLab_Site
    /// 3) [굽기 프리셋] — 설정을 바꿔 굽고, 끝나면 화면 · 라이트맵 · 섀도마스크를 LightLabShots/ 에 PNG로
    /// Snap · Scenes · LightLabShots는 다시 만들 수 있어 git에서 뺀다.
    /// </summary>
    public static class LightLabTools
    {
        const string Root = "Assets/Lab/LightBaking";
        const string Snap = Root + "/Snap";
        const string ScenePath = Root + "/Scenes/LightLab_Site.unity";
        static string ShotDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../LightLabShots"));

        // ───────── 1) 스냅샷 ─────────
        [MenuItem("APC/Lab/Light Baking/1. 부지 스냅샷 (Game Play 중)")]
        static void SnapshotMenu()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("[LightLab] Game 씬을 Play한 상태에서 누른다."); return; }
            Debug.Log(Snapshot());
        }

        public static string Snapshot()
        {
            EnsureFolder(Snap);
            var site = GameObject.Find("Site");
            var savedMesh = new Dictionary<Mesh, string>();
            var savedMat = new Dictionary<Material, string>();
            var sb = new StringBuilder();
            var n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled || r.forceRenderingOff || !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                    if (r.GetComponentInParent<Canvas>() != null || r.GetComponentInParent<Characters.PlayerSetup>() != null) continue;
                    var shader = r.sharedMaterial != null ? r.sharedMaterial.shader.name : "";
                    if (shader.StartsWith("TextMeshPro") || shader == "APC/BakedShadow") continue;
                    if (!savedMesh.TryGetValue(mf.sharedMesh, out var meshKey))
                        savedMesh[mf.sharedMesh] = meshKey = KeyOrSave(mf.sharedMesh, $"{Snap}/mesh_{savedMesh.Count}_{Clean(mf.sharedMesh.name)}.asset", m => Object.Instantiate(m));
                    var mats = new List<string>();
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) { mats.Add(""); continue; }
                        if (!savedMat.TryGetValue(m, out var matKey))
                            savedMat[m] = matKey = KeyOrSave(m, $"{Snap}/mat_{savedMat.Count}_{Clean(m.name)}.mat", x => new Material(x));
                        mats.Add(matKey);
                    }
                    var t = r.transform;
                    var group = t.root.name;
                    if (site != null && t.IsChildOf(site.transform))
                    {
                        var g = t;
                        while (g.parent != null && g.parent != site.transform && g.parent.parent != site.transform) g = g.parent;
                        group = g.name;
                    }
                    var M = t.localToWorldMatrix;
                    sb.Append(group).Append('\t').Append(t.name).Append('\t').Append(meshKey).Append('\t').Append(string.Join(";", mats)).Append('\t');
                    for (var i = 0; i < 16; i++) sb.Append(M[i].ToString("R", CultureInfo.InvariantCulture)).Append(i < 15 ? "," : "");
                    sb.Append('\t').Append((int)r.shadowCastingMode).Append('\t').Append(t.gameObject.layer).Append('\n');
                    n++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            File.WriteAllText($"{Snap}/site_snapshot.tsv", sb.ToString());
            return $"[LightLab] 스냅샷: 렌더러 {n}, 메시 {savedMesh.Count}, 재질 {savedMat.Count} → {Snap}. Play를 멈추고 [2. 실험 씬 만들기].";
        }

        static string KeyOrSave<T>(T obj, string savePath, System.Func<T, T> copy) where T : Object
        {
            var path = AssetDatabase.GetAssetPath(obj);
            if (!string.IsNullOrEmpty(path)) return path + "#" + obj.name;
            var c = copy(obj);
            c.name = obj.name;
            AssetDatabase.CreateAsset(c, savePath);
            return savePath + "#" + c.name;
        }

        // ───────── 2) 실험 씬 ─────────
        [MenuItem("APC/Lab/Light Baking/2. 실험 씬 만들기")]
        static void BuildMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[LightLab] Play를 멈추고 누른다."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(BuildScene());
        }

        public static string BuildScene()
        {
            var lines = File.ReadAllLines($"{Snap}/site_snapshot.tsv");
            AssetDatabase.DeleteAsset(Snap + "/UV2"); // 스냅샷이 바뀌면 번호가 어긋나므로 새로
            EnsureFolder(Snap + "/UV2");
            EnsureFolder(Root + "/Scenes");
            var uv2 = new Dictionary<string, Mesh>();
            var cache = new Dictionary<string, Object>();
            var planar = 0;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var site = new GameObject("Site").transform;
            var groups = new Dictionary<string, Transform>();
            foreach (var line in lines)
            {
                var c = line.Split('\t');
                if (!uv2.TryGetValue(c[2], out var mesh))
                {
                    var src = Load<Mesh>(c[2], cache);
                    if (src == null) continue;
                    if (src.uv2.Length > 0 && AssetDatabase.GetAssetPath(src).StartsWith("Library/")) mesh = src; // 기본 큐브 등은 UV2가 있다
                    else
                    {
                        var path = $"{Snap}/UV2/{uv2.Count}_{Clean(src.name)}.asset";
                        mesh = Object.Instantiate(src);
                        mesh.name = src.name;
                        Unwrapping.GenerateSecondaryUVSet(mesh);
                        if (PlanarUv2(mesh)) planar++;
                        AssetDatabase.CreateAsset(mesh, path);
                    }
                    uv2[c[2]] = mesh;
                }
                if (!groups.TryGetValue(c[0], out var parent))
                {
                    parent = groups[c[0]] = new GameObject(c[0]).transform;
                    parent.SetParent(site, false);
                }
                var mats = new List<Material>();
                foreach (var key in c[3].Split(';')) mats.Add(string.IsNullOrEmpty(key) ? null : Load<Material>(key, cache));
                var f = c[4].Split(',');
                var M = new Matrix4x4();
                for (var i = 0; i < 16; i++) M[i] = float.Parse(f[i], CultureInfo.InvariantCulture);
                var go = new GameObject(c[1]);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(M.GetColumn(3), M.rotation);
                go.transform.localScale = M.lossyScale;
                go.layer = int.Parse(c[6]);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats.ToArray();
                r.shadowCastingMode = (UnityEngine.Rendering.ShadowCastingMode)int.Parse(c[5]);
            }
            AssetDatabase.SaveAssets();

            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.957f, 0.839f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, 330f, 0f);
            RenderSettings.sun = sun;
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 10f;
            cam.farClipPlane = 200f;
            cam.transform.SetPositionAndRotation(new Vector3(20.8f, 16.22f, -23.2f), Quaternion.Euler(45f, 315f, 0f)); // Game 카메라와 같은 자리
            var wide = new GameObject("Wide Camera").AddComponent<Camera>();
            wide.orthographic = true;
            wide.orthographicSize = 26f;
            wide.farClipPlane = 300f;
            wide.enabled = false;
            wide.transform.SetPositionAndRotation(new Vector3(12.8f, 16.22f, -15.2f), Quaternion.Euler(45f, 315f, 0f));
            EditorSceneManager.SaveScene(scene, ScenePath);
            return $"[LightLab] 실험 씬 {ScenePath}: 렌더러 {lines.Length}, UV2 사본 {uv2.Count} (평면 투영 {planar}). [3. 굽기 프리셋]으로 굽는다.";
        }

        /// <summary>납작하고 넓은 메시(바닥 · 잔디판)는 위에서 내려다본 평면 UV2 — 타일마다 조각이 잘리면 이음매 격자가 생긴다. 옆 · 아랫면은 구석 한 점.</summary>
        static bool PlanarUv2(Mesh m)
        {
            var b = m.bounds;
            if (b.size.y > 0.35f || b.size.x * b.size.z < 8f) return false;
            var v = m.vertices;
            var n = m.normals;
            var s = Mathf.Max(b.size.x, b.size.z);
            var uv = new Vector2[v.Length];
            for (var i = 0; i < v.Length; i++)
                uv[i] = n.Length == v.Length && n[i].y < 0.5f ? new Vector2(0.99f, 0.99f) : new Vector2((v[i].x - b.min.x) / s * 0.97f, (v[i].z - b.min.z) / s * 0.97f);
            m.uv2 = uv;
            return true;
        }

        // ───────── 3) 굽기 ─────────
        struct Preset
        {
            public string name;
            public float res, background, sunIntensity, sunPitch, sunYaw, aoDistance;
            public bool smallToProbes;
        }

        static readonly Preset Base = new() { name = "A_Base", res = 10, background = 0.25f, sunIntensity = 1.5f, sunPitch = 50, sunYaw = 330, aoDistance = 1f };

        [MenuItem("APC/Lab/Light Baking/3. 굽기 A — 게임 그대로 (기준)")]
        static void BakeA() => Bake(Base);

        [MenuItem("APC/Lab/Light Baking/3. 굽기 B — 노출 맞춤 (해 1.1)")]
        static void BakeB() { var p = Base; p.name = "B_Exposure"; p.sunIntensity = 1.1f; p.aoDistance = 1.5f; Bake(p); }

        [MenuItem("APC/Lab/Light Baking/3. 굽기 C — 해를 옆으로 (그림자가 보이게)")]
        static void BakeC() { var p = Base; p.name = "C_SideSun"; p.sunIntensity = 1.1f; p.aoDistance = 1.5f; p.sunYaw = 20f; Bake(p); }

        [MenuItem("APC/Lab/Light Baking/3. 굽기 D — 작은 소품은 라이트 프로브 (아틀라스 아끼기)")]
        static void BakeD() { var p = Base; p.name = "D_Probes"; p.res = 16; p.background = 0.3f; p.sunIntensity = 1.1f; p.aoDistance = 1.5f; p.sunYaw = 345f; p.sunPitch = 55f; p.smallToProbes = true; Bake(p); }

        static void Bake(Preset p)
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            var path = $"{Root}/LS_{p.name}.lighting";
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (ls == null) { ls = new LightingSettings(); AssetDatabase.CreateAsset(ls, path); }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.lightmapResolution = p.res;
            ls.lightmapPadding = 2;
            ls.lightmapMaxSize = 2048;
            ls.mixedBakeMode = MixedLightingMode.Shadowmask;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            ls.ao = true;
            ls.aoMaxDistance = p.aoDistance;
            ls.maxBounces = 2;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 256;
            ls.environmentSampleCount = 256;
            ls.lightmapCompression = LightmapCompression.HighQuality;
            EditorUtility.SetDirty(ls);
            Lightmapping.lightingSettings = ls;

            var sun = RenderSettings.sun;
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            sun.intensity = p.sunIntensity;
            sun.shadowAngle = 2f;
            sun.transform.rotation = Quaternion.Euler(p.sunPitch, p.sunYaw, 0f);

            foreach (Transform g in GameObject.Find("Site").transform)
            {
                var moving = g.name.StartsWith("InboundTruck") || g.name.StartsWith("TruckWaitSlot");
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var b = r.bounds.size;
                    var small = p.smallToProbes && b.x * b.z < 4f && b.y > 0.05f && b.y < 2.2f && g.name != "Walls";
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, moving ? 0 : StaticEditorFlags.ContributeGI);
                    r.receiveGI = moving || small ? ReceiveGI.LightProbes : ReceiveGI.Lightmaps;
                    var so = new SerializedObject(r);
                    so.FindProperty("m_ScaleInLightmap").floatValue = g.name == "Background" ? p.background : 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            var old = GameObject.Find("LightProbes");
            if (old != null) Object.DestroyImmediate(old);
            if (p.smallToProbes)
            {
                var points = new List<Vector3>();
                for (var x = 0f; x <= 50f; x += 3f)
                    for (var z = -36f; z <= 50f; z += 3f) { points.Add(new Vector3(x, 0.6f, z)); points.Add(new Vector3(x, 2.6f, z)); }
                new GameObject("LightProbes").AddComponent<LightProbeGroup>().probePositions = points.ToArray();
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            void Done()
            {
                Lightmapping.bakeCompleted -= Done;
                watch.Stop();
                Debug.Log($"[LightLab] {p.name} 굽기 {watch.Elapsed.TotalSeconds:F0}초\n{Stats()}\n{Capture(p.name)}");
            }
            Lightmapping.bakeCompleted += Done;
            Lightmapping.BakeAsync();
        }

        [MenuItem("APC/Lab/Light Baking/4. 지금 씬 찍기 · 라이트맵 PNG 내보내기")]
        static void CaptureMenu() => Debug.Log(Stats() + "\n" + Capture("Now"));

        /// <summary>라이트맵 장수 · 크기 · 포맷 · 아틀라스 사용률.</summary>
        public static string Stats()
        {
            var sb = new StringBuilder();
            var lms = LightmapSettings.lightmaps;
            sb.Append($"라이트맵 {lms.Length}장\n");
            var used = new float[lms.Length];
            var lit = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.lightmapIndex >= 0 && r.lightmapIndex < lms.Length) { used[r.lightmapIndex] += r.lightmapScaleOffset.x * r.lightmapScaleOffset.y; lit++; }
            for (var i = 0; i < lms.Length; i++)
            {
                var c = lms[i].lightmapColor;
                var m = lms[i].shadowMask;
                sb.Append($"  [{i}] 색 {c.width}x{c.height} {c.format}");
                if (m != null) sb.Append($" · 섀도마스크 {m.format}");
                sb.Append($" · 사용 {used[i] * 100f:F0}%\n");
            }
            sb.Append($"라이트맵 받는 렌더러 {lit}");
            return sb.ToString();
        }

        /// <summary>Main · Wide 카메라 화면과 라이트맵 · 섀도마스크를 사람이 볼 수 있는 PNG로.</summary>
        public static string Capture(string tag)
        {
            Directory.CreateDirectory(ShotDir);
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                var wide = cam.name.StartsWith("Wide");
                int w = wide ? 1600 : 1080, h = wide ? 1600 : 1920;
                var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
                Save(rt, $"{tag}_{(wide ? "wide" : "game")}.png");
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            var lms = LightmapSettings.lightmaps;
            for (var i = 0; i < lms.Length; i++)
            {
                ExportLightmap(lms[i].lightmapColor, $"{tag}_lm{i}_color.png", true);
                ExportLightmap(lms[i].shadowMask, $"{tag}_lm{i}_shadowmask.png", false);
            }
            return $"찍음 → {ShotDir}";
        }

        static void Save(RenderTexture rt, string file)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(ShotDir, file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        /// <summary>압축 · 인코딩된 라이트맵을 무압축 · 읽기 가능 사본으로 다시 가져와 감마만 적용해 PNG로 (색 = 빛의 세기 그대로, 1 넘으면 잘림).</summary>
        static void ExportLightmap(Texture2D t, string file, bool color)
        {
            if (t == null) return;
            var src = AssetDatabase.GetAssetPath(t);
            var tmp = $"{Root}/_view{Path.GetExtension(src)}";
            AssetDatabase.CopyAsset(src, tmp);
            var imp = (TextureImporter)AssetImporter.GetAtPath(tmp);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.isReadable = true;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            var format = color ? TextureImporterFormat.RGBAHalf : TextureImporterFormat.RGBA32;
            var ps = imp.GetDefaultPlatformTextureSettings();
            ps.format = format;
            imp.SetPlatformTextureSettings(ps);
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = format;
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
            var readable = AssetDatabase.LoadAssetAtPath<Texture2D>(tmp);
            var px = readable.GetPixels();
            for (var i = 0; i < px.Length; i++)
            {
                var c = px[i];
                px[i] = color ? new Color(Mathf.Pow(Mathf.Clamp01(c.r), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 1f / 2.2f), 1f) : new Color(c.r, c.g, c.b, 1f);
            }
            var o = new Texture2D(readable.width, readable.height, TextureFormat.RGBA32, false);
            o.SetPixels(px);
            o.Apply();
            File.WriteAllBytes(Path.Combine(ShotDir, file), o.EncodeToPNG());
            Object.DestroyImmediate(o);
            AssetDatabase.DeleteAsset(tmp);
        }

        // ───────── 공통 ─────────
        static T Load<T>(string key, Dictionary<string, Object> cache) where T : Object
        {
            if (cache.TryGetValue(key, out var hit)) return hit as T;
            var h = key.IndexOf('#'); // 이름에 '#'이 들어갈 수 있다 (fbx 재질 "Material #60") → 첫 '#'에서 자른다
            var path = key[..h];
            var name = key[(h + 1)..];
            Object found = null;
            if (path.StartsWith("Library/")) found = typeof(T) == typeof(Mesh) ? Resources.GetBuiltinResource<Mesh>(name + ".fbx") : null;
            else foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is T && o.name == name) { found = o; break; }
            cache[key] = found;
            return found as T;
        }

        static string Clean(string s) => Regex.Replace(s, "[^A-Za-z0-9_]", "_");

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
