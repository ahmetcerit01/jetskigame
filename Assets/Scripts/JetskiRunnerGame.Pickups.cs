using System.Collections.Generic;
using UnityEngine;

// The things worth steering for: coins, the four power-ups, keys and treasure chests.
// Their models are built in code (MeshBuilder), each a single mesh on one shared vertex-coloured material.
public sealed partial class JetskiRunnerGame
{
    const float CoinRadius = .45f, PickupHover = 1.25f, PickupScale = 1.25f;
    const float KeyFirstMin = 450f, KeyFirstMax = 750f, KeyGapMin = 700f, KeyGapMax = 1100f;
    const float ChestFirstMin = 900f, ChestFirstMax = 1400f, ChestGapMin = 1500f, ChestGapMax = 2300f;
    const float ToastSeconds = 2.8f;
    const string ChestModel = "24-treasure-chest";

    Material pickupPaint;
    readonly Dictionary<TriggerKind, Mesh> pickupMeshes = new();
    float nextKeyAt, nextChestAt, toastTime;
    string toast;
    int runKeys, runChests, reportedMetres;

    public int RunKeys => runKeys;
    public int RunChests => runChests;

    static Color32 Rgb32(float r, float g, float b) => new Color(r, g, b, 1f);

    Material PickupPaint
    {
        get
        {
            if (pickupPaint) return pickupPaint;
            pickupPaint = Make("Pickup enamel", Color.white, .35f, .7f);
            pickupPaint.EnableKeyword("_VERTEXCOLOR");
            pickupPaint.EnableKeyword("_EMISSION");
            pickupPaint.SetColor("_EmissionColor", new Color(.3f, .3f, .3f));   // enough to read in the cave and the storm
            return pickupPaint;
        }
    }

    Mesh PickupMesh(TriggerKind kind)
    {
        if (pickupMeshes.TryGetValue(kind, out var mesh)) return mesh;
        mesh = kind switch
        {
            TriggerKind.Coin => CoinMesh(),
            TriggerKind.Fuel => BoltMesh(),
            TriggerKind.Magnet => MagnetMesh(),
            TriggerKind.Shield => ShieldMesh(),
            TriggerKind.DoubleCoins => BadgeMesh(),
            TriggerKind.Key => KeyMesh(),
            _ => ChestMesh(),
        };
        return pickupMeshes[kind] = mesh;
    }

    // ---------- models ----------

    // A thick coin with a raised rim and a star on both faces, standing up to face the lanes.
    static Mesh CoinMesh()
    {
        Color32 face = Rgb32(.98f, .62f, .06f), rim = Rgb32(1f, .84f, .3f), edge = Rgb32(.93f, .52f, .04f), star = Rgb32(1f, .95f, .6f);
        var b = new MeshBuilder { Transform = Matrix4x4.Rotate(Quaternion.Euler(90, 0, 0)) };
        float r = CoinRadius;
        b.Lathe(new[]
        {
            new Vector2(0, .04f), new Vector2(r * .68f, .04f), new Vector2(r * .78f, .07f), new Vector2(r * .93f, .07f), new Vector2(r, .035f),
            new Vector2(r, -.035f), new Vector2(r * .93f, -.07f), new Vector2(r * .78f, -.07f), new Vector2(r * .68f, -.04f), new Vector2(0, -.04f),
        }, 20, new[] { face, rim, rim, edge, edge, edge, rim, rim, face });
        b.Transform = Matrix4x4.identity;
        var points = MeshBuilder.Star(5, r * .56f, r * .25f);
        b.Extrude(points, -.075f, -.04f, star, rim);
        b.Extrude(points, .04f, .075f, star, rim);
        return b.Build("Coin");
    }

    // A horseshoe magnet: red with white poles.
    static Mesh MagnetMesh()
    {
        Color32 red = Rgb32(.93f, .1f, .08f), pole = Rgb32(.96f, .96f, .98f);
        const float half = .25f, top = .3f, split = .14f, drop = -.1f;
        var path = new List<Vector2> { new(-half, top), new(-half, split), new(-half, drop) };
        for (int i = 1; i < 8; i++)
        {
            float a = Mathf.PI + i * Mathf.PI / 8f;
            path.Add(new Vector2(Mathf.Cos(a) * half, drop + Mathf.Sin(a) * half));
        }
        path.Add(new Vector2(half, drop)); path.Add(new Vector2(half, split)); path.Add(new Vector2(half, top));
        var b = new MeshBuilder { Transform = Matrix4x4.Rotate(Quaternion.Euler(0, 0, 18)) };
        int last = path.Count - 2;
        b.Tube(path.ToArray(), false, .115f, 8, k => k == 0 || k == last ? pole : red);
        return b.Build("Magnet");
    }

