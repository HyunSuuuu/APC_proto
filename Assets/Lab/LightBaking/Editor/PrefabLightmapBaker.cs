using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace APC.Lab.Editor
{
    /// <summary>
    /// 프리팹 하나를 빈 씬에서 따로 구워 `PrefabLightmap`에 담는다 (실험, 2026-12-01).
    /// 원본 프리팹은 건드리지 않고 `Assets/Lab/LightBaking/Prefabs/이름_LM.prefab` 사본에 굽는다.
    /// UV2(라이트맵 UV)가 없는 메시는 실험용 사본 메시에 자동 펼침 — 실제 적용 땐 fbx `Generate Lightmap UVs`를 켠다.
    /// 굽는 씬 `_Bake_이름.unity`는 남겨 둔다 (Lighting 창 · Baked Lightmap 보기로 그대로 볼 수 있게).
    /// </summary>
    public static class PrefabLightmapBaker
    {
        const string Dir = "Assets/Lab/LightBaking/Prefabs";
        static readonly Vector3 SunEuler = new(50f, 330f, 0f);     // Game 씬 Directional Light와 같게
        static readonly Color SunColor = new(1f, 0.957f, 0.839f);
        const float SunIntensity = 1.5f;

        [MenuItem("APC/Lab/Light Baking/Bake Selected Prefab (AO · 하늘빛만, 움직이는 물체)")]
        static void BakeAoMenu() => BakeSelection(false);

        [MenuItem("APC/Lab/Light Baking/Bake Selected Prefab (해까지, 고정 배경)")]
        static void BakeSunMenu() => BakeSelection(true);

        static void BakeSelection(bool sunBaked)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var go in Selection.gameObjects)
            {
                var path = AssetDatabase.GetAssetPath(go);
                if (path.EndsWith(".prefab")) Debug.Log(Bake(path, sunBaked, 20f, 0f));
            }
        }

        /// <summary>굽고 결과 요약을 돌려준다. 열린 씬 구성은 끝나면 되돌린다 (저장 안 된 변경은 호출 전에 저장할 것).</summary>
        public static string Bake(string prefabPath, bool sunBaked, float resolution, float placementYaw)
        {
            EnsureFolder(Dir);
            EnsureFolder(Dir + "/Meshes");
            var name = Path.GetFileNameWithoutExtension(prefabPath);
            var copyPath = $"{Dir}/{name}_LM.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(copyPath) == null) AssetDatabase.CopyAsset(prefabPath, copyPath);

            // 1) 바닥 타일(FloorArt)은 미리 한 메시로 합치고 위에서 내려다본 평면 UV2 — 타일마다 라이트맵 조각이 잘리면 이음매 격자가 생긴다
            var contents = PrefabUtility.LoadPrefabContents(copyPath);
            var floor = contents.transform.Find("FloorArt");
            var merged = floor != null && floor.childCount > 1 ? MergeFloor(floor, name) : 0;
            // UV2 없는 메시 → 실험용 사본 메시 (자동 펼침)
            var swapped = 0;
            foreach (var filter in contents.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0 || mesh.uv2.Length > 0) continue; // 글자(TMP) 메시는 비어 있음
                var meshPath = $"{Dir}/Meshes/{Sanitize(mesh.name)}_uv2.asset";
                var copy = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (copy == null)
                {
                    copy = ReadableCopy(mesh);
                    Unwrapping.GenerateSecondaryUVSet(copy);
                    AssetDatabase.CreateAsset(copy, meshPath);
                }
                filter.sharedMesh = copy;
                swapped++;
            }
            PrefabUtility.SaveAsPrefabAsset(contents, copyPath);
            PrefabUtility.UnloadPrefabContents(contents);

            // 2) 빈 씬: 프리팹 + 바닥판(접촉 AO · 반사광용, 저장 안 함) + 해
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(copyPath), scene);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var renderers = new List<MeshRenderer>();
            var bounds = new Bounds();
            foreach (var r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                if (r.sharedMaterial != null && r.sharedMaterial.shader.name.StartsWith("TextMeshPro")) continue;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI);
                r.receiveGI = ReceiveGI.Lightmaps;
                if (renderers.Count == 0) bounds = r.bounds; else bounds.Encapsulate(r.bounds);
                renderers.Add(r);
            }

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "BakeGround";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.position = new Vector3(bounds.center.x, bounds.min.y - 0.02f, bounds.center.z);
            ground.transform.localScale = Vector3.one * 8f; // 80m
            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.86f, 0.86f, 0.84f) };
            var groundRenderer = ground.GetComponent<MeshRenderer>();
            groundRenderer.sharedMaterial = groundMat;
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.ContributeGI);
            var so = new SerializedObject(groundRenderer);
            so.FindProperty("m_ScaleInLightmap").floatValue = 0.05f;
            so.ApplyModifiedPropertiesWithoutUndo();

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = SunColor;
            sun.intensity = SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowAngle = 3f;
            sun.lightmapBakeType = sunBaked ? LightmapBakeType.Baked : LightmapBakeType.Mixed;
            // 해까지 구우면 그림자 방향이 프리팹에 박힌다 → 게임에서 놓일 회전(placementYaw)만큼 해를 거꾸로 돌려 굽는다
            sun.transform.rotation = Quaternion.Euler(0f, -placementYaw, 0f) * Quaternion.Euler(SunEuler);
            RenderSettings.sun = sun;

            var settings = new LightingSettings
            {
                bakedGI = true,
                realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                mixedBakeMode = MixedLightingMode.IndirectOnly, // Mixed 해 = 간접광만 구움 (직접광은 실시간)
                lightmapResolution = resolution,
                lightmapPadding = 4,
                lightmapMaxSize = 1024,
                directionalityMode = LightmapsMode.NonDirectional,
                ao = true,
                aoMaxDistance = 1.5f,
                aoExponentIndirect = 1f,
                aoExponentDirect = 0f,
                maxBounces = 2,
                directSampleCount = 32,
                indirectSampleCount = 256,
                environmentSampleCount = 256,
                lightmapCompression = LightmapCompression.HighQuality,
            };
            Lightmapping.lightingSettings = settings;
            var scenePath = $"{Dir}/_Bake_{name}.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var ok = Lightmapping.Bake();
            watch.Stop();

            // 3) 결과: 쓴 라이트맵만 프리팹 옆에 복사 + 렌더러별 번호 · 위치
            var lightmaps = LightmapSettings.lightmaps;
            var textures = new List<Texture2D>();
            var remap = new Dictionary<int, int>();
            var entries = new List<PrefabLightmap.Entry>();
            foreach (var r in renderers)
            {
                if (r.lightmapIndex < 0 || r.lightmapIndex >= lightmaps.Length) continue;
                if (!remap.TryGetValue(r.lightmapIndex, out var local))
                {
                    local = textures.Count;
                    var src = AssetDatabase.GetAssetPath(lightmaps[r.lightmapIndex].lightmapColor);
                    var dst = $"{Dir}/{name}_LM{local}{Path.GetExtension(src)}";
                    AssetDatabase.DeleteAsset(dst);
                    AssetDatabase.CopyAsset(src, dst);
                    textures.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(dst));
                    remap[r.lightmapIndex] = local;
                }
                entries.Add(new PrefabLightmap.Entry { renderer = r, index = local, scaleOffset = r.lightmapScaleOffset });
            }
            if (!instance.TryGetComponent<PrefabLightmap>(out var component)) component = instance.AddComponent<PrefabLightmap>();
            component.Set(textures.ToArray(), entries.ToArray(), sunBaked, placementYaw);
            PrefabUtility.ApplyPrefabInstance(instance, InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(scene);

            var size = textures.Count > 0 ? $"{textures[0].width}x{textures[0].height}" : "-";
            var summary = $"{name}: ok={ok} {watch.ElapsedMilliseconds}ms renderers={entries.Count}/{renderers.Count} lightmaps={textures.Count} ({size}) uv2Swapped={swapped} floorMerged={merged} sunBaked={sunBaked} yaw={placementYaw} → {copyPath}";
            if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
            return summary;
        }

        /// <summary>
        /// FloorArt 아래 타일을 머티리얼별로 한 메시로 합쳐(ModuleFloor.Combine을 에디터에서 미리) 평면 UV2를 준다. 원본 타일은 지운다 (사본 프리팹).
        /// 윗면은 0~0.97 평면 투영, 옆 · 아랫면(안 보임)은 구석 한 점.
        /// </summary>
        static int MergeFloor(Transform floor, string prefabName)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var sources = new List<GameObject>();
            var toFloor = floor.worldToLocalMatrix;
            foreach (var filter in floor.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var r) || r.sharedMaterial == null || filter.sharedMesh.subMeshCount != 1) continue;
                if (!groups.TryGetValue(r.sharedMaterial, out var list)) groups[r.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = ReadableCopy(filter.sharedMesh), transform = toFloor * filter.transform.localToWorldMatrix });
                sources.Add(filter.gameObject);
            }
            var made = 0;
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = $"{prefabName}_Floor_{Sanitize(pair.Key.name)}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                var v = mesh.vertices;
                var n = mesh.normals;
                var b = mesh.bounds;
                var s = Mathf.Max(b.size.x, b.size.z);
                var uv = new Vector2[v.Length];
                for (var i = 0; i < v.Length; i++)
                    uv[i] = n[i].y < 0.5f ? new Vector2(0.99f, 0.99f) : new Vector2((v[i].x - b.min.x) / s * 0.97f, (v[i].z - b.min.z) / s * 0.97f);
                mesh.uv2 = uv;
                var path = $"{Dir}/Meshes/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(floor, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
                made++;
            }
            foreach (var go in sources) Object.DestroyImmediate(go);
            return made;
        }

        /// <summary>에디터에선 Read/Write가 꺼진 fbx 메시도 Instantiate로 꼭짓점까지 복사된다.</summary>
        static Mesh ReadableCopy(Mesh mesh)
        {
            var copy = Object.Instantiate(mesh);
            copy.name = mesh.name;
            return copy;
        }

        static string Sanitize(string s) => System.Text.RegularExpressions.Regex.Replace(s, "[^A-Za-z0-9_]", "_");

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
