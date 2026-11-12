using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The look shared by every screen: navy panels with a cyan rim, glossy gold and teal buttons, a wooden sign on ropes,
// chunky outlined lettering and simple icons. All of it is drawn in code, so nothing has to be imported.
public sealed partial class RunnerUI
{
    public enum Look { Gold, Teal, Navy, Grey }

    static readonly Color Navy = new(.05f, .13f, .24f), NavyDeep = new(.02f, .07f, .14f), Rim = new(.2f, .82f, .93f);
    static readonly Color Ink = new(.22f, .1f, .01f), InkNavy = new(.01f, .05f, .12f), Off = new(.32f, .38f, .46f);
    const int SpriteSize = 128, SpriteRadius = 34, IconSize = 128;
    const float TextOutline = 3f, HeadingOutline = 4.5f;

    Sprite goldButton, tealButton, navyButton, greyButton, panelSprite, cardSprite, pillSprite, woodSprite, ropeSprite, knobSprite;
    readonly Dictionary<string, Sprite> icons = new();

    void BuildTheme()
    {
        goldButton = ButtonSprite(new Color(1f, .9f, .38f), new Color(.98f, .62f, .04f), new Color(.45f, .2f, .0f));
        tealButton = ButtonSprite(new Color(.2f, .78f, .86f), new Color(.04f, .45f, .56f), new Color(.01f, .17f, .24f));
        navyButton = ButtonSprite(new Color(.12f, .3f, .46f), new Color(.06f, .17f, .3f), new Color(.01f, .06f, .12f));
        greyButton = ButtonSprite(new Color(.62f, .65f, .7f), new Color(.4f, .43f, .48f), new Color(.15f, .16f, .2f));
        panelSprite = PanelSprite(new Color(.07f, .19f, .33f), new Color(.03f, .1f, .2f), Rim, 5);
        cardSprite = PanelSprite(new Color(.08f, .22f, .37f), new Color(.04f, .13f, .25f), new Color(.15f, .62f, .75f), 4);
        pillSprite = PanelSprite(new Color(.04f, .12f, .23f), new Color(.02f, .07f, .15f), new Color(.15f, .55f, .68f), 4);
        woodSprite = ButtonSprite(new Color(.72f, .44f, .2f), new Color(.46f, .24f, .09f), new Color(.2f, .09f, .02f));
        ropeSprite = RopeSprite();
        knobSprite = MakeRounded(64, 32);
    }

    // ---------- sprites ----------