    // A knight's shield: pale rim, blue field and a white cross on both sides.
    static Mesh ShieldMesh()
    {
        Color32 rim = Rgb32(.92f, .94f, .97f), field = Rgb32(.1f, .5f, .98f), cross = Rgb32(1f, 1f, 1f), dark = Rgb32(.05f, .3f, .7f);
        var outline = new Vector2[] { new(-.36f, .34f), new(-.36f, -.02f), new(-.21f, -.29f), new(0, -.44f), new(.21f, -.29f), new(.36f, -.02f), new(.36f, .34f), new(0, .42f) };
        const float arm = .065f, reach = .2f;
        var plus = new Vector2[]
        {
            new(-arm, reach), new(-arm, arm), new(-reach, arm), new(-reach, -arm), new(-arm, -arm), new(-arm, -reach),
            new(arm, -reach), new(arm, -arm), new(reach, -arm), new(reach, arm), new(arm, arm), new(arm, reach),
        };
        var b = new MeshBuilder();
        b.Extrude(outline, -.05f, .05f, rim, rim);
        b.Extrude(MeshBuilder.Scaled(outline, .8f), -.085f, .085f, field, dark);
        b.Extrude(plus, -.115f, .115f, cross, rim);
        return b.Build("Shield");
    }

    // The score doubler: a gold starburst medal with a purple centre; the "x2" is a label in front of it.
    static Mesh BadgeMesh()
    {
        Color32 gold = Rgb32(1f, .66f, .06f), goldDark = Rgb32(.9f, .45f, .03f), centre = Rgb32(.5f, .16f, .82f), ring = Rgb32(1f, .9f, .45f);
        var b = new MeshBuilder();
        b.Extrude(MeshBuilder.Star(12, .5f, .4f), -.05f, .05f, gold, goldDark);
        b.Extrude(MeshBuilder.Ngon(20, .37f), -.075f, .075f, ring, goldDark);
        b.Extrude(MeshBuilder.Ngon(20, .31f), -.095f, .095f, centre, ring);
        return b.Build("x2 badge");
    }

    // The boost: a yellow lightning bolt on an orange one a size bigger, which reads as an outline.
    static Mesh BoltMesh()
    {
        Color32 yellow = Rgb32(1f, .92f, .18f), orange = Rgb32(1f, .42f, .04f), deep = Rgb32(.85f, .25f, .02f);
        var bolt = new Vector2[] { new(0, .5f), new(-.27f, -.03f), new(-.03f, -.03f), new(-.15f, -.5f), new(.27f, .07f), new(.04f, .07f), new(.25f, .5f) };
        var b = new MeshBuilder();
        b.Extrude(MeshBuilder.Scaled(bolt, 1.22f, new Vector2(-.01f, 0)), -.045f, .045f, orange, deep);
        b.Extrude(bolt, -.085f, .085f, yellow, orange);
        return b.Build("Boost bolt");
    }

    // A chunky golden key; its cyan glow is what sets it apart from the coins.
    static Mesh KeyMesh()
    {
        Color32 cyan = Rgb32(1f, .78f, .12f), pale = Rgb32(1f, .93f, .55f);
        var b = new MeshBuilder { Transform = Matrix4x4.Rotate(Quaternion.Euler(0, 0, -24)) };
        const float depth = .055f;
        var bow = MeshBuilder.Ngon(14, .16f);
        b.Tube(MeshBuilder.Scaled(bow, 1f, new Vector2(0, .27f)), true, .06f, 8, _ => cyan);
        b.Box(new Vector3(-.05f, -.45f, -depth), new Vector3(.05f, .13f, depth), pale);
        b.Box(new Vector3(.05f, -.43f, -depth), new Vector3(.2f, -.33f, depth), cyan);
        b.Box(new Vector3(.05f, -.26f, -depth), new Vector3(.15f, -.18f, depth), cyan);
        return b.Build("Key");
    }

