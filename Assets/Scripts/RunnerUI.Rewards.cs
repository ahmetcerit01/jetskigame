using UnityEngine;
using UnityEngine.UI;

// Menu screens for what keeps a player coming back: the three side missions and the treasure chests.
public sealed partial class RunnerUI
{
    const float ChestPopSeconds = .7f, ChestPopScale = .35f, ChestShake = 9f;
    static readonly Color Backdrop = new(0f, .05f, .1f, .84f), Green = new(.15f, .7f, .3f), Wood = new(.52f, .28f, .1f), WoodDark = new(.36f, .18f, .06f);

    GameObject missions, chests;
    bool showMissions, showChests;
    Text missionsButton, chestsButton, missionSet, missionReward, chestCounts, chestResult, chestOpenLabel, chestDailyLabel;
    Button missionClaim, chestOpen, chestDaily;
    RectTransform chestIcon;
    float chestPop;
    readonly (Text text, Text count, Image fill)[] missionRows = new (Text, Text, Image)[RunnerMissions.PerSet];

    void BuildRewards()
    {
        missionsButton = ThemeButton(menu, "GÖREVLER", new Vector2(28, -500), new Vector2(300, 104), Anchor.TopLeft, Look.Teal, 42, () => Show(missions));
        chestsButton = ThemeButton(menu, "SANDIK", new Vector2(28, -620), new Vector2(300, 104), Anchor.TopLeft, Look.Teal, 42, () => { chestResult.text = ""; Show(chests); });

        missions = Group("Missions");
        NavyBackdrop(missions, 1f);
        Sign(missions, "GÖREVLER", new Vector2(0, -170), new Vector2(560, 136), Anchor.Top, 76);
        missionSet = Heading(missions, "", 44, new Vector2(0, -300), new Vector2(900, 60), Anchor.Top, Gold, InkNavy, false);
        for (int i = 0; i < missionRows.Length; i++)
        {
            var row = ThemePanel(missions, new Vector2(0, -390 - i * 230), new Vector2(940, 206), Anchor.Top, cardSprite);
            var text = Heading(row, "", 42, new Vector2(0, 42), new Vector2(860, 60), Anchor.Center, Color.white, InkNavy, false);
            text.alignment = TextAnchor.MiddleLeft;
            var track = Box(row, new Vector2(-90, -44), new Vector2(680, 26), new Color(1, 1, 1, .16f));
            var fill = Box(track, Vector2.zero, new Vector2(680, 26), Gold).GetComponent<Image>();
            fill.sprite = solid; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            var count = Heading(row, "", 34, new Vector2(350, -44), new Vector2(160, 50), Anchor.Center, Color.white, InkNavy, false);
            count.alignment = TextAnchor.MiddleRight;
            missionRows[i] = (text, count, fill);
        }
        missionReward = Heading(missions, "", 40, new Vector2(0, -1110), new Vector2(980, 60), Anchor.Top, Cream, InkNavy, false);
        var claim = ThemeButton(missions, "ÖDÜLÜ AL", new Vector2(0, -1200), new Vector2(640, 150), Anchor.Top, Look.Gold, 62, () =>
        {
            if (RunnerMissions.Claim()) game.Audio?.Buy(); else game.Audio?.Stumble();
        });
        missionClaim = claim.GetComponentInParent<Button>(true);
        ThemeButton(missions, "GERİ", new Vector2(0, 140), new Vector2(480, 130), Anchor.Bottom, Look.Teal, 56, () => Show(menu), "back");

        chests = Group("Chests");
        NavyBackdrop(chests, 1f);
        Sign(chests, "SANDIKLAR", new Vector2(0, -170), new Vector2(580, 136), Anchor.Top, 76);
        chestCounts = Heading(ThemePanel(chests, new Vector2(0, -300), new Vector2(960, 92), Anchor.Top, pillSprite), "", 42, new Vector2(0, 2), new Vector2(940, 80), Anchor.Center, Gold, InkNavy, false);
        var icon = Box(chests, new Vector2(0, 250), new Vector2(430, 300), Wood);
        chestIcon = icon.GetComponent<RectTransform>();
        Box(icon, new Vector2(0, 100), new Vector2(460, 120), WoodDark);
        foreach (float x in new[] { -150f, 150f }) Box(icon, new Vector2(x, 0), new Vector2(46, 320), Gold);
        Box(icon, new Vector2(0, 40), new Vector2(86, 110), Gold);
        Box(icon, new Vector2(0, 28), new Vector2(26, 44), WoodDark);
        chestResult = Heading(chests, "", 84, new Vector2(0, -20), new Vector2(1000, 110), Anchor.Center, Gold, InkNavy);
        chestOpenLabel = ThemeButton(chests, "", new Vector2(0, -220), new Vector2(720, 150), Anchor.Center, Look.Gold, 54, () => OpenChest(false));
        chestOpen = chestOpenLabel.GetComponentInParent<Button>(true);
        chestDailyLabel = ThemeButton(chests, "", new Vector2(0, -400), new Vector2(720, 130), Anchor.Center, Look.Teal, 46, () => OpenChest(true));
        chestDaily = chestDailyLabel.GetComponentInParent<Button>(true);
        Heading(chests, "SANDIKLAR KOŞUDA VE GÖREVLERDE BULUNUR\nHER SANDIK BİR ANAHTARLA AÇILIR", 32, new Vector2(0, -560), new Vector2(1000, 100), Anchor.Center, new Color(1, 1, 1, .8f), InkNavy, false);
        ThemeButton(chests, "GERİ", new Vector2(0, 140), new Vector2(480, 130), Anchor.Bottom, Look.Teal, 56, () => Show(menu), "back");
    }

