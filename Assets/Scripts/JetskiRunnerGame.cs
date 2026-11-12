using System.Collections.Generic;
using UnityEngine;

public sealed partial class JetskiRunnerGame : MonoBehaviour
{
    // Biomes in run order. The run cycles through them by distance and loops back to the first.
    public enum EnvironmentPreset { TropicalRun, PirateCove, IceCave, Volcanic, Storm }
    public const int BiomeCount = 5;
    public static readonly string[] BiomeNames = { "TROPICAL ISLAND", "PIRATE HARBOR", "CAVE PASSAGE", "VOLCANIC ZONE", "STORM" };
    [Tooltip("Biome the run starts in; the cycle continues from here.")]
    [SerializeField] EnvironmentPreset environment = EnvironmentPreset.TropicalRun;
    [Header("Biome cycle")]
    [SerializeField] float biomeLength = 900f;
    [SerializeField] float biomeBlend = 140f;
    [Header("Run")]
    [SerializeField] float forwardSpeed = 14f;
    [SerializeField] float laneWidth = 2.3f;
    [SerializeField] float spawnAhead = 72f;
    [SerializeField] Shader tropicalWaterShader;
    [SerializeField] GameObject goldPrefab;
    [SerializeField] GameObject riderPrefab;
    [Header("Pirate Escape assets")]
    [SerializeField] GameObject[] obstaclePrefabs;
    [SerializeField] GameObject fuelPrefab;
    [SerializeField] GameObject rampPrefab;
    [SerializeField] GameObject pirateShipPrefab;
    [SerializeField] float shipSailSpeed = 7f;
    [SerializeField] float shipLength = 8f;
    [SerializeField] GameObject sideRockPrefab;
    [SerializeField] GameObject dockBarrelPrefab;
    [SerializeField] GameObject[] shoreModels;
    [SerializeField] Shader skyShader;
    [SerializeField] Material sprayMaterial;
    [SerializeField] Shader postFxShader;
    [Tooltip("Standard material with emission on: referencing it keeps that shader variant in player builds.")]
    [SerializeField] Material emissiveTemplate;
    [Header("Water splash FX (Jetski Runner > Apply Water Splash FX)")]
    [SerializeField] Material splashMaterial;
    [SerializeField] Material foamRingMaterial;
    [SerializeField] GameObject iceTunnelPrefab;
    [SerializeField] float iceTunnelLength = 24f;
    [SerializeField] float boostMultiplier = 1.3f;
    [Tooltip("Ramp jump")]
    [SerializeField] float jumpDuration = 1.1f;
    [SerializeField] float jumpHeight = 2.2f;
    [Header("Speed ramp")]
    [Tooltip("Cruising speed the run approaches; forwardSpeed is the starting speed.")]
    [SerializeField] float maxSpeed = 30f;
    [Tooltip("Metres for the speed to cover ~63% of the way from start to max.")]
    [SerializeField] float speedRampDistance = 1500f;
    [Header("Player jump (swipe up / Up / W / Space)")]
    [SerializeField] float playerJumpDuration = .8f;
    [SerializeField] float playerJumpHeight = 1.7f;

