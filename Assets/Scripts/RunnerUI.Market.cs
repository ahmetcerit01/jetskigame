using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The market: pick a pirate or jetski on a turning 3D preview with the real sea behind it, buy with coins, choose what to play with.
public sealed partial class RunnerUI
{
    static readonly Color MarketWood = new(.45f, .24f, .11f), MarketWoodDark = new(.27f, .13f, .06f), MarketWoodLight = new(.72f, .43f, .19f), MarketRed = new(.72f, .1f, .1f);
    static readonly Color MarketBlue = new(.07f, .36f, .72f), MarketBlueDeep = new(.04f, .2f, .48f), MarketGreen = new(.2f, .72f, .18f), MarketGreenDark = new(.06f, .4f, .08f), MarketCellOff = new(.7f, .78f, .85f);
    const int StatCells = 10;
    const float CardWidth = 138f, CardGap = 8f;

    GameObject market;
    Text marketTitle, marketBank, marketName, marketAction;
    Image marketActionBack, marketActionEdge;
    bool showMarket, marketJetskis = true, marketReady;
    int marketShown;
    readonly Image[][] statBars = new Image[3][];
    readonly Text[] statLabels = new Text[3];
    readonly List<(GameObject root, GameObject check, Text price, RawImage icon, Image edge)> marketCards = new();

    Transform stage, stageJetski, stagePirate, stageWater, stageShadow;
    readonly List<(Transform ring, Material material)> stageRipples = new();
    RectTransform backdropRect;
    float stageJetskiWidth, stageJetskiHeight, stageJetskiY;
    Camera stageCamera;
    RenderTexture stageView;
    RawImage stageImage;
    RenderTexture[] jetskiIcons, pirateIcons;

    GameObject Framed(GameObject parent, Vector2 pos, Vector2 size, Color edge, Color fill, Anchor anchor)
    {
        var outer = Box(parent, pos, size, edge, anchor);
        Box(outer, Vector2.zero, size - new Vector2(16, 16), fill);
        return outer;
    }

    // Page 0 is the power-up upgrades, 1 the jetskis, 2 the pirates.
    int marketPage;
    GameObject marketUpgrades, marketItems;
    readonly Image[] marketTabs = new Image[3];
    readonly Text[] marketTabLabels = new Text[3];
    readonly List<(RunnerSave.Upgrade u, Text level, Image[] pips, Text price, Image button)> upgradeCards = new();
    static readonly string[] UpgradeTitles = { "MIKNATIS", "KALKAN", "ÇİFT ALTIN", "TURBO" };