    void OpenChest(bool daily)
    {
        string reward = RunnerChests.Open(daily);
        if (reward == null) { game.Audio?.Stumble(); return; }
        chestResult.text = reward;
        chestPop = ChestPopSeconds;
        game.Audio?.Buy();
    }

    // Called every frame while the menu is up.
    void RefreshRewards()
    {
        bool claimable = RunnerMissions.AllDone;
        missionsButton.text = claimable ? "GÖREVLER !" : "GÖREVLER";
        bool daily = RunnerChests.DailyReady;
        chestsButton.text = daily ? "SANDIK !" : RunnerSave.Chests > 0 ? "SANDIK " + RunnerSave.Chests : "SANDIK";

        if (missions.activeSelf)
        {
            missionSet.text = "SET " + (RunnerMissions.Set + 1);
            for (int i = 0; i < missionRows.Length; i++)
            {
                int now = RunnerMissions.Progress(i), target = RunnerMissions.Target(i);
                bool done = now >= target;
                missionRows[i].text.text = RunnerMissions.Text(i);
                missionRows[i].text.color = done ? Gold : Color.white;
                missionRows[i].count.text = done ? "TAMAM" : now.ToString("N0") + " / " + target.ToString("N0");
                missionRows[i].fill.fillAmount = Mathf.Clamp01(now / (float)target);
                missionRows[i].fill.color = done ? Green : Gold;
            }
            missionReward.text = "ÖDÜL:  SANDIK + ANAHTAR + " + RunnerMissions.RewardCoins + " ALTIN";
            missionClaim.interactable = claimable;
            missionClaim.image.sprite = claimable ? goldButton : greyButton;
        }

        if (chests.activeSelf)
        {
            chestCounts.text = "SANDIK  " + RunnerSave.Chests + "      ANAHTAR  " + RunnerSave.Keys + "      ALTIN  " + RunnerSave.Bank.ToString("N0");
            chestOpenLabel.text = RunnerSave.Chests == 0 ? "SANDIĞIN YOK" : RunnerSave.Keys == 0 ? "ANAHTARIN YOK" : "AÇ  -  1 ANAHTAR";
            chestOpen.interactable = RunnerChests.CanOpen;
            chestOpen.image.sprite = RunnerChests.CanOpen ? goldButton : greyButton;
            chestDailyLabel.text = daily ? "GÜNLÜK SANDIK  -  ÜCRETSİZ" : "GÜNLÜK SANDIK YARIN GELİR";
            chestDaily.interactable = daily;
            chestDaily.image.sprite = daily ? tealButton : greyButton;
            chestPop = Mathf.Max(0f, chestPop - Time.unscaledDeltaTime);
            float pop = chestPop / ChestPopSeconds;
            chestIcon.localScale = Vector3.one * (1f + Mathf.Sin(pop * Mathf.PI) * ChestPopScale);
            chestIcon.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(pop * Mathf.PI * 6f) * ChestShake * pop);
            chestResult.transform.localScale = Vector3.one * (1f + Mathf.Sin(pop * Mathf.PI) * .25f);
        }
    }
}