    const float WaterY = -.42f;
    Transform player, movingWorld;
    TropicalScenery scenery;
    readonly float[] nextShoreAt = { -12f, -2f };
    readonly List<ParticleSystem> sprays = new();
    readonly List<float> sprayRates = new();
    ParticleSystem splashDrops, splashRings;
    float cameraKick, peakFallSpeed;
    Camera gameCamera;
    readonly List<Transform> recycledWater = new();
    readonly List<GameObject> spawned = new();
    Light sun;
    Material skyMaterial;
    ParticleSystem rain, embers;
    float nextCaveAt, tunnelMinZ, lightningTimer = 3f, lightningFlash, bannerTime;
    bool tunnelMeasured;
    EnvironmentPreset shownBiome;
    Atmosphere atmosphere;
    readonly System.Collections.Generic.Dictionary<Material,Material> coinMaterials=new();
    Material sea, seaLight, foam, gold, orange, cyan, charcoal, skin, wood, rock, palmLeaf;
    Material waterSurfaceMaterial;
    static Shader fallbackShader;
    int lane = 1, coins;
    float distanceTravelled, nextRowAt = 32f, laneBlend, boostLeft, jumpTime = -1f, crashTime;
    float activeJumpDuration = 1f, activeJumpHeight;
    bool crashed, landingCued, touchSwiped;
    PirateRider rider;
    Vector2 touchStart;
    // Subway-Surfers-style ramp: quick early gains that ease off towards maxSpeed.
    // and every biome crossed adds more on top, easing in just past the border, up to TopSpeed.
    const float TopSpeed = 48f, SpeedPerBiome = 2.6f;
    float BiomeSpeedBonus
    {
        get
        {
            float biomes = Mathf.Max(0f, distanceTravelled) / biomeLength, whole = Mathf.Floor(biomes);
            return Mathf.Min(TopSpeed - Mathf.Max(maxSpeed, forwardSpeed), SpeedPerBiome * (whole + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .12f, biomes - whole))));
        }
    }
    // Never settles: on top of the early ramp and biome bonus, every metre survived keeps adding a little.
    const float EarlyRampDistance = 1000f, EndlessGainPerMetre = .0018f, HighestRunSpeed = 72f;   // gentler, to match the slower score
    float RunSpeed => Mathf.Min(HighestRunSpeed, forwardSpeed + (Mathf.Max(maxSpeed, forwardSpeed) - forwardSpeed) * (1f - Mathf.Exp(-distanceTravelled / Mathf.Min(EarlyRampDistance, speedRampDistance))) + BiomeSpeedBonus + distanceTravelled * EndlessGainPerMetre);
    // 0 at the start speed, 1 at max speed; scales spacing, steering and jump timing.
    float SpeedProgress => Mathf.InverseLerp(forwardSpeed, Mathf.Max(maxSpeed, forwardSpeed + .01f), RunSpeed);
    float CurrentSpeed => crashed || state != RunState.Running ? 0f : RunSpeed * RunnerCatalog.SpeedFactor * (boostLeft > 0 ? boostMultiplier : 1f) * Mathf.Lerp(1f, StumbleSpeed, stumbleBlend) * Launch;
    float JumpOffset => jumpTime < 0 ? 0f : 4f * activeJumpHeight * jumpTime * (1f - jumpTime);
    public float Speed => CurrentSpeed;
    public bool Airborne => jumpTime >= 0;

    // Read-only state for the HUD, tests and other systems.
    public EnvironmentPreset CurrentBiome => BiomeAt(distanceTravelled);
    public float DistanceTravelled => distanceTravelled;
    public float BiomeLength => biomeLength;
    public int Coins => coins;
    public bool Crashed => crashed;
    public Atmosphere CurrentAtmosphere => atmosphere;
    public string BannerText => toastTime > 0 ? toast : bannerTime > 0 ? BiomeNames[(int)shownBiome] : null;
    public float BannerTime => toastTime > 0 ? toastTime : bannerTime;
    // Play-mode tests drive a full cycle without crashing; obstacles are smashed as if boosting.
    public static bool TestInvulnerable;

    public EnvironmentPreset BiomeAt(float distance) =>
        (EnvironmentPreset)(((int)environment + Mathf.FloorToInt(Mathf.Max(0f, distance) / biomeLength)) % BiomeCount);

    // ---------- biome atmosphere ----------

    [System.Serializable]
    public struct Atmosphere
    {
        public Color sunColor; public float sunIntensity; public Vector3 sunEuler;
        public Color ambientSky, ambientEquator, ambientGround;
        public Color fog; public float fogStart, fogEnd;
        public Color skyTop, skyHorizon, skyBelow;
        public Color waterShallow, waterDeep, waterFar, waterTrough, waterSky; public float waveSpeed;
        public Color mountain, cloud;
        public float rain, embers, lightning, volcano, fov, sunRays, caustics;
        public float coinGlow;   // a teal cave turns metallic gold green; a little emission keeps coins reading as gold
        public Color gradeTint; public float reflectionLift, bloom, saturation, contrast, vignette, waterFoam, sunGlow;

        public static Atmosphere Lerp(Atmosphere a, Atmosphere b, float t)
        {
            Color C(Color x, Color y) => Color.Lerp(x, y, t);
            float F(float x, float y) => Mathf.Lerp(x, y, t);
            return new Atmosphere
            {
                sunColor = C(a.sunColor, b.sunColor), sunIntensity = F(a.sunIntensity, b.sunIntensity), sunEuler = Vector3.Lerp(a.sunEuler, b.sunEuler, t),
                ambientSky = C(a.ambientSky, b.ambientSky), ambientEquator = C(a.ambientEquator, b.ambientEquator), ambientGround = C(a.ambientGround, b.ambientGround),
                fog = C(a.fog, b.fog), fogStart = F(a.fogStart, b.fogStart), fogEnd = F(a.fogEnd, b.fogEnd),
                skyTop = C(a.skyTop, b.skyTop), skyHorizon = C(a.skyHorizon, b.skyHorizon), skyBelow = C(a.skyBelow, b.skyBelow),
                waterShallow = C(a.waterShallow, b.waterShallow), waterDeep = C(a.waterDeep, b.waterDeep), waterFar = C(a.waterFar, b.waterFar),
                waterTrough = C(a.waterTrough, b.waterTrough), waterSky = C(a.waterSky, b.waterSky), waveSpeed = F(a.waveSpeed, b.waveSpeed),
                mountain = C(a.mountain, b.mountain), cloud = C(a.cloud, b.cloud),
                rain = F(a.rain, b.rain), sunRays = F(a.sunRays, b.sunRays), caustics = F(a.caustics, b.caustics), embers = F(a.embers, b.embers), lightning = F(a.lightning, b.lightning), volcano = F(a.volcano, b.volcano), fov = F(a.fov, b.fov),
                coinGlow = F(a.coinGlow, b.coinGlow), gradeTint = C(a.gradeTint, b.gradeTint), reflectionLift = F(a.reflectionLift, b.reflectionLift), bloom = F(a.bloom, b.bloom), saturation = F(a.saturation, b.saturation), contrast = F(a.contrast, b.contrast),
                vignette = F(a.vignette, b.vignette), waterFoam = F(a.waterFoam, b.waterFoam), sunGlow = F(a.sunGlow, b.sunGlow),
            };
        }
    }

    static Color Rgb(float r, float g, float b) => new(r, g, b, 1f);

    public static Atmosphere AtmosphereOf(EnvironmentPreset biome)
    {
        switch (biome)
        {
            case EnvironmentPreset.PirateCove: return new Atmosphere   // golden late afternoon over the harbor
            {
                sunColor = Rgb(1f, .83f, .6f), sunIntensity = 1.1f, sunEuler = new Vector3(30, -52, 0),
                ambientSky = Rgb(.8f, .74f, .68f), ambientEquator = Rgb(.72f, .62f, .5f), ambientGround = Rgb(.36f, .4f, .42f),
                fog = Rgb(.93f, .8f, .64f), fogStart = 55, fogEnd = 400,
                skyTop = Rgb(.32f, .48f, .76f), skyHorizon = Rgb(.99f, .8f, .58f), skyBelow = Rgb(.72f, .7f, .66f),
                sunRays = .7f, caustics = .7f, waterShallow = Rgb(.13f, .6f, .7f), waterDeep = Rgb(.05f, .43f, .64f), waterFar = Rgb(.6f, .6f, .62f), waterTrough = Rgb(.03f, .33f, .53f), waterSky = Rgb(.97f, .82f, .64f), waveSpeed = 1f,
                mountain = Rgb(.52f, .5f, .44f), cloud = Rgb(1f, .88f, .76f), fov = 50,
                gradeTint = Rgb(1.04f, .99f, .92f), bloom = .75f, saturation = 1.04f, contrast = 1.08f, vignette = .28f, waterFoam = .3f, sunGlow = .85f,
            };
            case EnvironmentPreset.IceCave: return new Atmosphere      // dim glacial tunnel
            {
                sunColor = Rgb(.68f, .9f, 1f), sunIntensity = .9f, sunEuler = new Vector3(70, -20, 0),
                ambientSky = Rgb(.27f, .55f, .65f), ambientEquator = Rgb(.25f, .52f, .62f), ambientGround = Rgb(.18f, .4f, .5f),
                fog = Rgb(.015f, .18f, .24f), fogStart = 40, fogEnd = 140,
                skyTop = Rgb(.02f, .14f, .2f), skyHorizon = Rgb(.03f, .2f, .26f), skyBelow = Rgb(.02f, .14f, .2f),
                caustics = .55f, waterShallow = Rgb(.05f, .45f, .5f), waterDeep = Rgb(.01f, .25f, .33f), waterFar = Rgb(.01f, .17f, .23f), waterTrough = Rgb(.005f, .15f, .21f), waterSky = Rgb(.2f, .62f, .72f), waveSpeed = .8f,
                mountain = Rgb(.3f, .5f, .6f), cloud = Rgb(.35f, .45f, .5f), fov = 56,
                coinGlow = .6f, gradeTint = Rgb(.97f, 1.01f, 1.04f), reflectionLift = .55f, bloom = .9f, saturation = 1.08f, contrast = 1.1f, vignette = .42f, waterFoam = .2f, sunGlow = 0f,
            };
            case EnvironmentPreset.Volcanic: return new Atmosphere     // ash haze lit by lava
            {
                sunColor = Rgb(1f, .46f, .2f), sunIntensity = .95f, sunEuler = new Vector3(24, -30, 0),
                ambientSky = Rgb(.56f, .3f, .22f), ambientEquator = Rgb(.46f, .23f, .16f), ambientGround = Rgb(.18f, .09f, .06f),
                fog = Rgb(.34f, .14f, .08f), fogStart = 35, fogEnd = 270,
                skyTop = Rgb(.17f, .06f, .06f), skyHorizon = Rgb(.86f, .36f, .15f), skyBelow = Rgb(.3f, .1f, .06f),
                waterShallow = Rgb(.2f, .11f, .09f), waterDeep = Rgb(.11f, .055f, .05f), waterFar = Rgb(.38f, .15f, .08f), waterTrough = Rgb(.06f, .03f, .03f), waterSky = Rgb(.95f, .46f, .2f), waveSpeed = .9f,
                mountain = Rgb(.15f, .11f, .11f), cloud = Rgb(.36f, .26f, .23f), embers = 1, volcano = 1, fov = 52,
                gradeTint = Rgb(1.02f, .98f, .94f), bloom = .9f, saturation = .98f, contrast = 1.08f, vignette = .42f, waterFoam = .25f, sunGlow = .6f,
            };
            case EnvironmentPreset.Storm: return new Atmosphere        // overcast squall, rain and lightning
            {
                sunColor = Rgb(.66f, .73f, .82f), sunIntensity = .55f, sunEuler = new Vector3(60, -10, 0),
                ambientSky = Rgb(.4f, .46f, .52f), ambientEquator = Rgb(.31f, .37f, .41f), ambientGround = Rgb(.15f, .18f, .2f),
                fog = Rgb(.33f, .38f, .42f), fogStart = 22, fogEnd = 210,
                skyTop = Rgb(.17f, .2f, .24f), skyHorizon = Rgb(.43f, .48f, .51f), skyBelow = Rgb(.3f, .35f, .38f),
                waterShallow = Rgb(.13f, .31f, .34f), waterDeep = Rgb(.07f, .2f, .24f), waterFar = Rgb(.31f, .37f, .41f), waterTrough = Rgb(.04f, .13f, .16f), waterSky = Rgb(.46f, .51f, .56f), waveSpeed = 1.7f,
                mountain = Rgb(.22f, .26f, .28f), cloud = Rgb(.3f, .33f, .36f), rain = 1, lightning = 1, fov = 50,
                gradeTint = Rgb(.95f, .98f, 1.04f), bloom = .45f, saturation = .85f, contrast = 1.12f, vignette = .45f, waterFoam = .75f, sunGlow = .05f,
            };
            default: return new Atmosphere                              // bright tropical midday
            {
                sunColor = Rgb(1f, .95f, .86f), sunIntensity = 1.15f, sunEuler = new Vector3(48, -32, 0),
                ambientSky = Rgb(.72f, .82f, .92f), ambientEquator = Rgb(.6f, .74f, .8f), ambientGround = Rgb(.32f, .52f, .58f),
                fog = Rgb(.55f, .8f, .95f), fogStart = 60, fogEnd = 470,
                skyTop = Rgb(.02f, .23f, .62f), skyHorizon = Rgb(.52f, .8f, .96f), skyBelow = Rgb(.3f, .62f, .82f),
                sunRays = 1f, caustics = 1f, waterShallow = Rgb(.02f, .6f, .72f), waterDeep = Rgb(.01f, .38f, .62f), waterFar = Rgb(.16f, .5f, .76f), waterTrough = Rgb(.01f, .24f, .47f), waterSky = Rgb(.34f, .62f, .9f), waveSpeed = 1f,
                mountain = Rgb(.43f, .56f, .54f), cloud = Rgb(1f, 1f, 1f), fov = 50,
                gradeTint = Rgb(1f, 1f, 1f), bloom = .55f, saturation = 1.04f, contrast = 1.08f, vignette = .22f, waterFoam = .18f, sunGlow = 1f,
            };
        }
    }

    // Atmosphere at a run distance: cross-fades across each biome boundary over +-biomeBlend metres.
    public Atmosphere AtmosphereAt(float distance)
    {
        float boundary = Mathf.Round(distance / biomeLength) * biomeLength;
        var from = AtmosphereOf(BiomeAt(boundary - 1f));
        var to = AtmosphereOf(BiomeAt(boundary + 1f));
        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(boundary - biomeBlend, boundary + biomeBlend, distance));
        var result = Atmosphere.Lerp(from, to, t);
        // a thicker haze right at the border hides far scenery popping between biomes
        float gate = 1f - Mathf.Abs(t * 2f - 1f);
        result.fogEnd *= 1f - .3f * gate;
        return result;
    }

    // Where the visible sun sits: ahead of the player, so it is in shot and its glitter path lies on the water.
    // The shadow-casting light stays behind the camera, keeping the side of everything facing the player lit.
    static readonly Vector4 GlintSunDir = new(.19f, .27f, 1f, 0f);
    RunnerPostFX postFx;
    Cubemap reflection;
    float reflectionTimer;

    // Sky-gradient cubemap for the Standard materials, so coins and glossy hulls reflect the current biome.
    void UpdateReflection(Atmosphere a)
    {
        reflectionTimer -= Time.unscaledDeltaTime;
        if (reflectionTimer > 0f) return;
        reflectionTimer = .4f;
        const int size = 16;
        if (!reflection)
        {
            reflection = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "Biome sky reflection" };
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflection;
            RenderSettings.reflectionIntensity = .4f;
        }
        var sun = ((Vector3)GlintSunDir).normalized;
        var px = new Color[size * size];
        for (int face = 0; face < 6; face++)
        {
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                var d = (face switch
                {
                    0 => new Vector3(1, -v, -u), 1 => new Vector3(-1, -v, u), 2 => new Vector3(u, 1, v),
                    3 => new Vector3(u, -1, -v), 4 => new Vector3(u, -v, 1), _ => new Vector3(-u, -v, -1),
                }).normalized;
                var c = d.y > 0 ? Color.Lerp(a.skyHorizon, a.skyTop, Mathf.Pow(Mathf.Clamp01(d.y * 2.2f), .65f)) : Color.Lerp(a.skyHorizon, a.waterDeep, Mathf.Clamp01(-d.y * 5f));
                c += a.sunColor * a.sunGlow * (Mathf.Pow(Mathf.Max(0f, Vector3.Dot(d, sun)), 40f) * 1.2f);
                c += a.ambientSky * a.reflectionLift;     // a cave has no sky: its ice glows from the ambient instead
                c.a = 1f;
                px[y * size + x] = c;
            }
            reflection.SetPixels(px, (CubemapFace)face);
        }
        reflection.Apply(true);
    }

    void ApplyAtmosphere()
    {
        atmosphere = AtmosphereAt(distanceTravelled);
        var a = atmosphere;
        if (a.lightning > .5f && !crashed)
        {
            lightningTimer -= Time.deltaTime;
            if (lightningTimer <= 0f) { lightningFlash = 1f; lightningTimer = Random.Range(2.2f, 5.5f); if (Random.value < .6f) audioFx?.Thunder(); }
        }
        lightningFlash = Mathf.MoveTowards(lightningFlash, 0f, Time.deltaTime * 4.5f);
        float flash = lightningFlash * a.lightning * (Mathf.Sin(lightningFlash * 40f) > -.3f ? 1f : .3f);

        sun.color = Color.Lerp(a.sunColor, Color.white, flash);
        sun.intensity = a.sunIntensity + flash * 1.6f;
        sun.transform.rotation = Quaternion.Euler(a.sunEuler);
        RenderSettings.ambientSkyColor = a.ambientSky + Color.white * flash * .5f;
        RenderSettings.ambientEquatorColor = a.ambientEquator + Color.white * flash * .4f;
        RenderSettings.ambientGroundColor = a.ambientGround;
        RenderSettings.fogColor = Color.Lerp(a.fog, Rgb(.8f, .85f, .95f), flash * .6f);
        RenderSettings.fogStartDistance = a.fogStart; RenderSettings.fogEndDistance = a.fogEnd;
        foreach (var m in coinMaterials.Values) m.SetColor("_EmissionColor", new Color(1f, .6f, .08f) * a.coinGlow);
        if (gameCamera) gameCamera.backgroundColor = RenderSettings.fogColor;
        if (skyMaterial)
        {
            skyMaterial.SetFloat("_Rays", a.sunRays); skyMaterial.SetFloat("_RayTime", Time.time * .08f);
            skyMaterial.SetColor("_Top", Color.Lerp(a.skyTop, Rgb(.75f, .8f, .95f), flash * .7f));
            skyMaterial.SetColor("_Horizon", Color.Lerp(a.skyHorizon, Rgb(.9f, .92f, 1f), flash * .7f));
            skyMaterial.SetColor("_Below", a.skyBelow);
        }
        if (waterSurfaceMaterial && waterSurfaceMaterial.HasProperty("_Shallow"))
        {
            waterSurfaceMaterial.SetColor("_Shallow", a.waterShallow); waterSurfaceMaterial.SetColor("_Deep", a.waterDeep);
            waterSurfaceMaterial.SetColor("_Far", a.waterFar); waterSurfaceMaterial.SetColor("_Trough", a.waterTrough);
            waterSurfaceMaterial.SetColor("_Sky", Color.Lerp(a.waterSky, Color.white, flash * .5f));
        }
        var sunGlowColor = (Color)(a.sunColor * a.sunGlow);
        if (skyMaterial) { skyMaterial.SetVector("_SunDir", GlintSunDir); skyMaterial.SetColor("_SunColor", sunGlowColor); }
        if (waterSurfaceMaterial && waterSurfaceMaterial.HasProperty("_Shallow"))
        {
            waterSurfaceMaterial.SetVector("_SunDir", GlintSunDir);
            waterSurfaceMaterial.SetColor("_SunColor", sunGlowColor);
            waterSurfaceMaterial.SetColor("_SkyTop", a.skyTop);
            waterSurfaceMaterial.SetFloat("_Foam", a.waterFoam);
            waterSurfaceMaterial.SetFloat("_Caustics", a.caustics);
        }
        if (postFx)
        {
            postFx.Bloom = a.bloom; postFx.Saturation = a.saturation; postFx.Contrast = a.contrast; postFx.Vignette = a.vignette; postFx.Tint = a.gradeTint;
            // a hint of speed at the very edges only: stronger smears the shore and ships beside the lanes
            postFx.Radial = Mathf.Lerp(EdgeBlurSlow, EdgeBlurFast, Mathf.InverseLerp(forwardSpeed, TopSpeed, RunSpeed)) + (boostLeft > 0 ? EdgeBlurBoost : 0f);
            var focus = gameCamera.WorldToViewportPoint(player.position + Vector3.up * FocusHeight);
            postFx.Focus = new Vector4(focus.x, focus.y, FocusSize.x, FocusSize.y);
        }
        UpdateReflection(a);
        scenery?.SetAtmosphere(a.mountain, a.cloud, a.volcano);
        if (rain) { var e = rain.emission; e.rateOverTime = RainRate * a.rain; }
        if (embers) { var e = embers.emission; e.rateOverTime = 70f * a.embers; }

        var biome = CurrentBiome;
        if (biome != shownBiome) { shownBiome = biome; bannerTime = 2.8f; }
        bannerTime = Mathf.Max(0f, bannerTime - Time.deltaTime);
    }

    void Start()
    {
        Application.targetFrameRate = 60;
        RunnerCurve.Apply();
        // converted first: the effects below are cloned from these
        RunnerCurve.Convert(emissiveTemplate); RunnerCurve.Convert(splashMaterial); RunnerCurve.Convert(foamRingMaterial);
        CreateMaterials();
        CreateLightingAndSky();
        CreateOcean();
        CreatePlayer();
        CreateCamera();
        CreateShore();
        CreateSpray();
        CreateWeather();
        shownBiome = CurrentBiome; bannerTime = 2.8f;
        ApplyAtmosphere();
        CreateCoinRow(1, 25f, 4);
        CreateCoinRow(0, 54f, 3);
        SetupExtras();
        StartCoroutine(Prewarm());
    }

    // A model's first draw makes the GPU prepare its mesh, textures and pipeline state: 30-50 ms on a phone, mid-run.
    // So everything the run can show is drawn once behind the loading screen, on the very first frame after launch.
    const float FocusHeight=.7f, EdgeBlurSlow=.0015f, EdgeBlurFast=.006f, EdgeBlurBoost=.004f;
    static readonly Vector2 FocusSize=new(.34f,.2f);
    const float JumpNoseUp=-27f, JumpNoseDown=16f, JumpSpinShare=.85f, CrashRoll=24f, CrashPitch=-10f;
    bool jumpSpin;
    float crashSide=1f;
    const float LeanYaw=6f, MaxLeanYaw=11f, LeanRoll=19f, MaxLeanRoll=26f, CameraRoll=1.1f, MaxCameraRoll=3f;
    const float StumbleSpeed=.68f, ScreenBase=3.4f, ScreenForward=2.2f, ScreenStumble=2.2f, ScreenBoost=.7f;
    float wavePhase, screenZ;

    public static bool Ready { get; private set; }
    static bool prewarmed;
    System.Collections.IEnumerator Prewarm()
    {
        if(prewarmed) yield break;
        prewarmed=true;
        // Hazards build their parts and materials in code, so one of each is built out of sight and removed afterwards.
        int firstChild=movingWorld.childCount, firstSpawned=spawned.Count;
        const float Away=-200f;
        CreateObstacleRow(0,Away); CreateCoinRow(0,Away,1);
        for(var kind=TriggerKind.Fuel;kind<=TriggerKind.Chest;kind++) CreatePowerUp(0,Away,kind);
        CreateLogRow(0,Away,false); CreateLogRow(0,Away,true); CreateBannerRow(0,Away,false); CreateBannerRow(0,Away,true);
        CreateLavaRock(0,Away); CreateLightning(0,Away); CreateIceFloe(0,Away);
        if(rampPrefab) CreateRampRow(0,Away);
        if(pirateShipPrefab) SpawnShip(0,Away,0f);

        var sources=new List<GameObject>{pirateShipPrefab,iceTunnelPrefab,goldPrefab,rampPrefab,fuelPrefab,sideRockPrefab,dockBarrelPrefab,riderPrefab};
        if(obstaclePrefabs!=null) sources.AddRange(obstaclePrefabs);
        if(shoreModels!=null) sources.AddRange(shoreModels);
        if(scenery!=null) sources.AddRange(scenery.AllTemplates);
        for(int i=firstChild;i<movingWorld.childCount;i++) sources.Add(movingWorld.GetChild(i).gameObject);

        var at=Matrix4x4.Translate(gameCamera.transform.position+gameCamera.transform.forward*15f);
        var drawn=new HashSet<(Mesh,Material)>();
        foreach(var source in sources)
        {
            if(!source) continue;
            foreach(var r in source.GetComponentsInChildren<Renderer>(true))
            {
                var mesh=r is SkinnedMeshRenderer skinned?skinned.sharedMesh:r.TryGetComponent<MeshFilter>(out var filter)?filter.sharedMesh:null;
                if(!mesh) continue;
                var materials=r.sharedMaterials;
                foreach(var material in materials) RunnerCurve.Convert(material);
                for(int m=0;m<materials.Length&&m<mesh.subMeshCount;m++)
                    if(materials[m]&&drawn.Add((mesh,materials[m])))
                    {
                        Graphics.DrawMesh(mesh,at,materials[m],gameObject.layer,gameCamera,m,null,r.shadowCastingMode,true);
                        // a second copy compiles the instanced shader variant that play will use
                        if(materials[m].enableInstancing) Graphics.DrawMesh(mesh,at,materials[m],gameObject.layer,gameCamera,m,null,r.shadowCastingMode,true);
                    }
            }
        }
        var effects=FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
        foreach(var effect in effects) { if(effect.TryGetComponent<ParticleSystemRenderer>(out var pr)) RunnerCurve.Convert(pr.sharedMaterial); effect.Emit(1); }

        yield return null;

        foreach(var effect in effects) if(effect) effect.Clear();
        for(int i=movingWorld.childCount-1;i>=firstChild;i--) Destroy(movingWorld.GetChild(i).gameObject);
        spawned.RemoveRange(firstSpawned,spawned.Count-firstSpawned);
        scenery?.FillPool(ShoreChunkCopies);
        // the first power-up label otherwise makes Unity load and rasterise its built-in font in mid-run
        var labelProbe=new GameObject("Label probe").AddComponent<TextMesh>();
        labelProbe.text="x2"; labelProbe.fontSize=64;
        Destroy(labelProbe.gameObject);
        Ready=true;
    }

    // Main menu: the jetski idles on the water behind the menu while the scenery keeps its atmosphere.
    void UpdateMenu()
    {
        // the jetski idles at its running spot, clear of the menu buttons
        screenZ = ScreenBase;
        var p = player.position; if (introRoot) p.x = MenuJetskiX; p.y = .15f + Mathf.Sin(Time.time * 2.2f) * .05f; p.z = screenZ; player.position = p;
        UpdateWake(); UpdateSeagulls();
        player.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 1.5f, 0, Mathf.Sin(Time.time * 1.3f) * 2.5f);
        foreach (var spray in sprays) { var e = spray.emission; e.enabled = false; }
        if (waterSurfaceMaterial != null) { waterSurfaceMaterial.SetFloat("_PlayerX", player.position.x); waterSurfaceMaterial.SetVector("_PlayerPos", new Vector4(player.position.x, 0, player.position.z, 0)); }
        ApplyAtmosphere();
        if (introRoot) UpdateMenuPirate(); else FollowCamera();
        audioFx?.SetMotion(0f, 0f, false, false, false);
    }

    void Update()
    {
        // Waves run on an accumulated phase: multiplying time by a changing speed made the sea jump through a biome change.
        wavePhase += atmosphere.waveSpeed * Time.deltaTime;
        if (waterSurfaceMaterial) waterSurfaceMaterial.SetFloat("_WavePhase", wavePhase);
        if (state == RunState.Menu) { UpdateMenu(); return; }
        if (state == RunState.Intro) { UpdateIntro(); return; }
        if (crashed)
        {
            UpdateChaser(0f);
            DropCrashedJetski();
            // the empty jetski slews over and settles
            var settle = cutOffBracing ? Quaternion.Euler(-9f, cutOffSide * 12f, 0f) : Quaternion.Euler(CrashPitch, crashSide * 14f, crashSide * CrashRoll);
            player.rotation = Quaternion.Slerp(player.rotation, settle, 1f - Mathf.Exp(-5f * Time.deltaTime));
            audioFx?.SetMotion(0f, 0f, false, false, false);
            // keyboard restart once the game-over panel is up (and the continue offer has run out)
            if (OverTime > (CanRevive ? ReviveWindow : 1.2f) && RestartPressed()) Restart(false);
            return;
        }
        audioFx?.SetMotion(SpeedProgress, 1f, jumpTime >= 0, boostLeft > 0, Paused);
        if (Time.timeScale == 0) return;
        ReadInput();
        float speed = CurrentSpeed;
        distanceTravelled += speed * Time.deltaTime;
        boostLeft = Mathf.Max(0, boostLeft - Time.deltaTime);
        if (jumpTime >= 0)
        {
            jumpTime += Time.deltaTime / activeJumpDuration;
            if (jumpTime >= .72f && !landingCued) { landingCued = true; if (rider) rider.Land(); }
            // vertical speed at touch-down (d/dt of the jump arc) sizes the landing splash
            peakFallSpeed = 4f * activeJumpHeight * Mathf.Abs(1f - 2f * Mathf.Min(jumpTime, 1f)) / activeJumpDuration;
            if (jumpTime >= 1f) { jumpTime = -1f; LandingSplash(peakFallSpeed); OnLanded(); }
        }
        laneBlend = Mathf.MoveTowards(laneBlend, 1f, Time.deltaTime * 5f);
        var desired = new Vector3((lane - 1) * laneWidth, .15f, 0);
        // steering gets snappier as the run speeds up so lane changes keep pace with the traffic
        var position = Vector3.Lerp(player.position, desired, 1f - Mathf.Exp(-9f * RunnerCatalog.HandlingFactor * Mathf.Lerp(1f, 1.7f, SpeedProgress) * Time.deltaTime));
        position.y = .15f + JumpOffset + (jumpTime < 0 ? Mathf.Sin(Time.time * 7f) * .04f : 0f) - (Ducking ? .16f : 0f);
        // At speed the jetski pushes up the screen; a stumble knocks it back down, and it climbs again as it recovers.
        float screenTarget = ScreenBase + ScreenForward * Mathf.InverseLerp(forwardSpeed, TopSpeed, RunSpeed) - ScreenStumble * stumbleBlend + (boostLeft > 0 ? ScreenBoost : 0f);
        screenZ = Mathf.Lerp(screenZ, screenTarget, 1f - Mathf.Exp(-(screenTarget < screenZ ? 6f : 1.1f) * Time.deltaTime));
        position.z = screenZ;
        player.position = position;
        if (waterSurfaceMaterial != null) { waterSurfaceMaterial.SetFloat("_PlayerX",player.position.x); waterSurfaceMaterial.SetFloat("_Scroll",distanceTravelled); waterSurfaceMaterial.SetVector("_PlayerPos",new Vector4(player.position.x,JumpOffset,player.position.z,0)); }
        float pitch = jumpTime < 0 ? (Ducking ? 5f : 0f) : Mathf.Lerp(JumpNoseUp, JumpNoseDown, Mathf.SmoothStep(0f, 1f, jumpTime));
        pitch += stumbleBlend * Mathf.Sin(Time.time * 19f) * 7f;
        player.rotation = Quaternion.Slerp(player.rotation, Quaternion.Euler(pitch, Mathf.Clamp((desired.x-player.position.x)*LeanYaw,-MaxLeanYaw,MaxLeanYaw), Mathf.Clamp((desired.x-player.position.x)*-LeanRoll,-MaxLeanRoll,MaxLeanRoll)), Time.deltaTime*7f);
        // a ramp launches the jetski into a full barrel roll, finished before it lands
        if (jumpSpin && jumpTime >= 0) player.rotation = Quaternion.Euler(pitch, 0, 360f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jumpTime / JumpSpinShare)));
        movingWorld.position += Vector3.back * (speed * Time.deltaTime);
        // wake spray grows with speed and boost, and stops while the hull is out of the water
        float wake = Mathf.Lerp(.75f, 1.6f, SpeedProgress) * (boostLeft > 0 ? 1.45f : 1f);
        for (int i = 0; i < sprays.Count; i++)
        {
            var spray = sprays[i];
            var velocity = spray.velocityOverLifetime; velocity.z = -speed;
            var emission = spray.emission; emission.enabled = jumpTime < 0; emission.rateOverTime = sprayRates[i] * wake;
            var main = spray.main; main.startSpeedMultiplier = wake;
            main.startLifetimeMultiplier = Mathf.Min(1f, SprayTravel / Mathf.Max(speed, 1f));   // at speed, spray would otherwise fly past the camera as big blobs
        }
        ApplyAtmosphere();
        FollowCamera();
        UpdateExtras(speed);
        UpdateAmbientMeteors();
        UpdateWake();
        UpdateSeagulls();
        SpawnLandmarksUpTo(distanceTravelled + ShoreAhead);
        SpawnShoreUpTo(distanceTravelled + ShoreChunkAhead);
        SpawnCaveUpTo(distanceTravelled + ShoreAhead);
        RecycleWater();
        CleanupPassed();
        // look further ahead at speed so rows still appear ~5 s out instead of popping in close
        while (nextRowAt < distanceTravelled + Mathf.Max(spawnAhead, RunSpeed * 5f))
        {
            int pattern = Random.Range(0, 20);
            int selected = NextFreeLane(nextRowAt);
            int rowFirst = spawned.Count;
            bool busy = TrafficLane(nextRowAt) >= 0;
            bool hazards = nextRowAt > FirstHazardAt && obstaclePrefabs != null && obstaclePrefabs.Length > 0;
            float rowLength = 0f;
            if (!hazards) CreateCoinRow(selected, nextRowAt, Random.Range(3, 5));
            else if (pattern <= 5) CreateObstacleRow(selected, nextRowAt);
            else if (pattern <= 8 && pirateShipPrefab && Random.value < ShipChance(BiomeAt(nextRowAt))) { CreateShipRow(selected, nextRowAt); rowLength = shipLength; }
            else if (pattern <= 12) CreateObstacleRow(selected, nextRowAt);
            else if (pattern == 13 && rampPrefab) CreateRampRow(selected, nextRowAt);
            else if (pattern == 14) CreateLogRow(selected, nextRowAt, !busy && nextRowAt > 260f && Random.value < .4f);
            else if (pattern == 15) CreateBannerRow(selected, nextRowAt, !busy && nextRowAt > 320f && Random.value < .35f);
            else if (pattern == 16) CreateBiomeHazardRow(selected, nextRowAt);
            else if (pattern == 17 && nextRowAt > 150f) { CreatePowerUp(selected, nextRowAt - 6f); CreateObstacleRow(selected, nextRowAt); }
            else if (pattern == 18 && fuelPrefab) { CreateFuelPickup(selected, nextRowAt - 6f); CreateObstacleRow(selected, nextRowAt); }
            else if (pattern == 19) CreateZigzagRow(selected, nextRowAt);
            else CreateObstacleRow(selected, nextRowAt);
            // rows spread out in metres as speed grows, but less than speed does, so they still arrive faster
            // and they breathe: stretches of rush and calm instead of one even rhythm, never too tight to react to
            ClearTrafficLane(nextRowAt, rowFirst);
            if (hazards) SpawnTraffic(nextRowAt);
            float gap = rowLength + Mathf.Max(Random.Range(13f, 19f) * Mathf.Lerp(1f, 1.35f, SpeedProgress) * GapRhythm(nextRowAt), RunSpeed * MinRowSeconds);
            // the volcano throws extra meteors into the lane that is neither the way through nor the ships'
            if (hazards && BiomeAt(nextRowAt) == EnvironmentPreset.Volcanic && Random.value < ExtraMeteorChance)
                for (int l = 0; l < 3; l++)
                    if (l != selected && l != TrafficLane(nextRowAt)) { CreateLavaRock(l, nextRowAt + gap * .5f); break; }
            // a coin trail along the open lane fills the stretch up to the next row
            if (hazards && Random.value < CoinTrailChance) CreateCoinRow(selected, nextRowAt + TrailStart, Mathf.FloorToInt((gap - TrailStart) / 3.6f));
            if (hazards) SpawnTreasure(selected, nextRowAt, gap);
            ResolveOverlaps(rowFirst);
            nextRowAt += gap;
        }
    }

    // Coins and pickups never sit inside something else. A new row can land on the coin trail the last row
    // left in its lane, a pickup can land on a hazard: what is loose gives way to what is solid.
    const float OverlapMarginX=.9f, OverlapMarginZ=1.4f;
    static bool Loose(TriggerKind k)=>k<=TriggerKind.Chest;
    static bool Blocks(TriggerKind solid,TriggerKind loose)=>solid==TriggerKind.Obstacle||solid==TriggerKind.Ship||(loose==TriggerKind.Coin&&Loose(solid)&&solid!=TriggerKind.Coin);

