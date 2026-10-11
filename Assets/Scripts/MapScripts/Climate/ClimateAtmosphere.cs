using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Applies the climate's sun, sky, fog and colour grading when a map is generated. The sky is procedural and driven by the same sun direction, so lighting and sky always agree.</summary>
[DisallowMultipleComponent]
public class ClimateAtmosphere : MonoBehaviour, IWorldCompanion
{
    public TerrainGenerator terrainGenerator;
    [Tooltip("Directional light to drive. Left empty, RenderSettings.sun or the first directional light is used.")]
    public Light sun;
    [Tooltip("Keep the camera's far plane at least this far so the whole map and its fog are visible.")]
    public float minimumFarClip = 1600f;
    [Tooltip("Priority of the global post-processing volume this component creates.")]
    public float volumePriority = 50f;

    Material skyMaterial;
    VolumeProfile profile;
    Volume volume;

    void Awake()
    {
        if (terrainGenerator == null)
        {
            terrainGenerator = GetComponent<TerrainGenerator>();
        }
    }

    void OnEnable()
    {
        if (terrainGenerator != null)
        {
            terrainGenerator.OnMapResolved += Apply;
        }
    }

    void OnDisable()
    {
        if (terrainGenerator != null)
        {
            terrainGenerator.OnMapResolved -= Apply;
        }
    }

    void OnDestroy()
    {
        GeneratedObjects.Destroy(skyMaterial);
        GeneratedObjects.Destroy(profile);
        if (volume != null)
        {
            GeneratedObjects.Destroy(volume.gameObject);
        }
    }

    public void RebuildForWorld()
    {
        if (terrainGenerator != null && terrainGenerator.CurrentMap != null)
        {
            Apply(terrainGenerator.CurrentMap);
        }
    }

    public void ClearForWorld()
    {
    }

    public void Apply(ResolvedMap map)
    {
        if (map == null || map.Climate == null || terrainGenerator != null && terrainGenerator.buildProfile != WorldBuildProfile.Full)
        {
            return;
        }

        Apply(map.Climate.atmosphere);
    }

    public void Apply(AtmosphereSettings settings)
    {
        if (settings == null)
        {
            return;
        }

        ApplySun(settings);
        ApplySky(settings);
        ApplyFog(settings);
        ApplyGrading(settings);
        ApplyCamera();
    }

    void ApplySun(AtmosphereSettings settings)
    {
        Light light = ResolveSun();
        if (light == null)
        {
            return;
        }

        light.transform.rotation = Quaternion.Euler(settings.sunElevation, settings.sunAzimuth, 0f);
        light.color = settings.sunColour;
        light.intensity = settings.sunIntensity;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = Mathf.Clamp01(settings.shadowStrength);
        RenderSettings.sun = light;
    }