    void BuildMarket()
    {
        market = Group("Market");
        NavyBackdrop(market, 1f);
        var back = ButtonAt(market, new Vector2(28, -28), new Vector2(116, 116), Anchor.TopLeft, "", Color.white, () => Show(menu));
        back.GetComponent<Image>().sprite = tealButton;
        IconImage(back, "back", new Vector2(0, 4), new Vector2(62, 62), Color.white);
        marketBank = CoinPill(market, new Vector2(-28, -40), Anchor.TopRight, 330);
        marketTitle = Sign(market, "MARKET", new Vector2(0, -180), new Vector2(540, 136), Anchor.Top, 78);
        string[] tabs = { "Yükseltme", "Jetski", "Karakter" };
        for (int i = 0; i < 3; i++)
        {
            int page = i;
            marketTabLabels[i] = ThemeButton(market, tabs[i], new Vector2((i - 1) * 330, -340), new Vector2(316, 100), Anchor.Top, Look.Navy, 44, () => SetMarketPage(page));
            marketTabs[i] = marketTabLabels[i].transform.parent.GetComponent<Image>();
        }

        // ---- upgrades: four cards, two by two
        marketUpgrades = new GameObject("Upgrades", typeof(RectTransform));
        Place(marketUpgrades, market, Vector2.zero, Vector2.zero, Anchor.Center);
        var upgradesRect = (RectTransform)marketUpgrades.transform; upgradesRect.anchorMin = Vector2.zero; upgradesRect.anchorMax = Vector2.one; upgradesRect.offsetMin = upgradesRect.offsetMax = Vector2.zero;
        foreach (RunnerSave.Upgrade u in System.Enum.GetValues(typeof(RunnerSave.Upgrade)))
        {
            int i = (int)u;
            var card = ThemePanel(marketUpgrades, new Vector2((i % 2 == 0 ? -1 : 1) * 248, -480 - i / 2 * 640), new Vector2(476, 616), Anchor.Top, cardSprite);
            Heading(card, UpgradeTitles[i], 54, new Vector2(0, 250), new Vector2(440, 70), Anchor.Center, Color.white, InkNavy);
            var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            Place(iconObject, card, new Vector2(0, 50), new Vector2(300, 300), Anchor.Center);
            var raw = iconObject.GetComponent<RawImage>(); raw.raycastTarget = false; raw.texture = game.UpgradeIcon(u);
            var level = Heading(card, "", 36, new Vector2(0, -130), new Vector2(440, 50), Anchor.Center, Color.white, InkNavy, false);
            var pips = new Image[RunnerSave.MaxLevel];
            for (int p = 0; p < pips.Length; p++) pips[p] = Box(card, new Vector2((p - 2) * 66, -180), new Vector2(56, 22), Rim).GetComponent<Image>();
            var upgrade = u;
            var price = ThemeButton(card, "", new Vector2(0, -250), new Vector2(380, 104), Anchor.Center, Look.Gold, 50, () => { if (RunnerSave.TryBuy(upgrade)) game.Audio?.Buy(); else game.Audio?.Stumble(); });
            CoinIcon(price.transform.parent.gameObject, new Vector2(-120, 4), 58);
            price.rectTransform.anchoredPosition = new Vector2(32, 4);
            upgradeCards.Add((u, level, pips, price, price.transform.parent.GetComponent<Image>()));
        }

        // ---- jetskis and pirates: a framed 3D preview over the painted sea, name board, stats, cards, buy button
        marketItems = new GameObject("Items", typeof(RectTransform));
        Place(marketItems, market, Vector2.zero, Vector2.zero, Anchor.Center);
        var itemsRect = (RectTransform)marketItems.transform; itemsRect.anchorMin = Vector2.zero; itemsRect.anchorMax = Vector2.one; itemsRect.offsetMin = itemsRect.offsetMax = Vector2.zero;
        var frame = ThemePanel(marketItems, new Vector2(0, -420), new Vector2(980, 700), Anchor.Top);
        var window = Box(frame, Vector2.zero, new Vector2(956, 676), Color.white);
        window.GetComponent<Image>().sprite = rounded; window.AddComponent<RectMask2D>();
        var backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(RawImage));
        backdropRect = (RectTransform)backdrop.transform;
        backdropRect.SetParent(window.transform, false);
        backdropRect.anchorMin = backdropRect.anchorMax = backdropRect.pivot = new Vector2(.5f, .5f);
        backdropRect.anchoredPosition = new Vector2(0, -260); backdropRect.sizeDelta = new Vector2(1180, 1564);
        var backdropImage = backdrop.GetComponent<RawImage>();
        backdropImage.texture = Resources.Load<Texture2D>("UI/market-bg"); backdropImage.raycastTarget = false;

        var view = new GameObject("Preview", typeof(RectTransform), typeof(RawImage));
        Place(view, window, new Vector2(0, 20), new Vector2(760, 760), Anchor.Center);
        stageImage = view.GetComponent<RawImage>();
        // the model only turns when the player drags it
        var drag = view.AddComponent<EventTrigger>();
        var dragEntry = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
        dragEntry.callback.AddListener(e => TurnStage(((PointerEventData)e).delta.x));
        drag.triggers.Add(dragEntry);
        foreach (int step in new[] { -1, 1 })
        {
            var arrow = ButtonAt(frame, new Vector2(step * 420, 0), new Vector2(92, 140), Anchor.Center, "", Color.white, () => StepMarket(step));
            arrow.GetComponent<Image>().sprite = goldButton;
            var icon = IconImage(arrow, "play", new Vector2(0, 4), new Vector2(48, 48), Ink);
            if (step < 0) icon.transform.localScale = new Vector3(-1, 1, 1);
        }
        marketName = Sign(marketItems, "", new Vector2(0, -1062), new Vector2(560, 116), Anchor.Top, 60);

