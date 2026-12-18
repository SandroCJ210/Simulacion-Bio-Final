using System.IO;
using System.Linq;
using Cardumen.Preview;
using Cardumen.View;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Cardumen.EditorTools
{
    /// <summary>
    /// Construye de forma reproducible la escena de demostración del océano y sus recursos:
    /// materiales, ajustes de importación de los modelos, Animator Controllers, prefabs,
    /// perfil de Volume y la escena Assets/Scenes/Demo_OceanoAbierto.unity.
    /// Menú: Cardumen > Construir demo del océano. Por línea de comandos:
    ///   Unity -batchmode -projectPath . -executeMethod Cardumen.EditorTools.OceanDemoBuilder.BuildAndCapture -quit
    /// </summary>
    public static class OceanDemoBuilder
    {
        const string Ocean = "Assets/Art/Ocean";
        const string Materials = Ocean + "/Materials";
        const string Settings = Ocean + "/Settings";
        const string Shaders = Ocean + "/Shaders";
        const string Prefabs = "Assets/Art/Prefabs";
        const string Controllers = "Assets/Art/Animation";
        const string ScenePath = "Assets/Scenes/Demo_OceanoAbierto.unity";
        const string MarlinFbx = "Assets/Art/Marlin/Marlin.fbx";
        const string SardineFbx = "Assets/Art/Sardine/Sardine.fbx";

        // Geometría de la demo (coordenadas globales; la simulación está centrada en el origen,
        // volumen de 50 × 24 × 50 → Y en [-12, 12]).
        const float SurfaceY = 22f;
        const float DeepY = -45f;
        const int DemoPrey = 150;
        const int DemoPredators = 2;

        [MenuItem("Cardumen/Construir demo del océano")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            foreach (var f in new[] { Materials, Settings, Prefabs, Controllers })
                EnsureFolder(f);

            CheckShaders();
            ConfigureTextures();

            Material marlinMat = LitMaterial(Materials + "/M_Marlin.mat", "Assets/Art/Marlin/Textures/Marlin_", true);
            Material sardineMat = LitMaterial(Materials + "/M_Sardine.mat", "Assets/Art/Sardine/Textures/Sardine_", false);
            ConfigureModel(MarlinFbx, marlinMat, "M_Marlin", optimize: false);
            ConfigureModel(SardineFbx, sardineMat, "M_Sardine", optimize: true);

            var marlinController = BuildMarlinController();
            var sardineController = BuildSardineController();

            GameObject sardinePrefab = FishPrefab(SardineFbx, Prefabs + "/Sardine.prefab", sardineController, sardineMat,
                typeof(SardineSwimAnimator), AnimatorCullingMode.CullCompletely, sardine: true);
            GameObject marlinPrefab = FishPrefab(MarlinFbx, Prefabs + "/Marlin.prefab", marlinController, marlinMat,
                typeof(MarlinAnimatorView), AnimatorCullingMode.CullUpdateTransforms, sardine: false);

            Material sky = ShaderMaterial(Materials + "/M_UnderwaterSky.mat", Shaders + "/UnderwaterSkybox.shader");
            Material water = ShaderMaterial(Materials + "/M_WaterSurface.mat", Shaders + "/WaterSurface.shadergraph");
            Material shafts = ShaderMaterial(Materials + "/M_LightShafts.mat", Shaders + "/LightShafts.shader");
            Material plankton = ShaderMaterial(Materials + "/M_Plankton.mat", Shaders + "/SoftParticleAdditive.shader");
            plankton.SetColor("_Tint", new Color(0.75f, 0.95f, 1f, 1f));
            Material burst = ShaderMaterial(Materials + "/M_CaptureBurst.mat", Shaders + "/SoftParticleAdditive.shader");
            burst.SetColor("_Tint", new Color(1.6f, 1.75f, 1.8f, 1f));
            burst.SetFloat("_Softness", 1.5f);

            VolumeProfile profile = BuildVolumeProfile();
            GameObject environment = EnvironmentPrefab(sky, water, shafts, plankton, burst, profile);
            GameObject cameraPrefab = CameraPrefab();

            BuildScene(environment, cameraPrefab, sardinePrefab, marlinPrefab, sky);
            AssetDatabase.SaveAssets();
            Debug.Log("OCEAN_BUILD_OK " + ScenePath);
        }

        /// <summary>Para la línea de comandos: construye y genera capturas de verificación.</summary>
        public static void BuildAndCapture()
        {
            Build();
            CaptureVerification();
        }

        // ------------------------------------------------------------------ utilidades
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void CheckShaders()
        {
            foreach (var p in new[] { "/WaterSurface.shadergraph", "/UnderwaterSkybox.shader", "/LightShafts.shader", "/SoftParticleAdditive.shader" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + p);
                if (shader == null)
                {
                    Debug.LogError("OCEAN_SHADER_MISSING " + p);
                    continue;
                }
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                    Debug.Log($"OCEAN_SHADER_MSG {p} {m.severity} {m.message} (línea {m.line})");
                Debug.Log($"OCEAN_SHADER {p} name={shader.name} error={ShaderUtil.ShaderHasError(shader)}");
            }
        }

        static T LoadOrCreate<T>(string path, System.Func<T> create) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void ConfigureTextures()
        {
            void Tex(string path, bool srgb, bool normal, int maxSize)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti))
                {
                    Debug.LogWarning("Textura no encontrada: " + path);
                    return;
                }
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb && !normal;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.maxTextureSize = maxSize;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            Tex("Assets/Art/Marlin/Textures/Marlin_BaseColor.png", true, false, 2048);
            Tex("Assets/Art/Marlin/Textures/Marlin_MetallicSmoothness.png", false, false, 1024);
            Tex("Assets/Art/Marlin/Textures/Marlin_Normal.png", false, true, 2048);
            Tex("Assets/Art/Sardine/Textures/Sardine_BaseColor.png", true, false, 1024);
            Tex("Assets/Art/Sardine/Textures/Sardine_MetallicSmoothness.png", false, false, 512);
        }

        static Material LitMaterial(string path, string texPrefix, bool hasNormal)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var mat = LoadOrCreate(path, () => new Material(lit));
            mat.shader = lit;
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPrefix + "BaseColor.png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPrefix + "MetallicSmoothness.png"));
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            if (hasNormal)
            {
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPrefix + "Normal.png"));
                mat.SetFloat("_BumpScale", 0.8f);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material ShaderMaterial(string path, string shaderPath)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            var mat = LoadOrCreate(path, () => new Material(shader));
            if (shader != null)
                mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ modelos y animación
        static void ConfigureModel(string path, Material material, string materialName, bool optimize)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.motionNodeName = "";
            mi.optimizeGameObjects = optimize;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), materialName), material);
            mi.SaveAndReimport();

            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                int bar = c.name.LastIndexOf('|');
                if (bar >= 0)
                    c.name = c.name.Substring(bar + 1);
                c.loopTime = c.name.StartsWith("Swim");
                c.loopPose = false;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
            Debug.Log($"OCEAN_MODEL {path} clips=[{string.Join(", ", clips.Select(c => c.name + (c.loopTime ? " (loop)" : "")))}]");
        }

        static AnimationClip Clip(string fbx, string name)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == name);
            if (clip == null)
                Debug.LogError($"Clip {name} no encontrado en {fbx}");
            return clip;
        }

        static AnimatorController NewController(string path, params (string name, AnimatorControllerParameterType type, float value)[] parameters)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null)
                AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var p in parameters)
                ac.AddParameter(p.name, p.type);
            var ps = ac.parameters;
            foreach (var p in ps)
            {
                var def = parameters.First(x => x.name == p.name);
                if (p.type == AnimatorControllerParameterType.Float)
                    p.defaultFloat = def.value;
            }
            ac.parameters = ps;
            return ac;
        }

        static AnimatorController BuildSardineController()
        {
            var ac = NewController(Controllers + "/SardineAnimator.controller",
                ("SwimSpeed", AnimatorControllerParameterType.Float, 1f),
                ("SwimIntensity", AnimatorControllerParameterType.Float, 1f),
                ("CycleOffset", AnimatorControllerParameterType.Float, 0f));
            var state = ac.CreateBlendTreeInController("Swim", out BlendTree tree, 0);
            tree.name = "SwimIntensity";
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "SwimIntensity";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip(SardineFbx, "Swim_Glide"), 0.35f);
            tree.AddChild(Clip(SardineFbx, "Swim"), 1f);
            tree.AddChild(Clip(SardineFbx, "Swim_Burst"), 1.8f);
            state.speedParameterActive = true;
            state.speedParameter = "SwimSpeed";
            state.cycleOffsetParameterActive = true;
            state.cycleOffsetParameter = "CycleOffset";
            EditorUtility.SetDirty(ac);
            return ac;
        }

        static AnimatorController BuildMarlinController()
        {
            var ac = NewController(Controllers + "/MarlinAnimator.controller",
                ("SwimSpeed", AnimatorControllerParameterType.Float, 1f),
                ("CycleOffset", AnimatorControllerParameterType.Float, 0f),
                ("Attack", AnimatorControllerParameterType.Trigger, 0f),
                ("Bite", AnimatorControllerParameterType.Trigger, 0f));
            var sm = ac.layers[0].stateMachine;
            var swim = sm.AddState("Swim");
            swim.motion = Clip(MarlinFbx, "Swim");
            swim.speedParameterActive = true;
            swim.speedParameter = "SwimSpeed";
            swim.cycleOffsetParameterActive = true;
            swim.cycleOffsetParameter = "CycleOffset";
            sm.defaultState = swim;

            void Action(string name, float exitTime, float blendIn)
            {
                var s = sm.AddState(name);
                s.motion = Clip(MarlinFbx, name);
                var enter = sm.AddAnyStateTransition(s);
                enter.AddCondition(AnimatorConditionMode.If, 0f, name);
                enter.hasExitTime = false;
                enter.duration = blendIn;
                enter.canTransitionToSelf = false;
                var back = s.AddTransition(swim);
                back.hasExitTime = true;
                back.exitTime = exitTime;
                back.duration = 0.15f;
            }
            Action("Attack", 0.88f, 0.12f);
            Action("Bite", 0.85f, 0.06f);
            EditorUtility.SetDirty(ac);
            return ac;
        }

        static GameObject FishPrefab(string fbx, string prefabPath, RuntimeAnimatorController controller, Material material,
                                     System.Type view, AnimatorCullingMode culling, bool sardine)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            inst.name = Path.GetFileNameWithoutExtension(prefabPath);
            var animator = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = culling;
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.sharedMaterial = material;
                smr.shadowCastingMode = ShadowCastingMode.Off;
                smr.receiveShadows = false;
                smr.skinnedMotionVectors = false;
                smr.updateWhenOffscreen = false;
            }
            if (sardine)
            {
                var renderers = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var lod0 = renderers.Where(r => r.name.EndsWith("_LOD0")).Cast<Renderer>().ToArray();
                var lod1 = renderers.Where(r => r.name.EndsWith("_LOD1")).Cast<Renderer>().ToArray();
                var group = inst.GetComponent<LODGroup>() ?? inst.AddComponent<LODGroup>();
                group.fadeMode = LODFadeMode.None;
                group.SetLODs(new[] { new LOD(0.06f, lod0), new LOD(0.008f, lod1) });
                group.RecalculateBounds();
            }
            if (inst.GetComponent(view) == null)
                inst.AddComponent(view);
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
            Object.DestroyImmediate(inst);
            return prefab;
        }

        // ------------------------------------------------------------------ entorno
        static VolumeProfile BuildVolumeProfile()
        {
            string path = Settings + "/OceanVolumeProfile.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null)
                AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(false);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }
            Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var color = Add<ColorAdjustments>();
            color.postExposure.Override(0.1f);
            color.contrast.Override(12f);
            color.saturation.Override(10f);
            color.colorFilter.Override(new Color(0.96f, 1f, 1f));
            var bloom = Add<Bloom>();
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(0.85f, 0.97f, 1f));
            var vignette = Add<Vignette>();
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0f, 0.04f, 0.09f));
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static GameObject Child(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            return go;
        }

        static GameObject EnvironmentPrefab(Material sky, Material water, Material shafts, Material plankton, Material burst, VolumeProfile profile)
        {
            var root = new GameObject("OceanEnvironment");
            var atmosphere = root.AddComponent<UnderwaterAtmosphere>();
            atmosphere.skyboxMaterial = sky;
            atmosphere.surfaceHeight = SurfaceY;
            atmosphere.deepHeight = DeepY;

            var sunGo = Child(root.transform, "Sol", Vector3.zero);
            sunGo.transform.rotation = Quaternion.Euler(62f, -28f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.86f, 0.96f, 1f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.None;
            atmosphere.sun = sun;

            var waterGo = Child(root.transform, "SuperficieDelAgua", new Vector3(0f, SurfaceY, 0f));
            waterGo.AddComponent<MeshFilter>();
            var waterRenderer = waterGo.AddComponent<MeshRenderer>();
            waterRenderer.sharedMaterial = water;
            waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
            waterRenderer.receiveShadows = false;
            waterGo.AddComponent<WaterSurface>();

            var shaftGo = Child(root.transform, "RayosDeSol", new Vector3(0f, SurfaceY - 0.5f, 0f));
            shaftGo.AddComponent<MeshFilter>();
            var shaftRenderer = shaftGo.AddComponent<MeshRenderer>();
            shaftRenderer.sharedMaterial = shafts;
            shaftRenderer.shadowCastingMode = ShadowCastingMode.Off;
            shaftRenderer.receiveShadows = false;
            shaftGo.AddComponent<LightShaftField>().sun = sun;

            var planktonGo = Child(root.transform, "Plancton", Vector3.zero);
            ConfigurePlankton(planktonGo.AddComponent<ParticleSystem>(), plankton);
            planktonGo.AddComponent<CameraFollowEmitter>().maxHeight = SurfaceY - 18f;

            var burstGo = Child(root.transform, "DestelloCaptura", Vector3.zero);
            ConfigureBurst(burstGo.AddComponent<ParticleSystem>(), burst);

            var probeGo = Child(root.transform, "ReflejosAmbientales", Vector3.zero);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.cullingMask = 0;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.size = new Vector3(1000f, 1000f, 1000f);
            probe.resolution = 64;
            probe.hdr = true;

            var volumeGo = Child(root.transform, "VolumenGlobal", Vector3.zero);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "/OceanEnvironment.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static ParticleSystem.MinMaxGradient FadeGradient(Color a)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(a, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static void ConfigurePlankton(ParticleSystem ps, Material material)
        {
            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.085f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.92f, 1f, 0.55f), new Color(0.9f, 1f, 0.9f, 0.3f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = 0f;
            main.playOnAwake = true;
            var emission = ps.emission;
            emission.rateOverTime = 200f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(70f, 36f, 70f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.035f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.12f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeGradient(Color.white);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.maxParticleSize = 0.015f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static void ConfigureBurst(ParticleSystem ps, Material material)
        {
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.95f, 1f, 1f), new Color(0.6f, 0.85f, 1f, 0.8f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.gravityModifier = 0.05f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeGradient(Color.white);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static GameObject CameraPrefab()
        {
            var go = new GameObject("OceanCamera") { tag = "MainCamera" };
            go.transform.SetPositionAndRotation(new Vector3(0f, 5f, -58f), Quaternion.Euler(5f, 0f, 0f));
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 450f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            go.AddComponent<AudioListener>();
            var fly = go.AddComponent<FreeFlyCamera>();
            fly.ResetBindings();
            fly.maxHeight = SurfaceY - 1f;
            go.AddComponent<SimulationPlaybackControls>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "/OceanCamera.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ escena
        static void BuildScene(GameObject environmentPrefab, GameObject cameraPrefab, GameObject sardinePrefab,
                               GameObject marlinPrefab, Material sky)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var env = (GameObject)PrefabUtility.InstantiatePrefab(environmentPrefab, scene);
            var camGo = (GameObject)PrefabUtility.InstantiatePrefab(cameraPrefab, scene);

            var simGo = new GameObject("Simulacion");
            var preview = simGo.AddComponent<PredatorPreyPreview>();
            var so = new SerializedObject(preview);
            so.FindProperty("viewCamera").objectReferenceValue = null;
            so.FindProperty("drawPrimitiveAgents").boolValue = false;
            so.FindProperty("autoRestart").boolValue = true;
            so.FindProperty("orbitCamera").boolValue = false;
            so.FindProperty("config.PreyCount").intValue = DemoPrey;
            so.FindProperty("config.PredatorCount").intValue = DemoPredators;
            so.ApplyModifiedPropertiesWithoutUndo();

            var layerGo = new GameObject("CapaVisual");
            var layer = layerGo.AddComponent<SimulationVisualLayer>();
            var lso = new SerializedObject(layer);
            lso.FindProperty("simulation").objectReferenceValue = preview;
            lso.FindProperty("sardinePrefab").objectReferenceValue = sardinePrefab.GetComponent<SardineSwimAnimator>();
            lso.FindProperty("marlinPrefab").objectReferenceValue = marlinPrefab.GetComponent<MarlinAnimatorView>();
            lso.FindProperty("cameraRig").objectReferenceValue = camGo.GetComponent<FreeFlyCamera>();
            lso.FindProperty("captureBurst").objectReferenceValue = env.transform.Find("DestelloCaptura").GetComponent<ParticleSystem>();
            lso.ApplyModifiedPropertiesWithoutUndo();

            var fly = camGo.GetComponent<FreeFlyCamera>();
            fly.simulationCenter = simGo.transform;
            var pso = new SerializedObject(camGo.GetComponent<SimulationPlaybackControls>());
            pso.FindProperty("simulation").objectReferenceValue = preview;
            pso.ApplyModifiedPropertiesWithoutUndo();

            var cam = camGo.GetComponent<Camera>();
            var atmosphere = env.GetComponent<UnderwaterAtmosphere>();
            atmosphere.targetCamera = cam;
            RenderSettings.skybox = sky;
            atmosphere.Apply();
            EditorUtility.SetDirty(fly);
            EditorUtility.SetDirty(atmosphere);

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // ------------------------------------------------------------------ verificación
        [MenuItem("Cardumen/Capturas de verificación del océano")]
        public static void CaptureVerification()
        {
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "OceanCaptures");
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-captureOut");
            if (ai >= 0 && ai + 1 < args.Length)
                outDir = args[ai + 1];
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var preview = Object.FindFirstObjectByType<PredatorPreyPreview>();
            var layer = Object.FindFirstObjectByType<SimulationVisualLayer>();
            var fly = Object.FindFirstObjectByType<FreeFlyCamera>();
            var atmosphere = Object.FindFirstObjectByType<UnderwaterAtmosphere>();
            var cam = fly.GetComponent<Camera>();

            // Mundo independiente para la captura (la escena no se guarda).
            var world = new SimulationWorld(preview.Config);
            world.ResetEpisode(0, preview.Config.Seed, RunMode.Train);
            for (int i = 0; i < 900; i++)
                world.Step();
            layer.Bind(world);
            layer.Sync(0f, true);

            var rng = new System.Random(3);
            foreach (var animator in layer.GetComponentsInChildren<Animator>(true))
            {
                animator.Rebind();
                animator.SetFloat("SwimIntensity", 1f);
                animator.Update((float)rng.NextDouble());
            }
            foreach (var ps in atmosphere.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.main.playOnAwake)
                    ps.Simulate(14f, true, true);

            Vector3 school = Vector3.zero;
            int alive = 0;
            for (int i = 0; i < world.PreyCount; i++)
                if (world.IsPreyAlive(i)) { school += world.PreyBodies[i].Position; alive++; }
            school = alive > 0 ? school / alive : Vector3.zero;
            Vector3 marlin = world.PredatorBodies[0].Position;
            Vector3 marlinFwd = world.PredatorBodies[0].Forward;

            var poses = new (string name, Vector3 pos, Vector3 target)[]
            {
                ("01_vista_inicial", cam.transform.position, cam.transform.position + cam.transform.forward),
                ("02_cardumen", school + new Vector3(9f, 3f, -12f), school),
                ("03_marlin", marlin + Vector3.Cross(marlinFwd, Vector3.up).normalized * 7f + Vector3.up * 1.5f, marlin),
                ("04_superficie", new Vector3(6f, 2f, -20f), new Vector3(0f, SurfaceY, 15f)),
                ("05_lejos", new Vector3(-70f, -6f, -70f), Vector3.zero),
                ("06_profundidad", new Vector3(0f, -30f, -30f), new Vector3(0f, 0f, 10f)),
            };

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            foreach (var (name, pos, target) in poses)
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
                atmosphere.BroadcastMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                atmosphere.Apply();
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                    RenderPipeline.SubmitRenderRequest(cam, request);
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            }
            Object.DestroyImmediate(tex);
            rt.Release();
            Debug.Log($"OCEAN_CAPTURE_OK {outDir} alive={alive} captures={world.Captures}");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