    Light ResolveSun()
    {
        if (sun != null)
        {
            return sun;
        }

        if (RenderSettings.sun != null)
        {
            sun = RenderSettings.sun;
            return sun;
        }

        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].type == LightType.Directional)
            {
                sun = lights[i];
                return sun;
            }
        }
        return null;
    }

    void ApplySky(AtmosphereSettings settings)
    {
        Shader.SetGlobalVector(ClimateWindId, new Vector4(settings.windStrength, 1.2f, 0f, 0f));

        if (settings.skyCubemap != null)
        {
            ApplyCubemapSky(settings);
            return;
        }

        if (skyMaterial != null && skyMaterial.shader.name != "Skybox/Procedural")
        {
            GeneratedObjects.Destroy(skyMaterial);
            skyMaterial = null;
        }

        if (skyMaterial == null)
        {
            Shader shader = Shader.Find("Skybox/Procedural");
            if (shader == null)
            {
                return;
            }
            skyMaterial = new Material(shader) { name = "Climate Sky", hideFlags = HideFlags.DontSave };
        }

        skyMaterial.SetFloat("_SunDisk", 2f);
        skyMaterial.SetFloat("_SunSize", 0.035f);
        skyMaterial.SetFloat("_SunSizeConvergence", 6f);
        skyMaterial.SetFloat("_AtmosphereThickness", settings.atmosphereThickness);
        skyMaterial.SetColor("_SkyTint", settings.skyTint);
        skyMaterial.SetColor("_GroundColor", settings.skyGroundColour);
        skyMaterial.SetFloat("_Exposure", settings.skyExposure);

        RenderSettings.skybox = skyMaterial;
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = settings.ambientIntensity;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        DynamicGI.UpdateEnvironment();
    }

    static readonly int ClimateWindId = Shader.PropertyToID("_ClimateWind");

    void ApplyCubemapSky(AtmosphereSettings settings)
    {
        if (skyMaterial != null && skyMaterial.shader.name != "Skybox/Cubemap")
        {
            GeneratedObjects.Destroy(skyMaterial);
            skyMaterial = null;
        }

        if (skyMaterial == null)
        {
            Shader shader = Shader.Find("Skybox/Cubemap");
            if (shader == null)
            {
                return;
            }
            skyMaterial = new Material(shader) { name = "Climate HDRI Sky", hideFlags = HideFlags.DontSave };
        }

        skyMaterial.SetTexture("_Tex", settings.skyCubemap);
        skyMaterial.SetFloat("_Rotation", settings.skyRotation);
        skyMaterial.SetFloat("_Exposure", settings.skyExposure);
        skyMaterial.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 1f));

        RenderSettings.skybox = skyMaterial;
        ApplyAmbient(settings);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = settings.skyCubemap;
        // The reflection cubemap is the raw HDRI, so it takes the same exposure as the visible sky.
        RenderSettings.reflectionIntensity = Mathf.Clamp01(settings.skyExposure);
        DynamicGI.UpdateEnvironment();
    }

    static void ApplyAmbient(AtmosphereSettings settings)
    {
        if (!settings.useTrilightAmbient)
        {
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = settings.ambientIntensity;
            return;
        }

        // Colours are measured in linear space; RenderSettings expects gamma-space values.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = (settings.ambientSky * settings.ambientIntensity).gamma;
        RenderSettings.ambientEquatorColor = (settings.ambientEquator * settings.ambientIntensity).gamma;
        RenderSettings.ambientGroundColor = (settings.ambientGround * settings.ambientIntensity).gamma;
    }

    static void ApplyFog(AtmosphereSettings settings)
    {
        RenderSettings.fog = settings.fog;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = settings.fogColour;
        RenderSettings.fogDensity = Mathf.Max(0f, settings.fogDensity);
    }

    void ApplyGrading(AtmosphereSettings settings)
    {
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Climate Grading";
            profile.hideFlags = HideFlags.DontSave;
        }

        if (volume == null)
        {
            GameObject host = new GameObject("Climate Post Processing");
            host.transform.SetParent(transform, false);
            volume = host.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = volumePriority;
            volume.sharedProfile = profile;
            GeneratedObjects.MarkTree(host);
        }

        Tonemapping tonemapping = Override<Tonemapping>();
        tonemapping.mode.Override(TonemappingMode.ACES);

        ColorAdjustments colour = Override<ColorAdjustments>();
        colour.postExposure.Override(settings.postExposure);
        colour.contrast.Override(settings.contrast);
        colour.saturation.Override(settings.saturation);
        colour.colorFilter.Override(settings.colourFilter);

        WhiteBalance balance = Override<WhiteBalance>();
        balance.temperature.Override(settings.temperature);

        Bloom bloom = Override<Bloom>();
        bloom.intensity.Override(settings.bloomIntensity);
        bloom.threshold.Override(1.1f);
        bloom.scatter.Override(0.6f);

        Vignette vignette = Override<Vignette>();
        vignette.intensity.Override(settings.vignette);
        vignette.smoothness.Override(0.45f);
    }

    T Override<T>() where T : VolumeComponent
    {
        T component;
        if (!profile.TryGet(out component))
        {
            component = profile.Add<T>(true);
        }
        component.active = true;
        return component;
    }

    void ApplyCamera()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        if (camera.farClipPlane < minimumFarClip)
        {
            camera.farClipPlane = minimumFarClip;
        }

        UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
        if (data != null)
        {
            data.renderPostProcessing = true;
        }
    }
}