#if JETSKI_BENCHMARK
    // Benchmark check: loose pickups sitting inside something solid right now, measured without any margin.
    public readonly List<string> OverlapNotes=new();
    public int CountOverlaps()
    {
        int n=0;
        foreach(var go in spawned)
        {
            if(!go||!go.TryGetComponent<RunnerTrigger>(out var loose)||!Loose(loose.Kind)) continue;
            foreach(var other in spawned)
            {
                if(other==go||!other||!other.TryGetComponent<RunnerTrigger>(out var solid)||!Blocks(solid.Kind,loose.Kind)) continue;
                var c=other.GetComponentInChildren<Collider>();
                if(c&&c.bounds.Contains(new Vector3(go.transform.position.x,c.bounds.center.y,go.transform.position.z)))
                {
                    n++;
                    if(OverlapNotes.Count<12) OverlapNotes.Add($"{loose.Kind} in {solid.Kind} '{other.name}' at {distanceTravelled:F0} m, x {go.transform.localPosition.x:F1}/{other.transform.localPosition.x:F1} z {go.transform.localPosition.z:F1}/{other.transform.localPosition.z:F1}");
                }
            }
        }
        return n;
    }
#endif

    void ResolveOverlaps(int firstNew)
    {
        Physics.SyncTransforms();
        for(int i=spawned.Count-1;i>=0;i--)
        {
            var go=spawned[i];
            if(!go||!go.TryGetComponent<RunnerTrigger>(out var loose)||!Loose(loose.Kind)) continue;
            var p=go.transform.position;
            for(int j=0;j<spawned.Count;j++)
            {
                if(j==i||(i<firstNew&&j<firstNew)) continue;   // older pairs were already checked
                var other=spawned[j];
                if(!other||!other.TryGetComponent<RunnerTrigger>(out var solid)||!Blocks(solid.Kind,loose.Kind)) continue;
                var c=other.GetComponentInChildren<Collider>();
                if(!c) continue;
                var b=c.bounds; b.Expand(new Vector3(OverlapMarginX,0f,OverlapMarginZ));
                if(!b.Contains(new Vector3(p.x,b.center.y,p.z))) continue;
                Destroy(go); spawned.RemoveAt(i);
                break;
            }
        }
    }

    // Pirate traffic is heaviest around the harbor and in the storm, rare in the volcanic zone.
    static float ShipChance(EnvironmentPreset biome) => biome switch
    {
        EnvironmentPreset.PirateCove => 1f, EnvironmentPreset.Storm => 1f, EnvironmentPreset.IceCave => .8f,
        EnvironmentPreset.Volcanic => .6f, _ => .85f,
    };

    bool RestartPressed() =>
        Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Return) ||
        Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began);

    void ReadInput()
    {
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) ChangeLane(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) ChangeLane(1);
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Space)) PlayerJump();
        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) DownAction();
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) TogglePause();
        if (Input.touchCount == 0) return;
        var touch = Input.GetTouch(0);
        // touches that start on a HUD button (pause) are not steering
        if (touch.phase == TouchPhase.Began) { touchStart = touch.position; touchSwiped = ui != null && ui.IsOverUI(touch.fingerId); }
        // a swipe fires as soon as the finger has moved far enough, not on release, so it feels instant
        if (!touchSwiped && (touch.phase == TouchPhase.Moved || touch.phase == TouchPhase.Ended))
        {
            var delta = touch.position - touchStart;
            if (delta.magnitude > Screen.height * .045f)
            {
                touchSwiped = true;
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) ChangeLane(delta.x > 0 ? 1 : -1);
                else if (delta.y > 0) PlayerJump();
                else DownAction();
            }
            else if (touch.phase == TouchPhase.Ended) ChangeLane(touch.position.x > Screen.width * .5f ? 1 : -1);
        }
    }

    void StartJump(float duration, float height)
    {
        activeJumpDuration = duration; activeJumpHeight = height;
        jumpTime = 0f; landingCued = false; jumpSpin = false;
        if (rider) rider.Jump();
        duckLeft = 0f;
        audioFx?.Jump();
        TakeoffSplash(height);
    }

    // Hop off the water; a little shorter at top speed so the landing stays readable.
    void PlayerJump()
    {
        if (jumpTime >= 0) return;
        RunnerMissions.Add(RunnerMissions.Goal.Jumps, 1);
        StartJump(playerJumpDuration * Mathf.Lerp(1f, .82f, SpeedProgress), playerJumpHeight);
    }

    // Swipe down in the air: drop straight back to the water, keeping the current height.
    void Dive()
    {
        if (jumpTime < 0 || jumpTime >= .9f) return;
        float t = jumpTime > .5f ? jumpTime : 1f - jumpTime;  // same height, now on the way down
        activeJumpDuration *= .4f;
        jumpTime = t;
    }
    void ChangeLane(int step)
    {
        int next = Mathf.Clamp(lane + step, 0, 2);
        if (next != lane && rider) rider.Lean(step);
        // carving throws a sheet of water off the outside of the turn
        if (next != lane && jumpTime < 0) { CarveSplash(step); audioFx?.Carve(); }
        if (next != lane) prevLane = lane;
        lane = next;
    }

    void CreateMaterials()
    {
        bool ice = environment == EnvironmentPreset.IceCave;
        sea = Make(ice ? "Ice cave | dark teal water" : "Ocean | tropical blue", ice ? new Color(.005f,.2f,.28f) : new Color(.015f,.39f,.59f), .22f,.48f);
        seaLight = Make("Wave facets", ice ? new Color(.05f,.78f,.78f) : new Color(.03f,.73f,.82f), .12f,.52f);
        foam = Make("Sea foam", new Color(.83f,.97f,1f), 0,.3f);
        gold = Make("Gold", new Color(1f,.57f,.025f), .68f,.78f);
        orange = Make("Jetski orange", new Color(1f,.19f,.025f), .14f,.55f);
        cyan = Make("Jetski turquoise", new Color(.015f,.76f,.84f), .2f,.65f);
        charcoal = Make("Graphite", new Color(.018f,.04f,.065f), .18f,.4f);
        skin = Make("Rider skin", new Color(.53f,.24f,.11f), 0,.35f);
        wood = Make("Pirate ship timber", new Color(.24f,.075f,.025f), 0,.32f);
        rock = Make("Island rock", new Color(.29f,.37f,.39f), 0,.25f);
        palmLeaf = Make("Palm leaves", new Color(.16f,.48f,.16f), 0,.35f);
    }
    Material Make(string n, Color c, float metallic, float smooth)
    {
        var shader = RunnerCurve.Surface;
        if (!shader) shader = Shader.Find("Standard");
        if (!shader) shader = Shader.Find("Diffuse");
        if (shader == null)
        {
            if (fallbackShader == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fallbackShader = probe.GetComponent<Renderer>().sharedMaterial.shader;
                Destroy(probe);
            }
            shader = fallbackShader;
        }
        if (shader == null) throw new System.InvalidOperationException("No compatible Unity shader is available for runtime materials.");
        var m = new Material(shader) { name=n, color=c, enableInstancing=true };   // repeated clouds, palms and props share one draw call
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        return m;
    }

    const float PhoneShadowDistance=30f;

    void CreateLightingAndSky()
    {
        // Colours, fog and sun direction are driven every frame by ApplyAtmosphere for the current biome.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        sun = new GameObject("Biome sunlight").AddComponent<Light>();
        sun.type=LightType.Directional; sun.shadows=LightShadows.Soft; sun.shadowStrength=.7f; sun.shadowBias=.03f; sun.shadowNormalBias=.3f;
        // every caster inside this distance is drawn a second time, so phones only shade what is close to the jetski
        QualitySettings.shadowDistance=QualitySettings.GetQualityLevel()>=3?70:PhoneShadowDistance;
    }

    void CreateOcean()
    {
        movingWorld = new GameObject("Endless scenery and pickups").transform;
        // One ocean for every biome; ApplyAtmosphere retints it (turquoise, glacial, lava-dark, storm grey).
        var waterShader = tropicalWaterShader ? tropicalWaterShader : Shader.Find("JetskiRunner/TropicalWater");
        waterSurfaceMaterial = waterShader ? new Material(waterShader) : sea;
        TropicalWaterSurface.Create(waterSurfaceMaterial, -.42f);
    }

    void CreatePlayer()
    {
        player=new GameObject("Player Jetski").transform; player.position=new Vector3(0,.13f,0);
        player.gameObject.AddComponent<Rigidbody>().isKinematic=true;
        player.gameObject.AddComponent<CapsuleCollider>().radius=.78f;
        if (riderPrefab)
        {
            var model=Instantiate(riderPrefab,player);
            // Pirate Escape prefabs are already turned to face +Z and authored with the waterline at y=0.
            model.transform.localPosition=new Vector3(0,WaterY-.15f,0);
            model.transform.localRotation=Quaternion.identity;
            model.transform.localScale=Vector3.one;
            rider=model.GetComponentInChildren<PirateRider>();
            return;
        }
        CreateHullMesh("Shaped low-poly jetski hull",player,charcoal);
        CreateDeckMesh("Turquoise upper deck",player,cyan);
        CreateDeckMesh("Orange nose stripe",player,orange,.58f,.93f,.67f);
        Piece("Padded seat",PrimitiveType.Capsule,player,new Vector3(0,.28f,-.48f),new Vector3(.34f,.12f,.58f),charcoal);
        Piece("Rider jacket",PrimitiveType.Capsule,player,new Vector3(0,.68f,-.13f),new Vector3(.32f,.42f,.28f),orange).transform.localRotation=Quaternion.Euler(34,0,0);
        Piece("Life vest center",PrimitiveType.Cube,player,new Vector3(0,.68f,-.105f),new Vector3(.30f,.31f,.30f),charcoal);
        Piece("Vest back panel",PrimitiveType.Cube,player,new Vector3(0,.72f,-.31f),new Vector3(.38f,.25f,.07f),orange);
        Piece("Rider helmet",PrimitiveType.Sphere,player,new Vector3(0,1.22f,.12f),new Vector3(.30f,.34f,.29f),skin);
        Piece("Helmet crown",PrimitiveType.Sphere,player,new Vector3(0,1.36f,.10f),new Vector3(.31f,.22f,.30f),charcoal);
        Piece("Helmet orange stripe",PrimitiveType.Cube,player,new Vector3(0,1.37f,.16f),new Vector3(.08f,.12f,.28f),orange);
        CreateLimb("Left forearm",player,new Vector3(-.27f,.84f,-.04f),new Vector3(-.34f,.55f,.43f),skin,.105f);
        CreateLimb("Right forearm",player,new Vector3(.27f,.84f,-.04f),new Vector3(.34f,.55f,.43f),skin,.105f);
        CreateLimb("Left leg",player,new Vector3(-.19f,.43f,-.28f),new Vector3(-.31f,.22f,-.70f),charcoal,.145f);
        CreateLimb("Right leg",player,new Vector3(.19f,.43f,-.28f),new Vector3(.31f,.22f,-.70f),charcoal,.145f);
        Piece("Handlebar",PrimitiveType.Cylinder,player,new Vector3(0,.54f,.45f),new Vector3(.045f,.045f,.42f),charcoal).transform.localRotation=Quaternion.Euler(0,0,90);
        Piece("Left handle grip",PrimitiveType.Sphere,player,new Vector3(-.34f,.55f,.43f),new Vector3(.10f,.08f,.09f),orange);
        Piece("Right handle grip",PrimitiveType.Sphere,player,new Vector3(.34f,.55f,.43f),new Vector3(.10f,.08f,.09f),orange);
        Piece("Rear jet nozzle",PrimitiveType.Cylinder,player,new Vector3(0,-.12f,-1.04f),new Vector3(.22f,.22f,.10f),cyan).transform.localRotation=Quaternion.Euler(90,0,0);
        for(int i=0;i<16;i++)
        {
            float x=Random.Range(-.78f,.78f), z=-1.2f-i*.3f;
            var spray=CreatePrimitive("Jetski spray",PrimitiveType.Sphere,movingWorld,new Vector3(x,-.15f,z),new Vector3(Random.Range(.11f,.28f),.09f,Random.Range(.22f,.48f)),foam);
            spray.transform.rotation=Quaternion.Euler(0,Random.Range(-18,18),0);
        }
    }

    void CreateHullMesh(string objectName,Transform parent,Material material)
    {
        float[] z={-1.18f,-.88f,-.42f,.25f,.78f,1.12f};
        float[] w={.42f,.61f,.64f,.55f,.42f,.18f};
        var vertices=new List<Vector3>(); var triangles=new List<int>();
        for(int i=0;i<z.Length;i++)
        {
            float y=i<2?-.08f:-.12f, bottom=-.27f;
            vertices.Add(new Vector3(-w[i],y,z[i])); vertices.Add(new Vector3(-w[i]*.83f,bottom,z[i]));
            vertices.Add(new Vector3(0,bottom-.025f,z[i])); vertices.Add(new Vector3(w[i]*.83f,bottom,z[i]));
            vertices.Add(new Vector3(w[i],y,z[i]));
        }
        for(int i=0;i<z.Length-1;i++) for(int side=0;side<4;side++)
        {
            int a=i*5+side,b=(i+1)*5+side,c=(i+1)*5+side+1,d=i*5+side+1;
            triangles.Add(a);triangles.Add(b);triangles.Add(c); triangles.Add(a);triangles.Add(c);triangles.Add(d);
        }
        var mesh=new Mesh{name="Jetski angular hull mesh"}; mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        var go=new GameObject(objectName);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
    }

    void CreateDeckMesh(string objectName,Transform parent,Material material,float from=.72f,float to=-.92f,float widthScale=.82f)
    {
        var verts=new[]{new Vector3(-.43f,.055f,from),new Vector3(.43f,.055f,from),new Vector3(.55f,.055f,.10f),new Vector3(.46f,.055f,to),new Vector3(-.46f,.055f,to),new Vector3(-.55f,.055f,.10f)};
        for(int i=0;i<verts.Length;i++) verts[i]=new Vector3(verts[i].x*widthScale,verts[i].y,verts[i].z);
        var mesh=new Mesh{name=objectName+" mesh"};mesh.vertices=verts;mesh.triangles=new[]{0,2,1,0,3,2,0,4,3,0,5,4};mesh.RecalculateNormals();
        var go=new GameObject(objectName);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
    }

    void CreateLimb(string name,Transform parent,Vector3 start,Vector3 end,Material material,float radius)
    {
        Vector3 delta=end-start;var limb=Piece(name,PrimitiveType.Capsule,parent,(start+end)*.5f,new Vector3(radius,delta.magnitude*.5f+radius,radius),material);
        limb.transform.localRotation=Quaternion.FromToRotation(Vector3.up,delta.normalized);
    }

    // Low chase camera like the Blender gameplay preview: rider in the bottom third, horizon about a third down.
    static readonly Vector3 CameraOffset=new Vector3(0,3.2f,-6.7f);
    const float CameraPitch=11.5f;    // the curved world lowers the horizon; looking further down brings it back up the screen
    const float CurveCullMargin=22f;   // things above the view on the flat world still bend down into it
    const float WideLens=4f;   // the closer camera still has to show the lanes on both sides
    void CreateCamera()
    {
        gameCamera=new GameObject("Portrait chase camera").AddComponent<Camera>();
        gameCamera.tag="MainCamera"; gameCamera.fieldOfView=AtmosphereOf(CurrentBiome).fov+WideLens; gameCamera.nearClipPlane=.1f; gameCamera.farClipPlane=620;
        gameCamera.clearFlags=CameraClearFlags.SolidColor;
        gameCamera.transform.position=CameraOffset; gameCamera.transform.rotation=Quaternion.Euler(CameraPitch,0,0);
        gameCamera.aspect=9f/16f;
        gameCamera.gameObject.AddComponent<AudioListener>();
        // depth powers the water's contact foam and the soft particles
        gameCamera.depthTextureMode|=DepthTextureMode.Depth;
        // post-processing costs too much on the low quality tiers
        // lower settings skip bloom and grading but keep the faint blur at the screen edges
        postFx=RunnerPostFX.Attach(gameCamera,postFxShader?postFxShader:Shader.Find("JetskiRunner/PostFX"),QualitySettings.GetQualityLevel()<3);
        var skyShaderToUse=skyShader?skyShader:Shader.Find("JetskiRunner/SkyGradient");
        if(skyShaderToUse)
        {
            var dome=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name="Sky dome"; Destroy(dome.GetComponent<Collider>());
            dome.transform.SetParent(gameCamera.transform,false);
            dome.transform.localScale=Vector3.one*1100f;
            skyMaterial=new Material(skyShaderToUse);
            var r=dome.GetComponent<Renderer>(); r.sharedMaterial=skyMaterial; r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows=false;
        }
    }

    // After every camera move of the frame, opening sequence included.
    // Taller only: the aspect shrinks with the wider angle so nothing extra is drawn off to the sides.
    void LateUpdate()
    {
        if(!gameCamera) return;
        float cullFov=gameCamera.fieldOfView+CurveCullMargin;
        float cullAspect=gameCamera.aspect*Mathf.Tan(gameCamera.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Tan(cullFov*.5f*Mathf.Deg2Rad);
        gameCamera.cullingMatrix=Matrix4x4.Perspective(cullFov,cullAspect,gameCamera.nearClipPlane,gameCamera.farClipPlane)*gameCamera.worldToCameraMatrix;
    }

    void FollowCamera()
    {
        var target=CameraOffset+new Vector3(player.position.x*.78f,JumpOffset*.35f,0);
        gameCamera.transform.position=Vector3.Lerp(gameCamera.transform.position,target,1f-Mathf.Exp(-7f*Time.deltaTime));
        // short dip + shake on splash-down
        if(cameraKick>0)
        {
            cameraKick=Mathf.MoveTowards(cameraKick,0f,Time.deltaTime*2.2f);
            gameCamera.transform.position+=new Vector3(Mathf.Sin(Time.time*55f)*.06f,-.22f-Mathf.Sin(Time.time*47f)*.05f,0)*cameraKick;
        }
        float roll=Mathf.Clamp((player.position.x-gameCamera.transform.position.x/.78f)*CameraRoll,-MaxCameraRoll,MaxCameraRoll);
        gameCamera.transform.rotation=Quaternion.Slerp(gameCamera.transform.rotation,Quaternion.Euler(CameraPitch,0,roll),1f-Mathf.Exp(-6f*Time.deltaTime));
        gameCamera.fieldOfView=Mathf.Lerp(gameCamera.fieldOfView,atmosphere.fov+WideLens+(boostLeft>0?7:0),Time.deltaTime*3f);
    }

    // White spray fans off both sides of the hull plus a rooster tail, as in the gameplay render.
    const float SprayTravel=5f, SprayMaxScreenSize=.035f;   // spray stays around the hull; past it, it smeared the lower screen

    void CreateSpray()
    {
        var mat=splashMaterial?splashMaterial:sprayMaterial;
        if(!mat) return;
        if(splashMaterial)
        {
            // Hull spray: low wide sheets peeling off both chines, a tall rooster tail and fine bow mist.
            sprays.Add(MakeSpray("Left spray sheet",new Vector3(-.62f,-.28f,.1f),new Vector3(-1f,.55f,-.7f),85,5.6f,.95f,mat,.4f,.7f,26,.95f));
            sprays.Add(MakeSpray("Right spray sheet",new Vector3(.62f,-.28f,.1f),new Vector3(1f,.55f,-.7f),85,5.6f,.95f,mat,.4f,.7f,26,.95f));
            sprays.Add(MakeSpray("Rooster tail",new Vector3(0,-.25f,-1.35f),new Vector3(0,.85f,-1f),45,6.2f,.9f,mat,.4f,.65f,9,.9f));
            sprays.Add(MakeSpray("Bow mist",new Vector3(0,-.3f,.9f),new Vector3(0,.35f,-1f),30,2.2f,.45f,mat,.3f,.55f,55,.45f));
            sprays.Add(MakeSpray("Wake droplets",new Vector3(0,-.25f,-1.2f),new Vector3(0,.6f,-1f),70,4f,.22f,mat,.3f,.55f,35,1f));
        }
        else
        {
            sprays.Add(MakeSpray("Left spray fan",new Vector3(-.55f,-.25f,-.2f),new Vector3(-1f,.42f,-.55f),200,6.5f,.32f,mat));
            sprays.Add(MakeSpray("Right spray fan",new Vector3(.55f,-.25f,-.2f),new Vector3(1f,.42f,-.55f),200,6.5f,.32f,mat));
            sprays.Add(MakeSpray("Rooster tail",new Vector3(0,-.2f,-1.3f),new Vector3(0,.55f,-1f),140,4.5f,.38f,mat));
        }
        foreach(var s in sprays) sprayRates.Add(s.emission.rateOverTime.constant);
        CreateSplashSystems();
    }
    ParticleSystem MakeSpray(string name,Vector3 local,Vector3 direction,float rate,float speed,float size,Material material,
        float minLife=.45f,float maxLife=.8f,float coneAngle=14,float alpha=.85f)
    {
        var go=new GameObject(name); go.transform.SetParent(player,false);
        go.transform.localPosition=local; go.transform.localRotation=Quaternion.LookRotation(direction.normalized);
        var ps=go.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.startLifetime=new ParticleSystem.MinMaxCurve(minLife,maxLife);
        main.startSpeed=new ParticleSystem.MinMaxCurve(speed*.6f,speed);
        main.startSize=new ParticleSystem.MinMaxCurve(size*.35f,size);
        main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2f);
        main.startColor=new Color(1,1,1,alpha);
        main.gravityModifier=1.4f;
        main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.maxParticles=900;
        var emission=ps.emission; emission.rateOverTime=rate;
        var shape=ps.shape; shape.shapeType=ParticleSystemShapeType.Cone; shape.angle=coneAngle; shape.radius=.12f;
        var velocity=ps.velocityOverLifetime; velocity.enabled=true; velocity.space=ParticleSystemSimulationSpace.World;
        velocity.x=new ParticleSystem.MinMaxCurve(0); velocity.y=new ParticleSystem.MinMaxCurve(0); velocity.z=new ParticleSystem.MinMaxCurve(-forwardSpeed);
        var sizeLife=ps.sizeOverLifetime; sizeLife.enabled=true; sizeLife.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,.6f,1,1.6f));
        var fade=ps.colorOverLifetime; fade.enabled=true;
        var gradient=new Gradient(); gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(.9f,0),new GradientAlphaKey(.6f,.5f),new GradientAlphaKey(0,1)});
        fade.color=gradient;
        var renderer=go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial=material; renderer.maxParticleSize=SprayMaxScreenSize;
        ps.Play();
        return ps;
    }

    // ---------- one-shot splashes (takeoff, landing, carving, impacts) ----------

    void CreateSplashSystems()
    {
        if(!splashMaterial) return;
        splashDrops=MakeBurstSystem("Splash droplets",splashMaterial,1.5f,false);
        if(foamRingMaterial) splashRings=MakeBurstSystem("Splash foam rings",foamRingMaterial,0f,true);
    }

    static ParticleSystem MakeBurstSystem(string name,Material material,float gravity,bool flatOnWater)
    {
        var ps=new GameObject(name).AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.simulationSpace=ParticleSystemSimulationSpace.World; main.gravityModifier=gravity;
        main.maxParticles=flatOnWater?60:1500; main.playOnAwake=false; main.loop=false;
        var emission=ps.emission; emission.enabled=false;
        var shape=ps.shape; shape.enabled=false;
        var sizeLife=ps.sizeOverLifetime; sizeLife.enabled=true;
        sizeLife.size=new ParticleSystem.MinMaxCurve(1,flatOnWater?AnimationCurve.EaseInOut(0,.35f,1,1.6f):new AnimationCurve(new Keyframe(0,.5f),new Keyframe(.25f,1f),new Keyframe(1,.7f)));
        var fade=ps.colorOverLifetime; fade.enabled=true;
        var g=new Gradient();
        g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                  flatOnWater?new[]{new GradientAlphaKey(.9f,0),new GradientAlphaKey(.6f,.45f),new GradientAlphaKey(0,1)}
                             :new[]{new GradientAlphaKey(1f,0),new GradientAlphaKey(.85f,.6f),new GradientAlphaKey(0,1)});
        fade.color=g;
        var r=ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial=material;
        if(flatOnWater){ r.renderMode=ParticleSystemRenderMode.HorizontalBillboard; r.sortingFudge=10; }
        return ps;
    }

    // drift: how fast the water itself moves past the camera, so splashes stay where they hit the water
    void EmitDrops(Vector3 origin,int count,Vector3 baseVelocity,float spread,float upMin,float upMax,float sizeMin,float sizeMax,float drift)
    {
        if(!splashDrops) return;
        var p=new ParticleSystem.EmitParams();
        for(int i=0;i<count;i++)
        {
            var dir=Random.insideUnitCircle*spread;
            p.position=origin+new Vector3(Random.Range(-.25f,.25f),0,Random.Range(-.25f,.25f));
            p.velocity=baseVelocity+new Vector3(dir.x,Random.Range(upMin,upMax),dir.y-drift);
            p.startSize=Random.Range(sizeMin,sizeMax);
            p.startLifetime=Random.Range(.55f,1.05f);
            p.rotation=Random.Range(0f,360f);
            p.startColor=new Color(1,1,1,Random.Range(.75f,1f));
            splashDrops.Emit(p,1);
        }
    }

    void EmitRing(Vector3 origin,float size,float drift)
    {
        if(!splashRings) return;
        var p=new ParticleSystem.EmitParams
        {
            position=new Vector3(origin.x,WaterY+.04f,origin.z), velocity=new Vector3(0,0,-drift),
            startSize=size, startLifetime=.9f, rotation=Random.Range(0f,360f), startColor=Color.white,
        };
        splashRings.Emit(p,1);
    }

    Vector3 WaterAt(Vector3 p,float forward=0f)=>new(p.x,WaterY+.05f,p.z+forward);

    void TakeoffSplash(float height)
    {
        float k=Mathf.Clamp(height/1.7f,.8f,1.4f), drift=CurrentSpeed;
        EmitDrops(WaterAt(player.position,-.8f),Mathf.RoundToInt(28*k),new Vector3(0,0,-1.5f),3.2f,2.5f,5.5f*k,.35f,.85f,drift);
        EmitRing(WaterAt(player.position,-.4f),2.2f*k,drift);
    }

    // Splash-down: a crown thrown outwards, a tall central plume, two spreading rings and a camera dip.
    void LandingSplash(float fallSpeed)
    {
        float k=Mathf.Clamp(fallSpeed/9f,.6f,1.8f), drift=CurrentSpeed;
        var at=WaterAt(player.position,.2f);
        if(splashDrops)
        {
            int crown=Mathf.RoundToInt(46*k);
            var p=new ParticleSystem.EmitParams();
            for(int i=0;i<crown;i++)
            {
                float a=i/(float)crown*Mathf.PI*2f+Random.Range(-.1f,.1f), out_=Random.Range(2.8f,4.6f)*k;
                p.position=at+new Vector3(Mathf.Cos(a)*.7f,0,Mathf.Sin(a)*1.1f);
                p.velocity=new Vector3(Mathf.Cos(a)*out_,Random.Range(3.2f,5.8f)*Mathf.Sqrt(k),Mathf.Sin(a)*out_*.6f-drift);
                p.startSize=Random.Range(.45f,1.05f)*Mathf.Sqrt(k); p.startLifetime=Random.Range(.6f,1.05f);
                p.rotation=Random.Range(0f,360f); p.startColor=new Color(1,1,1,Random.Range(.8f,1f));
                splashDrops.Emit(p,1);
            }
        }
        // central plume just behind the hull so it frames the rider instead of covering them
        EmitDrops(at+Vector3.back*.9f,Mathf.RoundToInt(10*k),Vector3.zero,.8f,4.5f*k,7f*k,.4f,.8f,drift);
        EmitRing(at,3.4f*k,drift);
        EmitRing(at+Vector3.back*.6f,2f*k,drift);
        cameraKick=Mathf.Max(cameraKick,.35f*k);
        audioFx?.Splash(k);
    }

    void CarveSplash(int step)
    {
        float drift=CurrentSpeed, k=Mathf.Lerp(.85f,1.4f,SpeedProgress);
        var side=WaterAt(player.position,-.3f)+Vector3.right*(-step*.55f);
        EmitDrops(side,Mathf.RoundToInt(18*k),new Vector3(-step*3.8f*k,0,-1f),1.4f,2f,4.2f,.4f,.9f,drift);
    }

    void ImpactSplash(Vector3 at,float scale,float? driftOverride=null)
    {
        float drift=driftOverride??CurrentSpeed;
        EmitDrops(WaterAt(at),Mathf.RoundToInt(40*scale),Vector3.zero,4f*scale,3f,7.5f*scale,.5f,1.2f,drift);
        EmitRing(WaterAt(at),3f*scale,drift);
        audioFx?.Splash(scale);
    }

    // Storm rain and volcanic embers follow the camera; ApplyAtmosphere sets their emission per biome.
    void CreateWeather()
    {
        if(!sprayMaterial) return;
        rain=MakeWeather("Storm rain",new Vector3(0,9,12),new Vector3(22,1,30),new Color(.78f,.84f,.94f,.8f),.07f,.12f,new Vector3(-1f,-15f,-5f),true);
        embers=MakeWeather("Volcanic embers",new Vector3(0,-.5f,18),new Vector3(30,1,40),new Color(1f,.48f,.12f,.95f),.08f,.16f,new Vector3(0,2.4f,-3),false);
    }
    ParticleSystem MakeWeather(string name,Vector3 local,Vector3 box,Color color,float minSize,float maxSize,Vector3 velocity,bool streaks)
    {
        var go=new GameObject(name); go.transform.SetParent(gameCamera.transform,false); go.transform.localPosition=local;
        go.transform.rotation=Quaternion.identity;
        var ps=go.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.startLifetime=streaks?new ParticleSystem.MinMaxCurve(.75f,1.1f):new ParticleSystem.MinMaxCurve(2.5f,4f);
        main.startSpeed=0; main.startSize=new ParticleSystem.MinMaxCurve(minSize,maxSize); main.startColor=color;
        main.simulationSpace=ParticleSystemSimulationSpace.World; main.maxParticles=streaks?1100:400;
        var emission=ps.emission; emission.rateOverTime=0;
        var shape=ps.shape; shape.shapeType=ParticleSystemShapeType.Box; shape.scale=box;
        var vel=ps.velocityOverLifetime; vel.enabled=true; vel.space=ParticleSystemSimulationSpace.World;
        vel.x=new ParticleSystem.MinMaxCurve(velocity.x,velocity.x); vel.y=new ParticleSystem.MinMaxCurve(velocity.y*.8f,velocity.y); vel.z=new ParticleSystem.MinMaxCurve(velocity.z,velocity.z); // all TwoConstants: mixed modes are rejected
        if(!streaks){ var noise=ps.noise; noise.enabled=true; noise.strength=.8f; noise.frequency=.4f; }
        var renderer=go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial=sprayMaterial;
        if(streaks){ renderer.renderMode=ParticleSystemRenderMode.Stretch; renderer.velocityScale=.1f; renderer.lengthScale=2f; }
        ps.Play();
        return ps;
    }

    void CreateShore()
    {
        scenery=new TropicalScenery(Make,sideRockPrefab,dockBarrelPrefab,pirateShipPrefab,BiomeCount,shoreModels);
        scenery.BuildBackdrop();
        SpawnLandmarksUpTo(ShoreAhead);
        SpawnShoreUpTo(ShoreChunkAhead);
        SpawnCaveUpTo(ShoreAhead);
    }

    const float ShoreAhead=190f, RainRate=650f;

    // Historic castles alternate along the coast of every open-water biome except the volcano, swapping sides as they go.
    // clearBefore/clearAfter: shore-free stretch on that side, so palms do not hide the castle on the approach.
    static readonly (string model,float inset,float clearBefore,float clearAfter,Vector3 scale)[] Landmarks=
    {
        ("35-kiz-kalesi",31f,75f,30f,new Vector3(1.15f,1.45f,1.15f)),
        ("36-yumurtalik-kalesi",18f,60f,22f,new Vector3(1.25f,1.25f,1.25f)),
    };
    const float LandmarkFirst=140f,LandmarkStep=200f;
    int nextLandmark;

    static int LandmarkSide(int slot)=>((slot+1)/2)%2==0?1:-1;
    static bool LandmarkBiome(EnvironmentPreset b)=>b==EnvironmentPreset.TropicalRun||b==EnvironmentPreset.PirateCove||b==EnvironmentPreset.Storm;
    bool LandmarkAt(int slot)
    {
        float z=LandmarkFirst+slot*LandmarkStep;
        return slot>=0 && LandmarkBiome(BiomeAt(z-60f)) && LandmarkBiome(BiomeAt(z+40f));   // keeps clear of the cave gate and the lava coast
    }

    // Keeps shore chunks from growing through or in front of a castle.
    bool ShoreReserved(int side,float z)
    {
        int near=Mathf.FloorToInt((z-LandmarkFirst)/LandmarkStep);
        for(int slot=near;slot<=near+1;slot++)
        {
            if(!LandmarkAt(slot)||LandmarkSide(slot)!=side) continue;
            var l=Landmarks[slot%Landmarks.Length];
            float at=LandmarkFirst+slot*LandmarkStep;
            if(z>at-l.clearBefore && z<at+l.clearAfter) return true;
        }
        return false;
    }

    void SpawnLandmarksUpTo(float limit)
    {
        if(scenery==null) return;
        for(;LandmarkFirst+nextLandmark*LandmarkStep<=limit;nextLandmark++)
        {
            if(!LandmarkAt(nextLandmark)) continue;
            var l=Landmarks[nextLandmark%Landmarks.Length];
            var castle=scenery.SpawnLandmark(movingWorld,l.model,LandmarkSide(nextLandmark),l.inset,LandmarkFirst+nextLandmark*LandmarkStep,l.scale);
            if(castle) spawned.Add(castle);
        }
    }

    // Shore chunks take the biome of the spot they spawn at, so the next biome is visible ahead before the player arrives.
    const float ShoreChunkAhead=150f;    // landmarks still appear further out; small shore chunks are barely visible past this
    const float ShoreGapMin=15f,ShoreGapMax=22f,OpenShoreGapMin=17f,OpenShoreGapMax=27f;
    const int ShoreChunkCopies=3;

    // Only the harbor biomes are packed tight; the others keep their open coast and the draw calls that saves.
    static float ShoreGap(EnvironmentPreset biome)=>biome==EnvironmentPreset.TropicalRun||biome==EnvironmentPreset.PirateCove
        ?Random.Range(ShoreGapMin,ShoreGapMax):Random.Range(OpenShoreGapMin,OpenShoreGapMax);

    void SpawnShoreUpTo(float limit)
    {
        if(scenery==null) return;
        for(int s=0;s<2;s++)
            while(nextShoreAt[s]<limit)
            {
                var biome=BiomeAt(nextShoreAt[s]);
                if(ShoreReserved(s==0?-1:1,nextShoreAt[s])){ nextShoreAt[s]+=ShoreGap(biome); continue; }
                var chunk=scenery.SpawnShore(movingWorld,s==0?-1:1,nextShoreAt[s],(int)biome,BiomeNames[(int)biome]);
                if(chunk) spawned.Add(chunk);
                nextShoreAt[s]+=Mathf.Max(ShoreGap(biome),scenery.LastChunkLength);
            }
    }

    // Cave passage: ice tunnel segments laid end to end over the whole cave biome, with a glacier at each mouth.
    void SpawnCaveUpTo(float limit)
    {
        if(!iceTunnelPrefab || scenery==null) return;
        float step=iceTunnelLength;
        while(nextCaveAt<limit)
        {
            float zoneStart=Mathf.Floor(nextCaveAt/biomeLength+1e-4f)*biomeLength, zoneEnd=zoneStart+biomeLength;
            if(BiomeAt(zoneStart+1f)!=EnvironmentPreset.IceCave){ nextCaveAt=zoneEnd; continue; }
            if(nextCaveAt+step>zoneEnd+.01f){ nextCaveAt=zoneEnd; continue; }
            bool first=nextCaveAt<=zoneStart+.01f, last=nextCaveAt+2f*step>zoneEnd+.01f;
            if(first) spawned.Add(scenery.SpawnGlacierMouth(movingWorld,zoneStart,true));
            SpawnTunnelSegment(nextCaveAt);
            if(last) spawned.Add(scenery.SpawnGlacierMouth(movingWorld,nextCaveAt+step,false));
            nextCaveAt+=step;
        }
    }

    void SpawnTunnelSegment(float start)
    {
        var segment=Instantiate(iceTunnelPrefab,movingWorld);
        segment.name="Cave passage | ice tunnel segment";
        if(!tunnelMeasured)
        {
            // the model's geometry sits behind its pivot; measure once so segments start exactly at 'start'
            segment.transform.localPosition=Vector3.zero;
            var r=segment.GetComponentsInChildren<Renderer>();
            float min=float.MaxValue; foreach(var x in r) min=Mathf.Min(min,movingWorld.InverseTransformPoint(x.bounds.min).z);
            tunnelMinZ=r.Length>0?min:0f; tunnelMeasured=true;
        }
        segment.transform.localPosition=new Vector3(0,WaterY,start-tunnelMinZ);
        // the shared ocean (retinted glacial teal) replaces the segment's own water so the wake foam keeps working
        foreach(var t in segment.GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("Ice_Tunnel_Water")) foreach(var rr in t.GetComponents<Renderer>()) rr.enabled=false;
        spawned.Add(segment);
        var decor=scenery.SpawnTunnelDecor(movingWorld,WaterY,start,iceTunnelLength);
        if(decor) spawned.Add(decor);
    }

    // Pirate ships work like lane-blocking traffic: some lie at anchor, others sail head-on down a lane.
    const float ExtraMeteorChance=.35f, MinRowSeconds=.62f, RhythmLength=260f, RhythmDepth=.12f, DodgeSeconds=.55f, FirstHazardAt=40f, TrailStart=8f;

    // The open lane drifts at most one lane per row, so one swipe is always enough to stay on the way through.
    int freeLane=1;
    int NextFreeLane(float z)
    {
        freeLane=Mathf.Clamp(freeLane+Random.Range(-1,2),0,2);
        if(freeLane==TrafficLane(z)) freeLane=1;
        return freeLane;
    }
    static float GapRhythm(float z)=>1f+RhythmDepth*Mathf.Sin(z*Mathf.PI*2f/RhythmLength);

    // Traffic: for most of each stretch one outer lane belongs to ships sailing head-on, at speeds the player has to read.
    // Rows stay out of that lane and the open lane stays out of it too, so there is always a way through.
    const float TrafficStretch=180f, TrafficFrom=120f, SailGapMin=45f, SailGapMax=90f;
    const int TrafficRestEvery=4;
    static readonly float[] SailTiers={.7f,1.25f,1.85f};
    float nextSailAt;
    RunnerTrigger lastSail;
    public int ShipsSailed { get; private set; }

    int TrafficLane(float z)
    {
        int stretch=Mathf.FloorToInt(z/TrafficStretch);
        if(z<TrafficFrom||stretch%TrafficRestEvery==TrafficRestEvery-1) return -1;
        return stretch%2==0?0:2;
    }

    void SpawnTraffic(float z)
    {
        int lane=TrafficLane(z);
        if(lane<0||z<nextSailAt||!pirateShipPrefab||Random.value>=ShipChance(BiomeAt(z))) return;
        nextSailAt=z+Random.Range(SailGapMin,SailGapMax);
        float v=Mathf.Max(1f,RunSpeed), stretchStart=Mathf.Floor(z/TrafficStretch)*TrafficStretch;
        var skiff=scenery!=null?scenery.Model(SkiffModel):null;
        bool small=skiff&&Random.value<SkiffChance;
        float sail=shipSailSpeed*(small?SkiffSail:SailTiers[Random.Range(0,SailTiers.Length)]);
        // Must not catch the ship ahead before that one has passed the player...
        if(lastSail)
        {
            float ahead=lastSail.transform.localPosition.z, closing=sail-lastSail.SailSpeed;
            if(closing>0f&&(z-ahead)/closing<(ahead-distanceTravelled)/(v+lastSail.SailSpeed)) sail=lastSail.SailSpeed;
        }
        // ...nor sail out of its stretch into a lane that rows were allowed to use, before it meets the player.
        float room=z-Mathf.Max(stretchStart,distanceTravelled)-shipLength, span=Mathf.Max(1f,z-distanceTravelled);
        sail=Mathf.Min(sail,room*v/Mathf.Max(1f,span-room));
        if(sail<shipSailSpeed*SailTiers[0]*.5f) return;
        lastSail=(small?SpawnSkiff(skiff,lane,z,sail):SpawnShip(lane,z,sail)).GetComponent<RunnerTrigger>();
        ClearSailingPath(lane,z,sail);
        ShipsSailed++;
    }

    // A small fast skiff: it cannot be jumped or broken, and running into its bow throws the rider off.
    // Only a side-swipe while changing lanes is a stumble, as with any hazard.
    const string SkiffModel="37-pirate-skiff";
    const float SkiffChance=.45f, SkiffSail=2.6f, SkiffScale=2.2f, SkiffYaw=90f, SkiffDraft=.6f, SkiffTriggerHeight=6f;
    GameObject SpawnSkiff(GameObject prefab,int laneIndex,float z,float sail)
    {
        var boat=SpawnAsset(prefab,laneIndex,z,TriggerKind.Ship);
        boat.name="Pirate skiff | sailing head-on";
        boat.transform.localScale=Vector3.one*SkiffScale;
        var trigger=boat.GetComponent<RunnerTrigger>();
        trigger.Yaw=SkiffYaw; trigger.SailSpeed=sail; trigger.Draft=SkiffDraft;
        // tall enough that no jump clears it, and as wide and long as the hull so nothing seems to pass through it
        var box=boat.GetComponent<BoxCollider>();
        if(box){ var size=box.size; size.x/=HazardTriggerShrink; size.z/=HazardTriggerShrink; size.y=SkiffTriggerHeight; box.size=size; var centre=box.center; centre.y=SkiffTriggerHeight*.5f; box.center=centre; }
        boat.transform.localRotation=Quaternion.Euler(0,SkiffYaw,0);
        return boat;
    }

    const float CoinSpacing=3.6f, CoinClearance=1.8f, CoinDensity=.7f, CoinTrailChance=.7f;