    // Rounded rectangle: vertical gradient, dark edge, a lip along the bottom and a light line under the top edge.
    static Sprite ButtonSprite(Color top, Color bottom, Color edge)
    {
        var tex = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        const float border = 5f, lip = 9f;
        for (int y = 0; y < SpriteSize; y++) for (int x = 0; x < SpriteSize; x++)
        {
            float d = RoundedDistance(x + .5f, y + .5f, SpriteSize, SpriteSize, SpriteRadius);
            float alpha = Mathf.Clamp01(.5f - d);
            float inner = RoundedDistance(x + .5f, y + .5f - lip * .5f, SpriteSize, SpriteSize - lip, SpriteRadius - 2);
            float t = (y + .5f) / SpriteSize;
            var c = Color.Lerp(bottom, top, Mathf.SmoothStep(.15f, .9f, t));
            if (inner > -border) c = edge;                                          // outline
            else if (y < lip + border) c = Color.Lerp(edge, bottom, .45f);          // lip under the face
            else if (inner > -border - 5f && y > SpriteSize * .6f) c = Color.Lerp(c, Color.white, .35f);   // shine
            c.a = alpha;
            tex.SetPixel(x, y, c);
        }
        tex.Apply();
        float b = SpriteRadius + 2;
        return Sprite.Create(tex, new Rect(0, 0, SpriteSize, SpriteSize), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    static Sprite PanelSprite(Color top, Color bottom, Color rim, int rimWidth)
    {
        var tex = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < SpriteSize; y++) for (int x = 0; x < SpriteSize; x++)
        {
            float d = RoundedDistance(x + .5f, y + .5f, SpriteSize, SpriteSize, SpriteRadius);
            var c = Color.Lerp(bottom, top, (y + .5f) / SpriteSize);
            if (d > -2f) c = new Color(0, .03f, .08f);                 // thin dark line outside the rim
            else if (d > -2f - rimWidth) c = rim;
            c.a = Mathf.Clamp01(.5f - d);
            tex.SetPixel(x, y, c);
        }
        tex.Apply();
        float b = SpriteRadius + 2;
        return Sprite.Create(tex, new Rect(0, 0, SpriteSize, SpriteSize), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    // A twisted rope, tiled sideways.
    static Sprite RopeSprite()
    {
        const int w = 64, h = 24;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float v = (y + .5f) / h * 2f - 1f;
            float twist = Mathf.Repeat((x + y * 1.4f) / 16f, 1f);
            float shade = .55f + .45f * Mathf.Sin(twist * Mathf.PI);
            var c = Color.Lerp(new Color(.42f, .27f, .12f), new Color(.86f, .7f, .45f), shade * (1f - v * v * .5f));
            c.a = Mathf.Clamp01((1f - Mathf.Abs(v)) * 6f);
            tex.SetPixel(x, y, c);
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
    }

    // Signed distance to a rounded rectangle of the given size, negative inside.
    static float RoundedDistance(float x, float y, float w, float h, float r)
    {
        float qx = Mathf.Abs(x - w * .5f) - (w * .5f - r), qy = Mathf.Abs(y - h * .5f) - (h * .5f - r);
        return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
    }

    // ---------- icons: white shapes drawn from distance functions, tinted by the Image ----------

    Sprite Icon(string name)
    {
        if (icons.TryGetValue(name, out var sprite)) return sprite;
        Func<Vector2, float> shape = name switch
        {
            "play" => p => Polygon(p, new[] { new Vector2(-.42f, -.62f), new Vector2(.62f, 0), new Vector2(-.42f, .62f) }),
            "pause" => p => Mathf.Min(BoxD(p, new Vector2(-.3f, 0), new Vector2(.15f, .62f)), BoxD(p, new Vector2(.3f, 0), new Vector2(.15f, .62f))),
            "home" => p => Mathf.Max(Mathf.Min(Polygon(p, new[] { new Vector2(-.85f, .05f), new Vector2(0, .78f), new Vector2(.85f, .05f) }), BoxD(p, new Vector2(0, -.35f), new Vector2(.55f, .45f))), -BoxD(p, new Vector2(0, -.48f), new Vector2(.16f, .33f))),
            "restart" => p => Mathf.Min(Mathf.Max(Mathf.Abs(p.magnitude - .55f) - .14f, -Polygon(p, new[] { new Vector2(0, 0), new Vector2(.2f, 1f), new Vector2(1f, .55f) })), Polygon(p, new[] { new Vector2(.1f, .48f), new Vector2(.62f, .9f), new Vector2(.62f, .25f) })),
            "gear" => p => Mathf.Max(Mathf.Min(p.magnitude - .58f, Teeth(p)), -(p.magnitude - .24f)),
            "cart" => p => Mathf.Min(Mathf.Min(Polygon(p, new[] { new Vector2(-.62f, .4f), new Vector2(.75f, .4f), new Vector2(.55f, -.2f), new Vector2(-.45f, -.2f) }), Segment(p, new Vector2(-.95f, .62f), new Vector2(-.62f, .4f), .08f)),
                Mathf.Min((p - new Vector2(-.32f, -.52f)).magnitude - .16f, (p - new Vector2(.42f, -.52f)).magnitude - .16f)),
            "back" => p => Mathf.Min(Polygon(p, new[] { new Vector2(-.8f, 0), new Vector2(-.1f, .62f), new Vector2(-.1f, -.62f) }), BoxD(p, new Vector2(.25f, 0), new Vector2(.45f, .2f))),
            "plus" => p => Mathf.Min(BoxD(p, Vector2.zero, new Vector2(.62f, .17f)), BoxD(p, Vector2.zero, new Vector2(.17f, .62f))),
            "check" => p => Mathf.Min(Segment(p, new Vector2(-.6f, 0), new Vector2(-.15f, -.45f), .15f), Segment(p, new Vector2(-.15f, -.45f), new Vector2(.65f, .45f), .15f)),
            "sound" => p => Mathf.Min(Mathf.Min(BoxD(p, new Vector2(-.55f, 0), new Vector2(.2f, .25f)), Polygon(p, new[] { new Vector2(-.45f, -.25f), new Vector2(.05f, -.62f), new Vector2(.05f, .62f), new Vector2(-.45f, .25f) })),
                Mathf.Max(Mathf.Abs((p - new Vector2(.05f, 0)).magnitude - .5f) - .08f, -p.x + .3f)),
            "music" => p => Mathf.Min(Mathf.Min((p - new Vector2(-.35f, -.45f)).magnitude - .22f, (p - new Vector2(.45f, -.3f)).magnitude - .22f),
                Mathf.Min(Mathf.Min(BoxD(p, new Vector2(-.18f, .1f), new Vector2(.06f, .55f)), BoxD(p, new Vector2(.62f, .25f), new Vector2(.06f, .55f))), Segment(p, new Vector2(-.18f, .62f), new Vector2(.62f, .78f), .12f))),
            "coin" => p => p.magnitude - .9f,
            "star" => p => Polygon(p, MeshBuilder.Star(5, .95f, .42f)),
            _ => p => p.magnitude - .8f,
        };
        var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float pixel = 2f / IconSize;
        for (int y = 0; y < IconSize; y++) for (int x = 0; x < IconSize; x++)
        {
            var p = new Vector2((x + .5f) / IconSize * 2f - 1f, (y + .5f) / IconSize * 2f - 1f);
            tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(.5f - shape(p) / pixel)));
        }
        tex.Apply();
        return icons[name] = Sprite.Create(tex, new Rect(0, 0, IconSize, IconSize), new Vector2(.5f, .5f));
    }

    static float BoxD(Vector2 p, Vector2 centre, Vector2 half)
    {
        var d = new Vector2(Mathf.Abs(p.x - centre.x) - half.x, Mathf.Abs(p.y - centre.y) - half.y);
        return new Vector2(Mathf.Max(d.x, 0), Mathf.Max(d.y, 0)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0);
    }

    static float Segment(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        var ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).magnitude - r;
    }