    // Stand-in when the modelled chest is missing: a banded wooden box.
    static Mesh ChestMesh()
    {
        Color32 wood = Rgb32(.5f, .27f, .1f), lid = Rgb32(.38f, .19f, .07f), band = Rgb32(1f, .76f, .18f);
        var b = new MeshBuilder();
        b.Box(new Vector3(-.4f, -.3f, -.28f), new Vector3(.4f, .1f, .28f), wood);
        b.Box(new Vector3(-.42f, .1f, -.3f), new Vector3(.42f, .3f, .3f), lid);
        b.Box(new Vector3(-.08f, -.31f, -.31f), new Vector3(.08f, .31f, .31f), band);
        return b.Build("Chest");
    }

    // ---------- market icons: each power-up model photographed on its own ----------

    readonly Dictionary<RunnerSave.Upgrade, RenderTexture> upgradeIcons = new();
    const int UpgradeIconSize = 300;

    public Texture UpgradeIcon(RunnerSave.Upgrade u)
    {
        if (upgradeIcons.TryGetValue(u, out var icon)) return icon;
        var kind = u switch { RunnerSave.Upgrade.Magnet => TriggerKind.Magnet, RunnerSave.Upgrade.Shield => TriggerKind.Shield, RunnerSave.Upgrade.DoubleCoins => TriggerKind.DoubleCoins, _ => TriggerKind.Fuel };
        var studio = new GameObject("Icon studio").transform;
        studio.position = new Vector3(0, -500f, 0);
        var model = Model(studio, "Model", PickupMesh(kind));
        model.transform.localRotation = Quaternion.Euler(0, kind == TriggerKind.Magnet ? 25f : -18f, 0);
        if (kind == TriggerKind.DoubleCoins)
        {
            var label = new GameObject("x2"); label.transform.SetParent(studio, false);
            label.transform.localPosition = new Vector3(0, .02f, -.11f);
            label.transform.localRotation = model.transform.localRotation;
            var font = Resources.Load<Font>("Fonts/RunnerBold");
            var tm = label.AddComponent<TextMesh>();
            if (font) { tm.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            tm.text = "x2"; tm.fontSize = 64; tm.characterSize = .062f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = Color.white;
        }
        var cam = new GameObject("Icon camera").AddComponent<Camera>();
        cam.transform.SetParent(studio, false);
        cam.transform.localPosition = new Vector3(0, .25f, -2.6f);
        cam.transform.LookAt(studio.position);
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
        cam.fieldOfView = 26f; cam.nearClipPlane = .1f; cam.farClipPlane = 10f; cam.enabled = false;
        icon = new RenderTexture(UpgradeIconSize, UpgradeIconSize, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = icon;
        Shader.SetGlobalFloat("_CurveAmount", 0f);    // a straight photo: the curved world bends by distance from this camera too
        cam.Render();
        RunnerCurve.Apply();
        cam.targetTexture = null;
        DestroyImmediate(studio.gameObject);   // gone before the next icon is taken in the same frame
        return upgradeIcons[u] = icon;
    }

    // ---------- building pickups ----------

    GameObject Model(Transform parent, string name, Mesh mesh)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = PickupPaint;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // dozens of small casters cost more than they show
        return go;
    }

    GameObject NewCoin(Transform parent) => Model(parent, "Gold pickup", PickupMesh(TriggerKind.Coin));

    void CreatePowerUp(int laneIndex, float z) => CreatePowerUp(laneIndex, z, (TriggerKind)((int)TriggerKind.Magnet + Random.Range(0, 3)));

    GameObject CreatePowerUp(int laneIndex, float z, TriggerKind kind)
    {
        ExtraMaterials();
        var go = Root("Pickup | " + kind, laneIndex, z, kind);
        go.transform.localPosition += Vector3.up * PickupHover;
        var chest = kind == TriggerKind.Chest && scenery != null ? scenery.Model(ChestModel) : null;
        if (chest)
        {
            var model = Instantiate(chest, go.transform);
            var bounds = TropicalScenery.MeshBounds(chest);
            float fit = .95f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            model.transform.localScale *= fit;
            model.transform.localPosition = -bounds.center * fit;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        else Model(go.transform, "Model", PickupMesh(kind)).transform.localScale = Vector3.one * PickupScale;

        if (kind == TriggerKind.DoubleCoins)
        {
            var label = new GameObject("x2"); label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(0, .02f, -.11f) * PickupScale;
            var font = Resources.Load<Font>("Fonts/RunnerBold");
            var tm = label.AddComponent<TextMesh>();
            // the font comes first: text set before it makes Unity rasterise the built-in font in mid-run
            if (font) { tm.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = RunnerCurve.TextMaterial(font); }
            tm.text = "x2"; tm.fontSize = 64; tm.characterSize = .062f * PickupScale; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
        }
        if (bubbleMaterial)
        {
            Color glow = kind switch
            {
                TriggerKind.Magnet => new Color(1f, .3f, .3f), TriggerKind.Shield => new Color(.3f, .85f, 1f), TriggerKind.Fuel => new Color(1f, .6f, .15f),
                TriggerKind.Key => new Color(.3f, 1f, 1f), TriggerKind.Chest => new Color(1f, .85f, .3f), _ => new Color(.8f, .45f, 1f),
            };
            var bubble = Part(go, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 1.5f, PickupBubble(kind, glow));
            bubble.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var s = go.AddComponent<SphereCollider>(); s.isTrigger = true; s.radius = .8f;
        if (kind >= TriggerKind.Magnet && kind <= TriggerKind.DoubleCoins) CreateCoinRow((laneIndex + 1) % 3, z, 3);
        return go;
    }

    readonly Dictionary<TriggerKind, Material> pickupBubbles = new();
    Material PickupBubble(TriggerKind kind, Color glow)
    {
        if (pickupBubbles.TryGetValue(kind, out var m)) return m;
        m = new Material(bubbleMaterial) { name = "Pickup glow " + kind };
        m.SetColor("_TintColor", new Color(glow.r * .5f, glow.g * .5f, glow.b * .5f, .15f));
        return pickupBubbles[kind] = m;
    }

    // A key every so often and, more rarely, a chest: both wait in the open lane, half-way to the next row.
    void SpawnTreasure(int lane, float z, float gap)
    {
        if (nextKeyAt <= 0f) { nextKeyAt = Random.Range(KeyFirstMin, KeyFirstMax); nextChestAt = Random.Range(ChestFirstMin, ChestFirstMax); }
        if (z >= nextKeyAt) { CreatePowerUp(lane, z + gap * .5f, TriggerKind.Key); nextKeyAt = z + Random.Range(KeyGapMin, KeyGapMax); }
        else if (z >= nextChestAt) { CreatePowerUp(lane, z + gap * .5f, TriggerKind.Chest); nextChestAt = z + Random.Range(ChestGapMin, ChestGapMax); }
    }

#if UNITY_EDITOR
    // For the capture tool: one of every pickup, in two rows across the lanes.
    public void DebugSpawnPickups(float z)
    {
        foreach (var go in spawned) if (go && go.transform.position.z > 1f && go.transform.position.z < 60f) go.SetActive(false);
        var kinds = new[] { TriggerKind.Fuel, TriggerKind.Magnet, TriggerKind.Shield, TriggerKind.DoubleCoins, TriggerKind.Key, TriggerKind.Chest };
        for (int i = 0; i < kinds.Length; i++) CreatePowerUp(i % 3, z + i / 3 * 7f, kinds[i]);
        CreateCoinRow(1, z + 3f, 1);
    }
#endif

    // ---------- collecting ----------

    void CollectTreasure(RunnerTrigger t)
    {
        if (t.Kind == TriggerKind.Key)
        {
            RunnerSave.Keys++; runKeys++;
            RunnerMissions.Add(RunnerMissions.Goal.Keys, 1);
            Toast("ANAHTAR +1");
        }
        else
        {
            RunnerSave.Chests++; runChests++;
            Toast("SANDIK BULDUN!");
        }
        audioFx?.PowerUp();
        EmitDrops(t.transform.position, 18, Vector3.zero, 3.5f, 1f, 4.5f, .3f, .6f, CurrentSpeed);
        Destroy(t.gameObject);
    }

    // A short message in the banner under the score; it takes the place of the biome name while it shows.
    public void Toast(string message) { toast = message; toastTime = ToastSeconds; }

    void UpdateProgress()
    {
        toastTime = Mathf.Max(0f, toastTime - Time.deltaTime);
        int metres = Mathf.FloorToInt(distanceTravelled);
        if (metres > reportedMetres)
        {
            RunnerMissions.Add(RunnerMissions.Goal.Distance, metres - reportedMetres);
            reportedMetres = metres;
            RunnerMissions.Best(RunnerMissions.Goal.DistanceInRun, metres);
            RunnerMissions.Best(RunnerMissions.Goal.ScoreInRun, Score);
        }
        var done = RunnerMissions.TakeCompleted();
        if (done != null) { Toast("GÖREV TAMAM!"); audioFx?.Buy(); }
    }
}