#if JETSKI_BENCHMARK
    public int CoinsPlaced { get; private set; }
    public string RiderReport()
    {
        if(!rider) return "no rider";
        var rs=rider.GetComponentsInChildren<Renderer>(true);
        int on=0; foreach(var r in rs) if(r.enabled&&r.gameObject.activeInHierarchy) on++;
        var m=rs.Length>0?rs[0].sharedMaterial:null;
        return $"{rider.name} active {rider.gameObject.activeInHierarchy}, renderers on {on}/{rs.Length}, shader {(m?m.shader.name:"none")}, state {state}, heroLanded {heroLanded}, intro {(introRoot?"present":"gone")}, local pos {rider.transform.localPosition}, scale {rider.transform.lossyScale}";
    }
#endif

    // A coin already sitting at this spot in the lane, at water height (coins arcing over a jump are left alone).
    bool CoinNear(int lane,float z)
    {
        float x=(lane-1)*laneWidth;
        foreach(var go in spawned)
        {
            if(!go||!go.TryGetComponent<RunnerTrigger>(out var t)||t.Kind!=TriggerKind.Coin) continue;
            var p=go.transform.localPosition;
            if(Mathf.Abs(p.x-x)<laneWidth*.5f&&Mathf.Abs(p.z-z)<CoinClearance&&p.y<1.2f) return true;
        }
        return false;
    }

    // A ship sails on until it meets the player, possibly out of its stretch: clear the loose pickups on that way.
    void ClearSailingPath(int lane,float shipZ,float sail)
    {
        float v=Mathf.Max(1f,RunSpeed), meet=shipZ-sail*Mathf.Max(0f,shipZ-distanceTravelled)/(v+sail);
        float x=(lane-1)*laneWidth;
        for(int i=spawned.Count-1;i>=0;i--)
        {
            var go=spawned[i];
            if(!go||!go.TryGetComponent<RunnerTrigger>(out var t)||!Loose(t.Kind)) continue;
            var p=go.transform.localPosition;
            if(Mathf.Abs(p.x-x)>=laneWidth*.5f||p.z<meet-shipLength||p.z>shipZ+shipLength) continue;
            Destroy(go); spawned.RemoveAt(i);
        }
    }

    // Removes what a row placed in the traffic lane, coins included: a ship sailing through them looks broken.
    void ClearTrafficLane(float z,int firstSpawned)
    {
        int lane=TrafficLane(z);
        if(lane<0) return;
        float x=(lane-1)*laneWidth;
        for(int i=spawned.Count-1;i>=firstSpawned;i--)
        {
            var go=spawned[i];
            if(!go||!go.TryGetComponent<RunnerTrigger>(out var t)) continue;
            if(Mathf.Abs(go.transform.localPosition.x-x)>=laneWidth*.5f) continue;
            Destroy(go); spawned.RemoveAt(i);
        }
    }

    void CreateShipRow(int freeLane,float z)
    {
        for(int laneIndex=0;laneIndex<3;laneIndex++)
        {
            if(laneIndex==freeLane) continue;
            if(Random.value<.35f) continue;
            int convoy=Random.value<.4f?2:1;
            for(int i=0;i<convoy;i++) SpawnShip(laneIndex,z+i*shipLength,0f);
        }
        CreateCoinRow(freeLane,z-2f,4);
    }

    // True when nothing but coins (obstacle, pickup, ramp or ship) sits in the lane between the player and 'untilZ'.
    bool LaneClear(int laneIndex,float untilZ)
    {
        float x=(laneIndex-1)*laneWidth;
        foreach(var go in spawned)
            if(go && go.TryGetComponent<RunnerTrigger>(out var t) && t.Kind!=TriggerKind.Coin && Mathf.Abs(go.transform.localPosition.x-x)<laneWidth*.5f
               && go.transform.position.z>-2f && go.transform.localPosition.z<untilZ)
                return false;
        return true;
    }

    GameObject SpawnShip(int laneIndex,float z,float sail)
    {
        bool sailing=sail>0f;
        var ship=SpawnAsset(pirateShipPrefab,laneIndex,z,TriggerKind.Ship);
        ship.name=sailing?"Pirate ship | sailing head-on":"Pirate ship | at anchor";
        // The prefab's bow points +Z; every ship turns its bow to the player (anchored ones used to be
        // flipped at random, which read as ships sitting backwards).
        var trigger=ship.GetComponent<RunnerTrigger>();
        trigger.Yaw=180f+(sailing?0f:Random.Range(-8f,8f));
        ship.transform.localRotation=Quaternion.Euler(0,trigger.Yaw,0);
        trigger.SailSpeed=sail;
        return ship;
    }

    // Returns the last coin it placed, or null when every spot was skipped.
    GameObject CreateCoinRow(int laneIndex,float z,int count)
    {
        GameObject last=null;
        if(count>1) count=Mathf.Max(1,Mathf.RoundToInt(count*CoinDensity));   // single coins mark a jump arc and stay
        for(int i=0;i<count;i++)
        {
            if(TrafficLane(z+i*CoinSpacing)==laneIndex) continue;   // a trail may run on into the next stretch, where this lane is the ships'
            if(CoinNear(laneIndex,z+i*CoinSpacing)) continue;       // another row already put a coin here
            var coin=NewCoin(movingWorld);
            coin.transform.localPosition=new Vector3((laneIndex-1)*laneWidth,.60f,z+i*CoinSpacing);
            coin.AddComponent<SphereCollider>().isTrigger=true;
            coin.AddComponent<RunnerTrigger>().Init(this,TriggerKind.Coin);
            spawned.Add(coin); last=coin;
#if JETSKI_BENCHMARK
            CoinsPlaced++;
#endif
        }
        return last;
    }
    void CreateZigzagRow(int start,float z)
    { for(int i=0;i<5;i++) CreateCoinRow((start+i)%3,z+i*1.8f,1); }

    // Ships fill their lane without touching a neighbour; other hazards are sized to read as a real block in theirs.
    const float ShipLaneFill=.9f, ObstacleLaneFill=.72f, MaxObstacleGrowth=2.2f;
    readonly Dictionary<GameObject,float> laneFit=new();
    void FitToLane(GameObject prefab,GameObject go)
    {
        if(!laneFit.TryGetValue(prefab,out float fit))
        {
            var renderers=go.GetComponentsInChildren<Renderer>();
            fit=1f;
            if(renderers.Length>0)
            {
                var b=renderers[0].bounds;
                foreach(var r in renderers) b.Encapsulate(r.bounds);
                bool ship=prefab==pirateShipPrefab;
                fit=laneWidth*(ship?ShipLaneFill:ObstacleLaneFill)/Mathf.Max(.01f,b.size.x);
                fit=Mathf.Min(fit,ship?1f:MaxObstacleGrowth);
                if(ship) shipLength=b.size.z*fit;
            }
            laneFit[prefab]=fit;
        }
        go.transform.localScale*=fit;
    }

    const float UnjumpableHeight=12f, HazardTriggerShrink=.75f;

    GameObject SpawnAsset(GameObject prefab,int laneIndex,float z,TriggerKind kind)
    {
        var go=Instantiate(prefab,movingWorld);
        go.transform.localPosition=new Vector3((laneIndex-1)*laneWidth,WaterY,z);
        go.transform.localRotation=Quaternion.identity;
        if(kind>=TriggerKind.Obstacle) FitToLane(prefab,go);
        AddBoundsTrigger(go,kind>=TriggerKind.Obstacle ? HazardTriggerShrink : 1f);
        var trigger=go.AddComponent<RunnerTrigger>(); trigger.Init(this,kind);
        // ships and barrels cannot be jumped: their trigger reaches above any jump
        if(kind==TriggerKind.Ship || (kind==TriggerKind.Obstacle && NameHas(prefab,"barrel")))
        {
            trigger.Unjumpable=true;
            var box=go.GetComponent<BoxCollider>();
            if(box)
            {
                float y=go.transform.lossyScale.y;
                var size=box.size; size.y=UnjumpableHeight/y; box.size=size;
                var centre=box.center; centre.y=UnjumpableHeight*.5f/y; box.center=centre;
            }
        }
        spawned.Add(go);
        return go;
    }

    // Box trigger fitted to the visible mesh, shrunk a little for obstacles so near-misses feel fair.
    static void AddBoundsTrigger(GameObject go,float shrink)
    {
        var renderers=go.GetComponentsInChildren<Renderer>();
        if(renderers.Length==0){ go.AddComponent<SphereCollider>().isTrigger=true; return; }
        var bounds=renderers[0].bounds;
        foreach(var r in renderers) bounds.Encapsulate(r.bounds);
        var box=go.AddComponent<BoxCollider>(); box.isTrigger=true;
        box.center=go.transform.InverseTransformPoint(bounds.center);
        var scale=go.transform.lossyScale;
        box.size=new Vector3(bounds.size.x/scale.x*shrink,bounds.size.y/scale.y,bounds.size.z/scale.z*shrink);
    }

    static bool NameHas(GameObject prefab,string part)=>prefab.name.IndexOf(part,System.StringComparison.OrdinalIgnoreCase)>=0;

    void CreateObstacleRow(int freeLane,float z)
    {
        for(int laneIndex=0;laneIndex<3;laneIndex++)
        {
            if(laneIndex==freeLane || Random.value<.12f) continue;
            var prefab=obstaclePrefabs[Random.Range(0,obstaclePrefabs.Length)];
            var hazard=SpawnAsset(prefab,laneIndex,z+Random.Range(-1.5f,1.5f),TriggerKind.Obstacle);
            hazard.transform.localRotation=Quaternion.Euler(0,Random.Range(-20f,20f),0);
            var kind=hazard.GetComponent<RunnerTrigger>();
            kind.Light=NameHas(prefab,"barrel")||NameHas(prefab,"log");
            kind.Explosive=NameHas(prefab,"mine");
            kind.Rocky=NameHas(prefab,"rock");
        }
        CreateCoinRow(freeLane,z-3f,3);
    }

    void CreateRampRow(int laneIndex,float z)
    {
        SpawnAsset(rampPrefab,laneIndex,z,TriggerKind.Ramp);
        // Coins follow the jump arc so a ramp is always worth taking.
        float flight=CurrentSpeed*jumpDuration;
        for(int i=1;i<=4;i++)
        {
            float t=i/5f;
            var made=CreateCoinRow(laneIndex,z+1.5f+t*flight,1);
            if(!made) continue;   // skipped spot: never lift whatever was spawned last
            var coin=made.transform;
            coin.localPosition=new Vector3(coin.localPosition.x,.6f+4f*jumpHeight*t*(1f-t),z+1.5f+t*flight);
        }
        int other=(laneIndex+Random.Range(1,3))%3;
        SpawnAsset(obstaclePrefabs[Random.Range(0,obstaclePrefabs.Length)],other,z+flight*.5f,TriggerKind.Obstacle);
    }

    void CreateFuelPickup(int laneIndex,float z)=>CreatePowerUp(laneIndex,z,TriggerKind.Fuel);

    void CleanupPassed()
    {
        for(int i=spawned.Count-1;i>=0;i--)
        {
            var go=spawned[i];
            if(go==null){ spawned.RemoveAt(i); continue; }
            if(go.transform.position.z<-30f){ if(scenery==null||!scenery.Recycle(go)) Destroy(go); spawned.RemoveAt(i); }
        }
    }

    GameObject CreatePrimitive(string name,PrimitiveType type,Transform parent,Vector3 position,Vector3 scale,Material material)
    {
        var go=GameObject.CreatePrimitive(type); go.name=name; go.transform.SetParent(parent,false);
        go.transform.localPosition=position; go.transform.localScale=scale;
        go.GetComponent<Renderer>().sharedMaterial=material;
        var collider=go.GetComponent<Collider>(); if(collider!=null && name!="Gold pickup") Destroy(collider);
        return go;
    }
    GameObject Piece(string name,PrimitiveType type,Transform parent,Vector3 pos,Vector3 scale,Material mat)
    { return CreatePrimitive(name,type,parent,pos,scale,mat); }

    void RecycleWater()
    {
        foreach(var t in recycledWater) if(t!=null && t.position.z < -16f) t.position += Vector3.forward*160f;
    }
    public void Collect(GameObject pickup) { AddCoin(); Destroy(pickup); }

    void Crash()
    {
        crashed=true; crashTime=Time.time; duckLeft=0;
        crashSide=Random.value<.5f?-1f:1f;
        FinishRun();
        if(caught && chaser)
        {
            BeginCutOff();
            if(player.position.y>RideHeight+.1f) ThrowRider();   // hit in mid-air: the rider flies off now, not when the rival arrives
            return;
        }   // the rival cuts across first; the impact comes when it arrives
        CrashImpact();
    }

    // A crash in mid-air: the jetski falls back to the water instead of hanging where it was hit.
    const float CrashGravity=19f, RideHeight=.15f;
    float crashFallSpeed;
    bool riderThrown;
    void DropCrashedJetski()
    {
        var p=player.position;
        if(p.y<=RideHeight) return;
        crashFallSpeed+=CrashGravity*Time.deltaTime;
        p.y=Mathf.Max(RideHeight,p.y-crashFallSpeed*Time.deltaTime);
        player.position=p;
        if(p.y<=RideHeight) { LandingSplash(crashFallSpeed); crashFallSpeed=0f; }
    }

    void CrashImpact()
    {
        Vibrate();
        ImpactSplash(player.position+Vector3.forward*1.2f,1.6f,0f); cameraKick=.5f;
        ThrowRider();
        audioFx?.Crash();
    }

    void ThrowRider()
    {
        if(riderThrown) return;
        riderThrown=true;
        if(rider)
        {
            rider.Fall();
            var throwVelocity=new Vector3(Random.Range(-1.6f,1.6f),8.2f,6.2f);
            if(!caught && chaser) BeginRideToRider(rider.ThrowLanding(throwVelocity,WaterY,out float flight),flight);
            rider.Throw(throwVelocity,WaterY,at=>{ if(this) ImpactSplash(at,1.3f); });
        }
    }

    void OnTrigger(RunnerTrigger trigger)
    {
        if(crashed) return;
        switch(trigger.Kind)
        {
            case TriggerKind.Coin: Collect(trigger.gameObject); break;
            case TriggerKind.Fuel:
                boostLeft=BoostTime; audioFx?.PowerUp(); RunnerMissions.Add(RunnerMissions.Goal.PowerUps,1);
                EmitDrops(trigger.transform.position,14,Vector3.zero,3f,1f,4f,.3f,.6f,CurrentSpeed);
                Destroy(trigger.gameObject);
                break;
            case TriggerKind.Key: case TriggerKind.Chest: CollectTreasure(trigger); break;
            case TriggerKind.Magnet: case TriggerKind.Shield: case TriggerKind.DoubleCoins: Pickup(trigger); break;
            case TriggerKind.Ramp: if(jumpTime<0){ duckLeft=0; StartJump(jumpDuration,jumpHeight); jumpSpin=true; } break;
            case TriggerKind.Obstacle:
                if(JumpOffset>.7f && !trigger.Unjumpable) return;           // cleared it in the air
                if(trigger.Explosive){ Explode(Vector3.Lerp(player.position,trigger.transform.position,.5f)); Destroy(trigger.gameObject); }
                if(trigger.Rocky)
                {
                    BreakApart(trigger.transform.position,true);
                    Destroy(trigger.gameObject);
                }
                if(boostLeft>0){ ImpactSplash(trigger.transform.position,1f); trigger.Knock(player.position.x); if(rider) rider.Hit(); RunnerMissions.Add(RunnerMissions.Goal.Smashes,1); return; } // boost smashes through
                if(AbsorbHit(trigger) || TryStumble(trigger)) return;
                Crash();
                break;
            case TriggerKind.Overhead:                 // hanging sail / icicles: only ducking gets under
                if(Ducking) return;
                if(boostLeft>0){ ImpactSplash(trigger.transform.position,1f); trigger.Knock(player.position.x); return; }
                if(AbsorbHit(trigger) || TryStumble(trigger)) return;
                Crash();
                break;
            case TriggerKind.Strike:                   // lightning: nothing saves you but the shield
                if(AbsorbHit(trigger)) return;
                Crash();
                break;
            case TriggerKind.Ship:                     // too big to jump or smash: change lanes
                if(AbsorbHit(trigger)) return;
                if(JumpOffset<=.7f && TryStumble(trigger)) return;   // flying into a hull is never a graze
                Crash();
                break;
        }
    }

    // order matters: everything from Ramp on is a hazard (revive clears them), from Obstacle on shrinks its trigger
    enum TriggerKind { Coin, Fuel, Magnet, Shield, DoubleCoins, Key, Chest, Ramp, Obstacle, Overhead, Strike, Ship }

    sealed partial class RunnerTrigger:MonoBehaviour
    {
        JetskiRunnerGame game;
        public TriggerKind Kind { get; private set; }
        public void Init(JetskiRunnerGame owner,TriggerKind kind){ game=owner; Kind=kind; }
        public bool Unjumpable { get; set; }
        public float SailSpeed { get; set; }
        public float Draft { get; set; }    // how deep a hull with a rounded keel sits in the water
        // Stored heading: reading it back from localEulerAngles after adding roll/pitch can flip it.
        public float Yaw { get; set; }
        Vector3 knockVelocity, knockSpin;
        float knockedFor=-1f;

        // Boost smash: tumble up and away instead of blinking out of existence.
        public void Knock(float playerX)
        {
            if(knockedFor>=0) return;
            if(Light)
            {
                game.BreakApart(transform.position);
                foreach(var c in GetComponents<Collider>()) c.enabled=false;
                Destroy(gameObject);
                knockedFor=0f;
                return;
            }
            knockedFor=0f;
            foreach(var c in GetComponents<Collider>()) c.enabled=false;
            float side=transform.position.x>=playerX?1f:-1f;
            knockVelocity=new Vector3(side*Random.Range(5f,8f),Random.Range(7f,10f),Random.Range(6f,12f));
            knockSpin=new Vector3(Random.Range(-540f,540f),Random.Range(-360f,360f),Random.Range(-540f,540f));
        }

        void Update()
        {
            if(knockedFor>=0)
            {
                knockedFor+=Time.deltaTime;
                knockVelocity+=Physics.gravity*Time.deltaTime;
                transform.position+=knockVelocity*Time.deltaTime;
                transform.Rotate(knockSpin*Time.deltaTime,Space.World);
                if(knockedFor>1.6f) Destroy(gameObject);
                return;
            }
            UpdateHazard();
            if(Kind==TriggerKind.Coin) transform.Rotate(0,32f*Time.deltaTime,0,Space.World);
            else if(Kind>=TriggerKind.Fuel && Kind<=TriggerKind.Chest)
            {
                // flat ones sway to keep their face to the player; the others spin
                if(Kind==TriggerKind.Fuel||Kind==TriggerKind.DoubleCoins||Kind==TriggerKind.Shield) transform.localRotation=Quaternion.Euler(0,Mathf.Sin(Time.time*2.4f)*34f,Mathf.Sin(Time.time*1.7f)*6f);
                else transform.Rotate(0,90f*Time.deltaTime,0,Space.World);
                var p=transform.localPosition; p.y=WaterY+PickupHover+Mathf.Sin(Time.time*3f)*.15f; transform.localPosition=p;
            }
            else if(Kind==TriggerKind.Ship && !game.crashed)
            {
                var p=transform.localPosition;
                p.z-=SailSpeed*Time.deltaTime;
                p.y=WaterY-Draft+Mathf.Sin(Time.time*1.3f+p.z)*.12f;
                transform.localPosition=p;
                transform.localRotation=Quaternion.Euler(Mathf.Sin(Time.time*1.1f+p.z)*1.5f,Yaw,Mathf.Sin(Time.time*.9f+p.x)*2.5f);
            }
        }
        void OnTriggerEnter(Collider other)
        { if(knockedFor<0 && (other.transform==game.player||other.transform.IsChildOf(game.player))) game.OnTrigger(this); }
    }
}