    static float Teeth(Vector2 p)
    {
        float angle = Mathf.Atan2(p.y, p.x), sector = Mathf.PI * 2f / 8f;
        float a = Mathf.Repeat(angle + sector * .5f, sector) - sector * .5f;
        var q = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * p.magnitude;
        return BoxD(q, new Vector2(.68f, 0), new Vector2(.2f, .14f));
    }

    // Distance to a polygon (any winding), negative inside.
    static float Polygon(Vector2 p, Vector2[] v)
    {
        float d = float.MaxValue; bool inside = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
        {
            var e = v[i] - v[j];
            var w = p - v[j];
            var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude);
            d = Mathf.Min(d, b.magnitude);
            if ((v[i].y > p.y) != (v[j].y > p.y) && p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x) inside = !inside;
        }
        return inside ? -d : d;
    }

    // ---------- widgets ----------

    // Heavy lettering: an outline in the given colour and a drop shadow, slanted for the big headings.
    Text Heading(GameObject parent, string text, int size, Vector2 pos, Vector2 box, Anchor anchor, Color color, Color outline, bool slanted = true)
    {
        var t = Label(parent, text, size, pos, box, anchor, color);
        if (slanted) t.fontStyle = FontStyle.Italic;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = outline; o.effectDistance = new Vector2(HeadingOutline, -HeadingOutline);
        var shadow = t.GetComponent<Shadow>(); shadow.effectColor = new Color(0, 0, 0, .45f); shadow.effectDistance = new Vector2(2, -9);
        return t;
    }

    Sprite LookSprite(Look look) => look switch { Look.Gold => goldButton, Look.Teal => tealButton, Look.Grey => greyButton, _ => navyButton };
    static Color LookInk(Look look) => look == Look.Gold ? Ink : Color.white;
    static Color LookOutline(Look look) => look == Look.Gold ? new Color(1f, .93f, .6f, .9f) : InkNavy;

    // A glossy button with an optional icon left of its label; returns the label.
    Text ThemeButton(GameObject parent, string text, Vector2 pos, Vector2 size, Anchor anchor, Look look, int fontSize, Action onClick, string icon = null)
    {
        var go = ButtonAt(parent, pos, size, anchor, "", Color.white, onClick);
        var image = go.GetComponent<Image>(); image.sprite = LookSprite(look); image.type = Image.Type.Sliced; image.color = Color.white;
        float textX = 0f;
        if (icon != null)
        {
            float side = Mathf.Min(size.y * .48f, 76f);
            // icon and text are centred together; the text width is estimated from its length
            float textWidth = text.Length > 0 ? text.Length * fontSize * .5f : 0f, gap = text.Length > 0 ? 18f : 0f;
            float total = side + gap + textWidth, iconX = -total * .5f + side * .5f;
            textX = iconX + side * .5f + gap + textWidth * .5f;
            var iconImage = IconImage(go, icon, new Vector2(iconX, 4f), Vector2.one * side, LookInk(look));
            iconImage.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, look == Look.Gold ? .15f : .4f);
        }
        return Heading(go, text, fontSize, new Vector2(textX, 4f), new Vector2(size.x - 20f, size.y), Anchor.Center, LookInk(look), LookOutline(look), false);
    }

    Image IconImage(GameObject parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var box = Box(parent, pos, size, color);
        var image = box.GetComponent<Image>(); image.sprite = Icon(name); image.type = Image.Type.Simple; image.preserveAspect = true;
        return image;
    }

    GameObject ThemePanel(GameObject parent, Vector2 pos, Vector2 size, Anchor anchor, Sprite sprite = null)
    {
        var box = Box(parent, pos, size, Color.white, anchor);
        var image = box.GetComponent<Image>(); image.sprite = sprite ? sprite : panelSprite; image.type = Image.Type.Sliced;
        return box;
    }

    // A wooden board hanging from ropes that run out to both sides of the screen.
    Text Sign(GameObject parent, string text, Vector2 pos, Vector2 size, Anchor anchor, int fontSize)
    {
        foreach (float side in new[] { -1f, 1f })
        {
            var rope = Box(parent, pos + new Vector2(side * (size.x * .5f + 140f), -size.y * .45f), new Vector2(320, 22), Color.white, anchor);
            var r = rope.GetComponent<Image>(); r.sprite = ropeSprite; r.type = Image.Type.Tiled; r.pixelsPerUnitMultiplier = 1.4f;
        }
        var board = Box(parent, pos, size, Color.white, anchor);
        var image = board.GetComponent<Image>(); image.sprite = woodSprite; image.type = Image.Type.Sliced;
        foreach (float side in new[] { -1f, 1f })
            Box(board, new Vector2(side * (size.x * .5f - 30f), 0), new Vector2(18, 18), new Color(.95f, .78f, .35f)).GetComponent<Image>().sprite = circle;
        return Heading(board, text, fontSize, new Vector2(0, 4), size - new Vector2(80, 10), Anchor.Center, new Color(1f, .95f, .82f), new Color(.24f, .1f, .02f));
    }

    // Coin counter: dark pill, gold coin, the amount and an optional + that opens the market.
    Text CoinPill(GameObject parent, Vector2 pos, Anchor anchor, float width, Action plus = null)
    {
        var pill = ThemePanel(parent, pos, new Vector2(width, 92), anchor, pillSprite);
        CoinIcon(pill, new Vector2(-width * .5f + 52f, 0), 70f);
        var amount = Heading(pill, "0", 46, new Vector2(plus != null ? -18f : 6f, 2f), new Vector2(width - 200f, 80), Anchor.Center, Color.white, InkNavy, false);
        amount.alignment = TextAnchor.MiddleRight;
        if (plus != null)
        {
            var add = ButtonAt(pill, new Vector2(width * .5f - 46f, 0), new Vector2(66, 66), Anchor.Center, "", Color.white, plus);
            var image = add.GetComponent<Image>(); image.sprite = tealButton; image.type = Image.Type.Sliced;
            IconImage(add, "plus", new Vector2(0, 3), new Vector2(34, 34), Color.white);
        }
        return amount;
    }

    void CoinIcon(GameObject parent, Vector2 pos, float size)
    {
        var coin = IconImage(parent, "coin", pos, Vector2.one * size, new Color(.88f, .5f, .02f));
        IconImage(coin.gameObject, "coin", Vector2.zero, Vector2.one * size * .82f, new Color(1f, .78f, .15f));
        IconImage(coin.gameObject, "star", new Vector2(0, -1), Vector2.one * size * .48f, new Color(1f, .93f, .55f));
    }

    // On/off switch with a label; the knob is moved by RefreshSwitch.
    (Image track, RectTransform knob) Switch(GameObject parent, string text, string icon, Vector2 pos, Anchor anchor, Action toggle)
    {
        var row = Box(parent, pos, new Vector2(330, 90), new Color(0, 0, 0, 0), anchor);
        IconImage(row, icon, new Vector2(-142, 0), new Vector2(50, 50), Color.white);
        Heading(row, text, 34, new Vector2(-28, 2), new Vector2(130, 60), Anchor.Center, Color.white, InkNavy, false).alignment = TextAnchor.MiddleLeft;
        var track = ButtonAt(row, new Vector2(100, 0), new Vector2(116, 60), Anchor.Center, "", Rim, toggle);
        var trackImage = track.GetComponent<Image>(); trackImage.sprite = knobSprite; trackImage.type = Image.Type.Sliced;
        var knob = Box(track, new Vector2(28, 0), new Vector2(50, 50), Color.white);
        knob.GetComponent<Image>().sprite = circle;
        return (trackImage, knob.GetComponent<RectTransform>());
    }

    static void RefreshSwitch((Image track, RectTransform knob) s, bool on)
    {
        if (!s.track) return;
        s.track.color = on ? new Color(.16f, .78f, .5f) : Off;
        s.knob.anchoredPosition = new Vector2(Mathf.MoveTowards(s.knob.anchoredPosition.x, on ? 28f : -28f, Time.unscaledDeltaTime * 400f), 0);
    }

    void NavyBackdrop(GameObject parent, float alpha)
    {
        var box = Box(parent, Vector2.zero, new Vector2(2400, 3400), new Color(NavyDeep.r, NavyDeep.g, NavyDeep.b, alpha));
        box.GetComponent<Image>().sprite = null;
    }
}
