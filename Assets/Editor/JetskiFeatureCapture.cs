#if UNITY_EDITOR
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Screenshots (UI included) of the menu, shop, HUD, new obstacles, chaser, duck pose and game over.
//   Unity -batchmode -projectPath . -executeMethod JetskiFeatureCapture.Run -showMenu [-captureDir <dir>]
[InitializeOnLoad]
public static class JetskiFeatureCapture
{
    const string Key = "JetskiFeatureCapture.";
    const float BootSeconds = 2f;     // the loading screen comes first
    static readonly (float t, string action)[] Steps =
    {
        (-1.0f, "shot:loading"), (.8f, "shop"), (1.2f, "shot:shop"), (1.21f, "settings"), (1.5f, "shot:settings"), (1.51f, "menu"), (1.9f, "shot:menu"), (1.95f, "play"),
        (3.2f, "boost"), (3.28f, "shot:boost"),
        (3.3f, "spawn:CreateLogRow"), (4.15f, "shot:log"),
        (4.4f, "spawn:CreateBannerRow"), (5.25f, "shot:banner"),
        (5.4f, "pickups"), (5.55f, "shot:powerup"), (5.9f, "shot:powerup_far"),
        (6.3f, "spawn:CreateLavaRock"), (7.25f, "shot:lava"),
        (7.4f, "spawn:CreateLightning"), (8.32f, "shot:lightning_warn"), (9.0f, "shot:lightning"),
        (9.3f, "spawn:CreateIceFloe"), (10.2f, "shot:icefloe"),
        (10.25f, "ships"), (11.0f, "shot:ships_side_by_side"), (11.02f, "skiff"), (11.18f, "shot:skiff"), (11.19f, "fx_rock"), (11.34f, "shot:rock_break"), (11.35f, "fx_break"), (11.48f, "shot:break"), (11.49f, "fx_explode"), (11.59f, "shot:explode"),
        (11.6f, "chase"), (12.7f, "shot:chaser"), (12.75f, "side:chaser_side"),
        (12.9f, "duck"), (13.3f, "side:duck"),
        (13.32f, "ramp_jump"), (13.56f, "shot:ramp_jump"), (13.6f, "crash"), (13.95f, "shot:crash_fly"), (15.4f, "shot:gameover"), (15.5f, "curtain_restart"), (17.5f, "curtain_check"),
    };

    // -intro: the opening sequence only, frame by frame.
    static readonly (float t, string action)[] IntroSteps =
    {
        (.3f, "missions"), (.9f, "shot:ui_missions"), (.95f, "chests"), (1.5f, "shot:ui_chests"), (1.55f, "menu"), (2.1f, "shot:intro_00_menu"), (2.2f, "play"),
        (2.5f, "shot:intro_03"), (2.9f, "shot:intro_07"), (3.3f, "shot:intro_11"), (3.7f, "shot:intro_15"),
        (4.1f, "shot:intro_19"), (4.35f, "shot:intro_21"), (4.5f, "shot:intro_23"), (4.65f, "shot:intro_24"), (4.8f, "shot:intro_26"), (5.1f, "shot:intro_29"),
        (5.4f, "shot:intro_32"), (5.8f, "shot:intro_36"), (6.3f, "shot:intro_41"), (7.1f, "shot:intro_49"),
    };

    // -ui: every screen of the front end, then a run, the pause panel and the game-over panel.
    static readonly (float t, string action)[] UiSteps =
    {
        (3.3f, "shot:ui_menu"), (3.35f, "market:0"), (4.00f, "shot:ui_market_upgrades"), (4.05f, "market:1"), (4.70f, "shot:ui_market_jetski"),
        (4.75f, "market:2"), (5.40f, "shot:ui_market_pirate"), (5.45f, "settings"), (5.90f, "shot:ui_settings"), (5.95f, "missions"), (6.40f, "shot:ui_missions"),
        (6.45f, "chests"), (6.90f, "shot:ui_chests"), (6.95f, "menu"), (7.40f, "play"), (10.40f, "shot:ui_hud"), (10.45f, "pause"), (10.90f, "shot:ui_pause"),
        (10.95f, "pause"), (11.20f, "crash"), (13.30f, "shot:ui_over"),
    };