        var panel = ThemePanel(marketItems, new Vector2(0, -1196), new Vector2(780, 176), Anchor.Top, cardSprite);
        for (int s = 0; s < 3; s++)
        {
            float y = 50 - s * 50;
            statLabels[s] = Heading(panel, "", 36, new Vector2(-235, y), new Vector2(250, 56), Anchor.Center, Color.white, InkNavy, false);
            statLabels[s].alignment = TextAnchor.MiddleLeft;
            statBars[s] = new Image[StatCells];
            for (int i = 0; i < StatCells; i++) statBars[s][i] = Box(panel, new Vector2(-70 + i * 44, y), new Vector2(34, 26), Color.white).GetComponent<Image>();
        }

        int cards = Mathf.Max(RunnerCatalog.Jetskis.Length, RunnerCatalog.Pirates.Length);
        for (int i = 0; i < cards; i++)
        {
            int index = i;
            var card = ButtonAt(marketItems, new Vector2((i - (cards - 1) * .5f) * (CardWidth + CardGap), 296), new Vector2(CardWidth, 168), Anchor.Bottom, "", Color.white, () => { marketShown = index; game.Audio?.Click(); RefreshMarket(); });
            var cardImage = card.GetComponent<Image>(); cardImage.sprite = cardSprite; cardImage.type = Image.Type.Sliced;
            var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            var iconRect = (RectTransform)iconObject.transform;
            iconRect.SetParent(card.transform, false);
            iconRect.anchoredPosition = new Vector2(0, 12); iconRect.sizeDelta = new Vector2(124, 124);
            var icon = iconObject.GetComponent<RawImage>(); icon.raycastTarget = false;
            var price = Heading(card, "", 24, new Vector2(0, -62), new Vector2(CardWidth - 8, 34), Anchor.Center, Gold, InkNavy, false);
            var check = Box(card, new Vector2(48, 62), new Vector2(46, 46), MarketGreen);
            check.GetComponent<Image>().sprite = circle;
            IconImage(check, "check", Vector2.zero, new Vector2(30, 30), Color.white);
            marketCards.Add((card, check, price, icon, cardImage));
        }

        marketAction = ThemeButton(marketItems, "", new Vector2(0, 120), new Vector2(720, 150), Anchor.Bottom, Look.Gold, 62, MarketAction);
        marketActionBack = marketAction.transform.parent.GetComponent<Image>();
        marketActionEdge = marketActionBack;
    }

    void OpenMarket()
    {
        if (!marketReady) BuildStage();
        stage.gameObject.SetActive(true);
        SetMarketPage(marketPage);
        Show(market);
    }

    void SetMarketPage(int page)
    {
        marketPage = page;
        marketUpgrades.SetActive(page == 0);
        marketItems.SetActive(page != 0);
        for (int i = 0; i < 3; i++)
        {
            marketTabs[i].sprite = i == page ? goldButton : navyButton;
            marketTabLabels[i].color = i == page ? Ink : Color.white;
            marketTabLabels[i].GetComponent<Outline>().effectColor = i == page ? LookOutline(Look.Gold) : InkNavy;
        }
        if (page != 0) { marketJetskis = page == 1; marketShown = marketJetskis ? RunnerCatalog.SelectedJetski : RunnerCatalog.SelectedPirate; }
        game.Audio?.Click();
        RefreshMarket();
    }

    void RefreshUpgrades()
    {
        foreach (var c in upgradeCards)
        {
            int lvl = RunnerSave.Level(c.u), cost = RunnerSave.NextCost(c.u);
            c.level.text = "Seviye " + lvl + " / " + RunnerSave.MaxLevel;
            for (int i = 0; i < c.pips.Length; i++) c.pips[i].color = i < lvl ? Rim : new Color(1, 1, 1, .14f);
            c.price.text = cost < 0 ? "MAKS" : cost.ToString("N0");
            c.button.sprite = cost >= 0 && RunnerSave.Bank < cost ? greyButton : goldButton;
        }
    }

    void BuildStage()
    {
        marketReady = true;
        stage = new GameObject("Market stage").transform;
        stage.position = new Vector3(0, -300f, 0);
        var jetski = Instantiate(game.RiderPrefab, stage);
        jetski.transform.localPosition = Vector3.zero;
        var seated = jetski.GetComponentInChildren<PirateRider>();
        foreach (var r in seated.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        seated.gameObject.SetActive(false);
        stageJetski = jetski.transform;
        var whole = Instantiate(game.RiderPrefab);
        var character = whole.GetComponentInChildren<PirateRider>();
        var pirateObject = character.gameObject;
        pirateObject.transform.SetParent(stage, false);
        pirateObject.transform.localPosition = Vector3.zero; pirateObject.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        Destroy(character); Destroy(whole);
        var animator = pirateObject.GetComponent<Animator>();
        animator.applyRootMotion = false; animator.Play("MenuIdle", 0, 0f); animator.Update(.05f);
        stagePirate = pirateObject.transform;

        BuildStageWater();
        var shadow = GameObject.CreatePrimitive(PrimitiveType.Quad);
        shadow.name = "Pirate shadow"; shadow.transform.SetParent(stage, false);
        shadow.transform.rotation = Quaternion.Euler(90f, 0, 0);
        shadow.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = RadialTexture(r => Mathf.SmoothStep(.5f, 0f, r)), color = new Color(.12f, .05f, 0f, 1f) };
        stageShadow = shadow.transform;
        stageShadow.gameObject.SetActive(false);

        foreach (var c in stage.GetComponentsInChildren<Collider>(true)) Destroy(c);

        var cameraObject = new GameObject("Market camera");
        cameraObject.transform.SetParent(stage, false);
        stageCamera = cameraObject.AddComponent<Camera>();
        stageCamera.clearFlags = CameraClearFlags.SolidColor; stageCamera.backgroundColor = new Color(0, 0, 0, 0);
        stageCamera.fieldOfView = 30f; stageCamera.nearClipPlane = .1f; stageCamera.farClipPlane = 60f;
        stageCamera.enabled = false;
        stageView = new RenderTexture(860, 860, 16, RenderTextureFormat.ARGB32);
        stageImage.texture = stageView;

        jetskiIcons = new RenderTexture[RunnerCatalog.Jetskis.Length];
        for (int i = 0; i < jetskiIcons.Length; i++) { ShowOnStage(true, i, true); jetskiIcons[i] = RenderIcon(); }
        pirateIcons = new RenderTexture[RunnerCatalog.Pirates.Length];
        for (int i = 0; i < pirateIcons.Length; i++) { ShowOnStage(false, i, true); pirateIcons[i] = RenderIcon(); }
        stageJetski.rotation = Quaternion.Euler(0, 150f, 0);   // starts three-quarters on, like the design
    }

    RenderTexture RenderIcon()
    {
        var icon = new RenderTexture(220, 220, 16, RenderTextureFormat.ARGB32);
        stageCamera.targetTexture = icon; stageCamera.Render();
        return icon;
    }

    void ShowOnStage(bool jetskis, int id, bool icon = false)
    {
        stageJetski.gameObject.SetActive(jetskis);
        stagePirate.gameObject.SetActive(!jetskis);
        if (jetskis) RunnerCatalog.DressJetski(stageJetski.gameObject, id);
        else RunnerCatalog.DressPirate(stagePirate.gameObject, id);
        var bounds = new Bounds(); bool any = false;
        foreach (var r in (jetskis ? stageJetski : stagePirate).GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
        }
        // measured once: the box around a turned model changes size and the camera must not zoom with it
        if (jetskis && stageJetskiWidth <= 0f) { stageJetskiWidth = Mathf.Max(bounds.size.x, bounds.size.z); stageJetskiHeight = bounds.size.y; stageJetskiY = bounds.min.y; }
        float width = jetskis ? stageJetskiWidth : bounds.size.y;
        float bottom = jetskis ? stageJetskiY : PirateFeetY(bounds.min.y);
        var pivot = (jetskis ? stageJetski : stagePirate).position;
        // in the big view the camera is aimed so the jetski floats on the backdrop's water and the pirate stands on its platform
        var target = icon ? bounds.center : new Vector3(pivot.x, bottom + width * (jetskis ? .34f : .3f), pivot.z);
        float distance = width * (icon ? 2.4f : jetskis ? 2f : 2.5f);
        stageCamera.transform.position = target + new Vector3(0, .2f, -1f).normalized * distance;
        stageCamera.transform.rotation = Quaternion.LookRotation(target - stageCamera.transform.position);
        stageWater.gameObject.SetActive(jetskis && !icon);
        stageShadow.gameObject.SetActive(!jetskis && !icon);
        if (!jetskis)
        {
            stageShadow.position = new Vector3(pivot.x, bottom + width * .005f, pivot.z);
            stageShadow.localScale = new Vector3(width * .95f, width * .6f, 1f);
        }
        if (jetskis)
        {
            // a third of the hull sits below the surface
            stageWater.position = new Vector3(pivot.x, bottom + stageJetskiHeight * .3f, pivot.z);
            stageWater.localScale = new Vector3(width, 1f, width);
        }
    }

    // The mesh's box reaches below the soles, so stand on the foot bones instead.
    float PirateFeetY(float fallback)
    {
        var animator = stagePirate.GetComponent<Animator>();
        if (!animator || !animator.isHuman) return fallback;
        var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot); var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        return left && right ? Mathf.Min(left.position.y, right.position.y) - .06f : fallback;
    }

    public void TurnStage(float dragPixels)
    {
        // a drag across the whole screen turns it once round; dragging right turns the near side right
        float degrees = -dragPixels / Mathf.Max(1, Screen.width) * 360f;
        (marketJetskis ? stageJetski : stagePirate).Rotate(0, degrees, 0, Space.World);
    }

    // The water around a floating jetski: a sheet that tints what is under the surface, a foam collar and rings spreading out.
    void BuildStageWater()
    {
        stageWater = new GameObject("Stage water").transform;
        stageWater.SetParent(stage, false);
        WaterSheet("Surface", RadialTexture(r => Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.45f, 1f, r)) * .72f), new Color(.1f, .62f, .88f), 1.7f);
        WaterSheet("Foam", RadialTexture(r => Mathf.Exp(-Mathf.Pow((r - .62f) / .1f, 2f))), new Color(1f, 1f, 1f, .9f), 1.05f);
        var ring = RadialTexture(r => Mathf.Exp(-Mathf.Pow((r - .88f) / .05f, 2f)));
        for (int i = 0; i < 4; i++)
        {
            var sheet = WaterSheet("Ripple", ring, Color.white, 1f);
            stageRipples.Add((sheet, sheet.GetComponent<Renderer>().sharedMaterial));
        }
        stageWater.gameObject.SetActive(false);
    }

    Transform WaterSheet(string name, Texture2D texture, Color color, float size)
    {
        var sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
        sheet.name = name;
        sheet.transform.SetParent(stageWater, false);
        sheet.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        sheet.transform.localScale = new Vector3(size, size * .62f, 1f);   // longer along the hull
        sheet.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = texture, color = color };
        return sheet.transform;
    }

    static Texture2D RadialTexture(System.Func<float, float> alpha)
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2((x + .5f) / size * 2f - 1f, (y + .5f) / size * 2f - 1f).magnitude;
                texture.SetPixel(x, y, new Color(1, 1, 1, r >= 1f ? 0f : alpha(r)));
            }
        texture.Apply();
        return texture;
    }

    void UpdateStageWater()
    {
        // long and wide along the hull, so the sheets turn with the jetski
        stageWater.rotation = Quaternion.Euler(0, stageJetski.eulerAngles.y + 90f, 0);
        for (int i = 0; i < stageRipples.Count; i++)
        {
            float t = (Time.unscaledTime * .3f + i / (float)stageRipples.Count) % 1f;
            var (ring, material) = stageRipples[i];
            float size = Mathf.Lerp(1.05f, 1.9f, t);
            ring.localScale = new Vector3(size, size * .62f, 1f);
            material.color = new Color(1f, 1f, 1f, Mathf.Min(t * 6f, 1f) * (1f - t) * .75f);
        }
    }

    void StepMarket(int step)
    {
        int count = marketJetskis ? RunnerCatalog.Jetskis.Length : RunnerCatalog.Pirates.Length;
        marketShown = (marketShown + step + count) % count;
        game.Audio?.Click();
        RefreshMarket();
    }

    string MarketKind => marketJetskis ? "jetski" : "pirate";
    int ShownPrice => marketJetskis ? RunnerCatalog.Jetskis[marketShown].Price : RunnerCatalog.Pirates[marketShown].Price;

    void MarketAction()
    {
        if (!RunnerSave.Owns(MarketKind, marketShown))
        {
            if (!RunnerSave.TryBuyItem(MarketKind, marketShown, ShownPrice)) { game.Audio?.Stumble(); return; }
            game.Audio?.Buy();
        }
        else game.Audio?.Click();
        RunnerSave.Choose(MarketKind, marketShown);
        game.WearLoadout();
        RefreshMarket();
    }

    void RefreshMarket()
    {
        RefreshUpgrades();
        if (marketPage == 0) return;
        int count = marketJetskis ? RunnerCatalog.Jetskis.Length : RunnerCatalog.Pirates.Length;
        marketName.text = marketJetskis ? RunnerCatalog.Jetskis[marketShown].Name : RunnerCatalog.Pirates[marketShown].Name;
        // jetskis float on the sea: zoomed in, the backdrop's platform goes behind the panels; pirates stand on it
        backdropRect.sizeDelta = marketJetskis ? new Vector2(1500, 1989) : new Vector2(1180, 1564);

        string[] labels = marketJetskis ? new[] { "Hız", "Kontrol", "Takviye" } : new[] { "Hız", "Kontrol", "Bonus" };
        int[] values;
        if (marketJetskis) { var j = RunnerCatalog.Jetskis[marketShown]; values = new[] { j.Speed, j.Handling, j.Boost }; }
        else { var p = RunnerCatalog.Pirates[marketShown]; values = new[] { p.Speed, p.Handling, p.Bonus }; }
        for (int s = 0; s < 3; s++)
        {
            statLabels[s].text = labels[s];
            for (int i = 0; i < StatCells; i++) statBars[s][i].color = i < values[s] ? Rim : new Color(1, 1, 1, .14f);
        }

        bool owned = RunnerSave.Owns(MarketKind, marketShown);
        bool chosen = owned && (marketJetskis ? RunnerCatalog.SelectedJetski : RunnerCatalog.SelectedPirate) == marketShown;
        marketAction.text = chosen ? (marketJetskis ? "SEÇİLDİ" : "KUŞANILDI") : owned ? (marketJetskis ? "SEÇ" : "KUŞAN") : ShownPrice.ToString("N0") + " ALTIN";
        bool cannotPay = !owned && RunnerSave.Bank < ShownPrice;
        marketActionBack.sprite = cannotPay ? greyButton : chosen ? tealButton : goldButton;
        marketAction.color = cannotPay || chosen ? Color.white : Ink;

        var icons = marketJetskis ? jetskiIcons : pirateIcons;
        for (int i = 0; i < marketCards.Count; i++)
        {
            var card = marketCards[i];
            card.root.SetActive(i < count);
            if (i >= count) continue;
            int price = marketJetskis ? RunnerCatalog.Jetskis[i].Price : RunnerCatalog.Pirates[i].Price;
            bool has = RunnerSave.Owns(MarketKind, i);
            card.price.text = has ? "" : price.ToString("N0");
            card.check.SetActive((marketJetskis ? RunnerCatalog.SelectedJetski : RunnerCatalog.SelectedPirate) == i);
            card.icon.texture = icons != null ? icons[i] : null;
            card.edge.color = i == marketShown ? new Color(1f, .85f, .3f) : Color.white;
        }
        if (marketReady) ShowOnStage(marketJetskis, marketShown);
    }

    void UpdateMarket()
    {
        if (!marketReady) return;
        bool open = market.activeSelf && showMarket;
        if (stage.gameObject.activeSelf != open) stage.gameObject.SetActive(open);
        if (!open) return;
        marketBank.text = RunnerSave.Bank.ToString("N0");
        RefreshUpgrades();
        if (marketPage == 0) return;
        if (marketJetskis)
        {
            var bob = stageJetski.localPosition; bob.y = Mathf.Sin(Time.unscaledTime * 2f) * stageJetskiWidth * .006f;
            stageJetski.localPosition = bob;
            UpdateStageWater();
        }
        stageCamera.targetTexture = stageView;
        stageCamera.Render();
    }
}