    static JetskiFeatureCapture() { if (SessionState.GetBool(Key + "on", false)) EditorApplication.update += Tick; }

    public static void Run()
    {
        string dir = "Logs/FeatureCapture";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-captureDir") dir = args[i + 1];
        SessionState.SetBool(Key + "intro", System.Array.IndexOf(args, "-intro") >= 0);
        SessionState.SetBool(Key + "ui", System.Array.IndexOf(args, "-ui") >= 0);
        Directory.CreateDirectory(dir);
        SessionState.SetString(Key + "dir", Path.GetFullPath(dir));
        SessionState.SetBool(Key + "on", true); SessionState.SetInt(Key + "step", 0); SessionState.SetFloat(Key + "start", -1);
        EditorSceneManager.OpenScene("Assets/Scenes/OceanRun.unity");
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    static RenderTexture rt;
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        var game = Object.FindFirstObjectByType<JetskiRunnerGame>();
        var ui = Object.FindFirstObjectByType<RunnerUI>();
        if (!game || !ui) return;
        var cam = Camera.main;
        if (!rt)
        {
            rt = new RenderTexture(540, 960, 24);
            cam.targetTexture = rt;                     // the canvas lays out against the camera's target size
            var canvas = ui.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f;
        }
        float start = SessionState.GetFloat(Key + "start", -1);
        if (start < 0) { SessionState.SetFloat(Key + "start", Time.unscaledTime); return; }
        float t = Time.unscaledTime - start - BootSeconds;   // keeps going while the game is paused
        int step = SessionState.GetInt(Key + "step", 0);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        bool uiMode = SessionState.GetBool(Key + "ui", false);
        var Steps = uiMode ? UiSteps : SessionState.GetBool(Key + "intro", false) ? IntroSteps : JetskiFeatureCapture.Steps;
        var gt = typeof(JetskiRunnerGame);
        while (step < Steps.Length && t >= Steps[step].t)
        {
            var a = Steps[step].action;
            if (a == "pickups") game.DebugSpawnPickups(game.DistanceTravelled + 7f);
            else if (a.StartsWith("market:"))
            {
                typeof(RunnerUI).GetMethod("OpenMarket", flags).Invoke(ui, null);
                typeof(RunnerUI).GetMethod("SetMarketPage", flags).Invoke(ui, new object[] { int.Parse(a.Substring(7)) });
            }
            else if (a == "pause") game.TogglePause();
            else if (a == "shop" || a == "menu" || a == "settings" || a == "missions" || a == "chests")
            {
                var panel = (GameObject)typeof(RunnerUI).GetField(a, flags).GetValue(ui);
                typeof(RunnerUI).GetMethod("Show", flags).Invoke(ui, new object[] { panel });
            }
            else if (a == "play") { RunnerSave.Bank = uiMode ? 12450 : 640; game.BeginRun(!SessionState.GetBool(Key + "intro", false)); JetskiRunnerGame.TestInvulnerable = true; }   // in-memory bank: enough to offer a continue
            else if (a.StartsWith("spawn:"))
            {
                var m = gt.GetMethod(a.Substring(6), flags);
                float z = game.DistanceTravelled + game.Speed * .85f + 6f;
                // clear anything already in front so the new piece is easy to see
                foreach (var go in (System.Collections.Generic.List<GameObject>)gt.GetField("spawned", flags).GetValue(game))
                    if (go && go.transform.position.z > 1f && go.transform.position.z < 60f) go.SetActive(false);
                var ps = m.GetParameters();
                object[] callArgs = ps.Length == 3 ? new object[] { 0, z, a.Contains("Log") } : new object[] { 1, z };
                m.Invoke(game, callArgs);
            }
            else if (a == "ships")
            {
                foreach (var go in (System.Collections.Generic.List<GameObject>)gt.GetField("spawned", flags).GetValue(game))
                    if (go && go.transform.position.z > 1f && go.transform.position.z < 60f) go.SetActive(false);
                float z = game.DistanceTravelled + game.Speed * .85f + 14f;
                for (int lane = 0; lane < 3; lane++) gt.GetMethod("SpawnShip", flags).Invoke(game, new object[] { lane, z, 0f });
            }
            else if (a == "curtain_restart")
                typeof(RunnerUI).GetMethod("AfterCurtain", flags).Invoke(ui, new object[] { (System.Action)(() => game.Restart(true)) });
            else if (a == "curtain_check")
            {
                var curtain = (UnityEngine.UI.Image)typeof(RunnerUI).GetField("curtain", flags).GetValue(ui);
                Debug.Log($"CURTAIN CHECK alpha={curtain.color.a:F2} state={game.State} loading={((GameObject)typeof(RunnerUI).GetField("loading", flags).GetValue(ui)).activeSelf}");
            }
            else if (a == "fx_rock")
            {
                foreach (var go in (System.Collections.Generic.List<GameObject>)gt.GetField("spawned", flags).GetValue(game))
                    if (go && go.transform.position.z > 1f && go.transform.position.z < 60f) go.SetActive(false);
                gt.GetMethod("BreakApart", flags).Invoke(game, new object[] { GameObject.Find("Player Jetski").transform.position + Vector3.forward * 5f, true });
            }
            else if (a == "fx_break" || a == "fx_explode")
            {
                var at = GameObject.Find("Player Jetski").transform.position + Vector3.forward * 5f;
                if (a == "fx_explode") gt.GetMethod("Explode", flags).Invoke(game, new object[] { at });
                else gt.GetMethod("BreakApart", flags).Invoke(game, new object[] { at, false });
            }
            else if (a == "ramp_jump")
            {
                gt.GetMethod("StartJump", flags).Invoke(game, new object[] { 1.1f, 2.2f });
                gt.GetField("jumpSpin", flags).SetValue(game, true);
            }
            else if (a == "boost") gt.GetField("boostLeft", flags).SetValue(game, 2f);
            else if (a == "skiff")
            {
                foreach (var go in (System.Collections.Generic.List<GameObject>)gt.GetField("spawned", flags).GetValue(game))
                    if (go && go.transform.position.z > 1f && go.transform.position.z < 60f) go.SetActive(false);
                float z = game.DistanceTravelled + 9f;
                var prefab = ((TropicalScenery)gt.GetField("scenery", flags).GetValue(game)).Model("37-pirate-skiff");
                for (int lane = 0; lane < 3; lane++) gt.GetMethod("SpawnSkiff", flags).Invoke(game, new object[] { prefab, lane, z, 0f });
            }
            else if (a == "chase") gt.GetField("chaseLeft", flags).SetValue(game, 9f);
            else if (a == "duck") gt.GetMethod("Duck", flags).Invoke(game, null);
            else if (a == "crash") { JetskiRunnerGame.TestInvulnerable = false; gt.GetMethod("Crash", flags).Invoke(game, null); }
            else if (a.StartsWith("shot:")) Capture(cam, a.Substring(5));
            else if (a.StartsWith("side:"))
            {
                var player = GameObject.Find("Player Jetski").transform;
                var side = new GameObject("side cam").AddComponent<Camera>(); side.CopyFrom(cam); side.fieldOfView = 30;
                side.transform.position = player.position + new Vector3(5.5f, .6f, .5f); side.transform.LookAt(player.position + Vector3.up * .5f);
                var srt = new RenderTexture(720, 720, 24); side.targetTexture = srt;
                Save(side, srt, a.Substring(5)); Object.DestroyImmediate(side.gameObject);
            }
            step++;
        }
        SessionState.SetInt(Key + "step", step);
        if (step >= Steps.Length)
        {
            SessionState.SetBool(Key + "on", false);
            EditorApplication.update -= Tick;
            JetskiRunnerGame.TestInvulnerable = false;
            EditorApplication.isPlaying = false;
            Debug.Log("FEATURE CAPTURE DONE");
            if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(0);
        }
    }

    static void Capture(Camera cam, string name) => Save(cam, rt, name);

    static void Save(Camera cam, RenderTexture target, string name)
    {
        Canvas.ForceUpdateCanvases();
        cam.Render();
        RenderTexture.active = target;
        var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(SessionState.GetString(Key + "dir", "Logs"), name + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }
}
#endif
