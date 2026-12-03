using UnityEngine;
using UnityEngine.UI;

namespace Embervale
{
    /// <summary>The screen: bars, flasks, embers, boss bar, prompts, banners, title, pause and the shrine menu. All uGUI, built in code.</summary>
    public class Hud : MonoBehaviour
    {
        Font display, body;
        RectTransform root;
        Bar hpBar, stBar, bossBar;
        Text flaskText, emberText, levelText, prompt, toast, bossName, bannerText, bannerSub, helpText, lockMark, title, titleSub, titlePress, pauseText, menuText;
        Image fade, hurt, bannerBand, lockImg, titleBand;
        GameObject bossGroup, titleGroup, pauseGroup, menuGroup, hudGroup;
        float hurtA, toastT, bannerT, bannerLen, fadeTarget, fadeSpeed = 1.5f;
        float shownEmbers;
        Text errorText; readonly System.Collections.Generic.List<string> errors = new System.Collections.Generic.List<string>();
        RectTransform playRoot;
        class Pop { public Text t; public Vector3 at; public float age; public Vector2 drift; }
        readonly System.Collections.Generic.List<Pop> pops = new System.Collections.Generic.List<Pop>();
        readonly System.Collections.Generic.Dictionary<Enemy, (Bar bar, float seen)> foeBars = new System.Collections.Generic.Dictionary<Enemy, (Bar, float)>();
        Sprite glowSprite, vignetteSprite;
        // settings on the pause screen
        Text setNames, setValues, titleHint;
        // compass along the top: N E S W, the next goal, and your lost embers
        RectTransform compass; Text compassGoal, compassGoalName, compassLost;
        readonly System.Collections.Generic.List<(Text t, float bearing)> compassMarks = new System.Collections.Generic.List<(Text, float)>();
        // tutorial tips above the prompt
        Image tipBand; Text tipText; float tipT;

        class Bar
        {
            public RectTransform frame; public Image back, ghost, fill;
            public float ghostV = 1f, width;
            public void Set(float v, float w, float dt)
            {
                width = w;
                frame.sizeDelta = new Vector2(w + 6f, frame.sizeDelta.y);
                v = Mathf.Clamp01(v);
                fill.rectTransform.sizeDelta = new Vector2(w * v, fill.rectTransform.sizeDelta.y);
                if (ghostV < v) ghostV = v; else ghostV = Mathf.MoveTowards(ghostV, v, dt * 0.35f);
                ghost.rectTransform.sizeDelta = new Vector2(w * ghostV, ghost.rectTransform.sizeDelta.y);
            }
        }

        public static Hud Create()
        {
            var go = new GameObject("HUD");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var h = go.AddComponent<Hud>();
            h.root = go.GetComponent<RectTransform>();
            h.Build();
            return h;
        }

        // ------------------------------------------------------------------ helpers
        static Font LoadFont(string n)
        {
            var f = Resources.Load<Font>("Fonts/" + n);
            if (f != null) return f;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (f == null) { try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            return f;
        }

        RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = go.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot;
            r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        Image Img(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color c, Sprite sp = null)
        {
            var r = Rect(name, parent, anchor, pivot, pos, size);
            var i = r.gameObject.AddComponent<Image>();
            i.color = c; i.sprite = sp; i.raycastTarget = false;
            return i;
        }

        Image Stretch(string name, Transform parent, Color c, Sprite sp = null)
        {
            var i = Img(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, c, sp);
            i.rectTransform.anchorMin = Vector2.zero; i.rectTransform.anchorMax = Vector2.one;
            i.rectTransform.offsetMin = i.rectTransform.offsetMax = Vector2.zero;
            return i;
        }

        Text Txt(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Font f, int fontSize, TextAnchor align, Color c, bool shadow = true)
        {
            var r = Rect(name, parent, anchor, pivot, pos, size);
            var t = r.gameObject.AddComponent<Text>();
            t.font = f; t.fontSize = fontSize; t.alignment = align; t.color = c;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false; t.supportRichText = true;
            if (shadow)
            {
                var s = r.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.85f); s.effectDistance = new Vector2(2f, -2f);
            }
            return t;
        }

        Bar MakeBar(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, float h, Color fill, Color ghost)
        {
            var b = new Bar();
            b.frame = Img(name, parent, anchor, pivot, pos, new Vector2(300f, h + 6f), new Color(0.05f, 0.04f, 0.03f, 0.85f)).rectTransform;
            Img("edge", b.frame, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(2f, h + 6f), new Color(0.62f, 0.5f, 0.32f, 0.9f));
            b.back = Img("back", b.frame, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(300f, h), new Color(0.12f, 0.1f, 0.09f, 0.9f));
            b.ghost = Img("ghost", b.frame, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(300f, h), ghost);
            b.fill = Img("fill", b.frame, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(300f, h), fill);
            b.back.rectTransform.anchorMin = new Vector2(0f, 0.5f); b.back.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            b.back.rectTransform.offsetMin = new Vector2(3f, -h / 2f); b.back.rectTransform.offsetMax = new Vector2(-3f, h / 2f);
            return b;
        }

        static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(u, v)));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        // ------------------------------------------------------------------ layout
        void Build()
        {
            display = LoadFont("Cinzel");
            body = LoadFont("AlegreyaSans");
            glowSprite = MakeSprite(64, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 1.6f));
            vignetteSprite = MakeSprite(128, (u, v) => Mathf.Pow(Mathf.Clamp01((Mathf.Sqrt(u * u + v * v) - 0.45f) / 0.75f), 1.4f));
            var cream = new Color(0.93f, 0.87f, 0.76f);
            var gold = new Color(0.96f, 0.74f, 0.38f);

            hurt = Stretch("Hurt", root, new Color(0.55f, 0.02f, 0.01f, 0f), vignetteSprite);

            hudGroup = new GameObject("Play HUD", typeof(RectTransform));
            var hg = hudGroup.GetComponent<RectTransform>(); hg.SetParent(root, false);
            hg.anchorMin = Vector2.zero; hg.anchorMax = Vector2.one; hg.offsetMin = hg.offsetMax = Vector2.zero;

            // top-left: health and stamina
            hpBar = MakeBar("Health", hg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -46f), 14f, new Color(0.66f, 0.1f, 0.07f), new Color(0.95f, 0.72f, 0.35f, 0.85f));
            stBar = MakeBar("Stamina", hg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -72f), 9f, new Color(0.36f, 0.56f, 0.22f), new Color(0.75f, 0.85f, 0.5f, 0.6f));
            levelText = Txt("Level", hg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -14f), new Vector2(400f, 30f), display, 20, TextAnchor.UpperLeft, cream);

            // bottom-left: flasks
            var fl = Img("Flask Icon", hg, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(84f, 92f), new Vector2(78f, 78f), new Color(1f, 0.55f, 0.18f, 0.55f), glowSprite);
            var diamond = Img("Flask", fl.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 26f), new Color(1f, 0.78f, 0.42f, 0.95f));
            diamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            flaskText = Txt("Flask Count", hg, new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(128f, 92f), new Vector2(300f, 40f), display, 30, TextAnchor.MiddleLeft, cream);

            // bottom-right: embers
            emberText = Txt("Embers", hg, new Vector2(1f, 0f), new Vector2(1f, 0.5f), new Vector2(-56f, 88f), new Vector2(400f, 50f), display, 34, TextAnchor.MiddleRight, gold);
            Txt("Embers Label", hg, new Vector2(1f, 0f), new Vector2(1f, 0.5f), new Vector2(-56f, 58f), new Vector2(400f, 30f), body, 18, TextAnchor.MiddleRight, new Color(0.8f, 0.72f, 0.6f)).text = "embers";

            // boss bar
            bossGroup = new GameObject("Boss", typeof(RectTransform));
            var bg = bossGroup.GetComponent<RectTransform>(); bg.SetParent(hg, false);
            bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 0f); bg.pivot = new Vector2(0.5f, 0f); bg.anchoredPosition = new Vector2(0f, 120f); bg.sizeDelta = new Vector2(1000f, 60f);
            bossName = Txt("Boss Name", bg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 6f), new Vector2(1000f, 30f), display, 24, TextAnchor.LowerLeft, cream);
            bossBar = MakeBar("Boss Health", bg, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), 12f, new Color(0.62f, 0.08f, 0.05f), new Color(0.95f, 0.72f, 0.35f, 0.85f));
            bossGroup.SetActive(false);

            // centre: prompt, toast, lock mark
            prompt = Txt("Prompt", hg, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 230f), new Vector2(900f, 40f), body, 28, TextAnchor.MiddleCenter, cream);
            toast = Txt("Toast", hg, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1200f, 40f), body, 26, TextAnchor.MiddleCenter, cream);
            lockImg = Img("Lock", hg, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f), new Color(1f, 0.9f, 0.75f, 0.95f), glowSprite);
            lockMark = Txt("Lock Dot", lockImg.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), body, 22, TextAnchor.MiddleCenter, Color.white, false);
            lockMark.text = "◆";
            lockImg.gameObject.SetActive(false);

            helpText = Txt("Help", hg, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -30f), new Vector2(560f, 300f), body, 19, TextAnchor.UpperRight, new Color(0.85f, 0.8f, 0.7f, 0.9f));

            // banner (area names, "You fell", "Warden felled")
            bannerBand = Img("Banner Band", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(2400f, 190f), new Color(0f, 0f, 0f, 0f));
            bannerText = Txt("Banner", bannerBand.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(1800f, 120f), display, 96, TextAnchor.MiddleCenter, Color.clear);
            bannerSub = Txt("Banner Sub", bannerBand.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -58f), new Vector2(1600f, 40f), body, 26, TextAnchor.MiddleCenter, Color.clear);

            // shrine menu
            menuGroup = new GameObject("Shrine Menu", typeof(RectTransform));
            var mg = menuGroup.GetComponent<RectTransform>(); mg.SetParent(root, false);
            mg.anchorMin = mg.anchorMax = new Vector2(0f, 0.5f); mg.pivot = new Vector2(0f, 0.5f); mg.anchoredPosition = new Vector2(80f, 0f); mg.sizeDelta = new Vector2(620f, 520f);
            var mb = Stretch("Panel", mg, new Color(0.04f, 0.03f, 0.03f, 0.82f));
            Img("Rule", mg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -96f), new Vector2(540f, 2f), new Color(0.62f, 0.5f, 0.32f, 0.9f));
            Txt("Menu Title", mg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(560f, 60f), display, 40, TextAnchor.UpperLeft, gold).text = "Ember Shrine";
            menuText = Txt("Menu", mg, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -120f), new Vector2(560f, 380f), body, 27, TextAnchor.UpperLeft, cream);
            menuText.lineSpacing = 1.15f;
            menuGroup.SetActive(false);

            // pause
            pauseGroup = new GameObject("Pause", typeof(RectTransform));
            var pg = pauseGroup.GetComponent<RectTransform>(); pg.SetParent(root, false);
            pg.anchorMin = Vector2.zero; pg.anchorMax = Vector2.one; pg.offsetMin = pg.offsetMax = Vector2.zero;
            Stretch("Dim", pg, new Color(0f, 0f, 0f, 0.7f));
            Txt("Paused", pg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(1000f, 90f), display, 70, TextAnchor.MiddleCenter, cream).text = "Paused";
            Img("Settings Rule", pg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 268f), new Vector2(560f, 2f), new Color(0.62f, 0.5f, 0.32f, 0.9f));
            setNames = Txt("Setting Names", pg, new Vector2(0.5f, 0.5f), new Vector2(1f, 1f), new Vector2(-30f, 240f), new Vector2(400f, 260f), body, 30, TextAnchor.UpperRight, cream);
            setValues = Txt("Setting Values", pg, new Vector2(0.5f, 0.5f), new Vector2(0f, 1f), new Vector2(30f, 240f), new Vector2(400f, 260f), body, 30, TextAnchor.UpperLeft, cream);
            setNames.lineSpacing = setValues.lineSpacing = 1.2f;
            pauseText = Txt("Pause Help", pg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -200f), new Vector2(1200f, 300f), body, 23, TextAnchor.MiddleCenter, new Color(0.82f, 0.76f, 0.66f));
            pauseGroup.SetActive(false);

            // title
            titleGroup = new GameObject("Title", typeof(RectTransform));
            var tg = titleGroup.GetComponent<RectTransform>(); tg.SetParent(root, false);
            tg.anchorMin = Vector2.zero; tg.anchorMax = Vector2.one; tg.offsetMin = tg.offsetMax = Vector2.zero;
            titleBand = Stretch("Title Shade", tg, new Color(0f, 0f, 0f, 0.55f), vignetteSprite);
            title = Txt("Title Text", tg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(1800f, 200f), display, 150, TextAnchor.MiddleCenter, new Color(0.97f, 0.88f, 0.7f));
            title.text = "EMBERVALE";
            titleSub = Txt("Title Sub", tg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1400f, 40f), body, 30, TextAnchor.MiddleCenter, new Color(0.85f, 0.75f, 0.6f));
            titleSub.text = "The fire is fading. The Warden waits beyond the fog.";
            titlePress = Txt("Title Press", tg, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(900f, 40f), display, 28, TextAnchor.MiddleCenter, gold);
            titlePress.text = "Press any key";
            titleHint = Txt("Title Hint", tg, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(900f, 34f), body, 22, TextAnchor.MiddleCenter, new Color(0.8f, 0.72f, 0.6f, 0.85f));

            // compass
            compass = Rect("Compass", hg, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(680f, 40f));
            Img("Compass Shade", compass, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 46f), new Color(0f, 0f, 0f, 0.5f), glowSprite).rectTransform.localScale = new Vector3(1f, 0.55f, 1f);
            Img("Compass Rule", compass, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 1.5f), new Color(0.62f, 0.5f, 0.32f, 0.7f));
            string[] dirs = { "N", "·", "E", "·", "S", "·", "W", "·" };
            for (int i = 0; i < dirs.Length; i++)
            {
                bool big = i % 2 == 0;
                var t = Txt("Dir " + i, compass, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 40f), big ? display : body, big ? 24 : 26, TextAnchor.MiddleCenter, cream);
                t.text = dirs[i];
                compassMarks.Add((t, i * 45f));
            }
            compassGoal = Txt("Goal", compass, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), body, 22, TextAnchor.MiddleCenter, gold);
            compassGoal.text = "◆";
            compassGoalName = Txt("Goal Name", compass, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(400f, 30f), body, 19, TextAnchor.UpperCenter, new Color(0.96f, 0.8f, 0.5f));
            compassLost = Txt("Lost Embers", compass, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), body, 20, TextAnchor.MiddleCenter, new Color(1f, 0.42f, 0.2f));
            compassLost.text = "●";

            // tutorial tip
            tipBand = Img("Tip", hg, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 290f), new Vector2(1100f, 64f), new Color(0f, 0f, 0f, 0f), glowSprite);
            tipText = Txt("Tip Text", tipBand.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 60f), body, 26, TextAnchor.MiddleCenter, Color.clear);

            playRoot = hg;
            // red box bottom-left: any error or exception, so a screenshot shows what broke
            errorText = Txt("Errors", root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 150f), new Vector2(1100f, 200f), body, 17, TextAnchor.LowerLeft, new Color(1f, 0.45f, 0.4f));
            errorText.horizontalOverflow = HorizontalWrapMode.Wrap;

            fade = Stretch("Fade", root, Color.black);
        }

        // ------------------------------------------------------------------ calls from the game
        public void Hurt(float amount) { hurtA = Mathf.Min(0.85f, hurtA + 0.35f + amount * 0.5f); }

        public void Toast(string s, float time = 3f) { toast.text = s; toastT = time; }

        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string first = stack != null ? stack.Split('\n')[0] : "";
            errors.Add(msg.Split('\n')[0] + (first.Length > 0 ? "   (" + first + ")" : ""));
            if (errors.Count > 5) errors.RemoveAt(0);
            if (errorText != null) errorText.text = "Error - please screenshot this:\n" + string.Join("\n", errors);
        }

        /// <summary>a number that pops out of a struck foe</summary>
        public void Damage(Vector3 at, float amount, bool big)
        {
            var t = Txt("Dmg", playRoot, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(-999f, -999f), new Vector2(200f, 50f), display, big ? 40 : 30, TextAnchor.MiddleCenter,
                big ? new Color(1f, 0.78f, 0.3f) : new Color(1f, 0.95f, 0.88f));
            t.text = Mathf.RoundToInt(amount).ToString();
            pops.Add(new Pop { t = t, at = at, drift = new Vector2(Random.Range(-40f, 40f), 0f) });
        }

        void UpdateWorldUi(Game g, float dt)
        {
            var cam = g.cam != null ? g.cam.cam : null;
            if (cam == null) return;
            float k = root.rect.width / Mathf.Max(1, Screen.width);
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var p = pops[i];
                p.age += dt;
                Vector3 sp = cam.WorldToScreenPoint(p.at);
                if (p.age > 1.1f || sp.z < 0f) { Destroy(p.t.gameObject); pops.RemoveAt(i); continue; }
                p.t.rectTransform.anchoredPosition = new Vector2(sp.x * k, sp.y * k) + p.drift * p.age + Vector2.up * (60f * p.age);
                p.t.rectTransform.localScale = Vector3.one * (p.age < 0.12f ? 1.5f - p.age * 4f : 1f);
                var c = p.t.color; c.a = Mathf.Clamp01((1.1f - p.age) * 3f); p.t.color = c;
            }
            // small bars over foes that are fighting you
            foreach (var e in g.enemies)
            {
                if (e == null || e.kind.boss) continue;
                bool show = e.Alive && e.gameObject.activeInHierarchy && (e.Engaged || e.hp < e.maxHp);
                foeBars.TryGetValue(e, out var fb);
                if (!show) { if (fb.bar != null) fb.bar.frame.gameObject.SetActive(false); continue; }
                Vector3 head = e.transform.position + Vector3.up * (e.kind.height + 0.35f);
                Vector3 sp = cam.WorldToScreenPoint(head);
                bool vis = sp.z > 0f && sp.z < 40f;
                if (fb.bar == null)
                {
                    fb.bar = MakeBar("Foe Bar", playRoot, Vector2.zero, new Vector2(0f, 0.5f), Vector2.zero, 6f, new Color(0.7f, 0.1f, 0.07f), new Color(0.95f, 0.72f, 0.35f, 0.85f));
                    foeBars[e] = fb;
                }
                fb.bar.frame.gameObject.SetActive(vis);
                if (!vis) continue;
                fb.bar.frame.anchoredPosition = new Vector2(sp.x * k - 50f, sp.y * k);
                fb.bar.Set(e.hp / e.maxHp, 100f, dt);
            }
        }

        void UpdateCompass(Game g)
        {
            bool show = g.cam != null && !bossGroup.activeSelf && g.State == Game.Mode.Playing;
            compass.gameObject.SetActive(show);
            if (!show) return;
            float yaw = g.cam.transform.eulerAngles.y;
            const float Half = 100f, Px = 320f;   // degrees shown each side, and their width in pixels
            foreach (var (t, bearing) in compassMarks)
            {
                float rel = Mathf.DeltaAngle(yaw, bearing);
                t.rectTransform.anchoredPosition = new Vector2(rel / Half * Px, 0f);
                var c = t.color; c.a = Mathf.Clamp01((Half - Mathf.Abs(rel)) / 25f); t.color = c;
            }
            Vector3 me = g.player.transform.position;
            float Place(Text t, Vector3 at)
            {
                Vector3 d = at - me;
                float rel = Mathf.DeltaAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                float x = Mathf.Clamp(rel / Half * Px, -Px, Px);   // off to the side: sit at the edge
                t.rectTransform.anchoredPosition = new Vector2(x, 0f);
                return x;
            }
            bool goal = g.Objective(out Vector3 gp, out string gn);
            compassGoal.gameObject.SetActive(goal);
            compassGoalName.gameObject.SetActive(goal);
            if (goal)
            {
                float x = Place(compassGoal, gp);
                compassGoalName.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(x, -260f, 260f), -14f);
                compassGoalName.text = gn + "   " + Mathf.RoundToInt(Vector3.Distance(me, gp)) + " m";
            }
            bool lost = g.LostEmberPos(out Vector3 lp);
            compassLost.gameObject.SetActive(lost);
            if (lost) Place(compassLost, lp);
        }

        public void Banner(string big, string small, Color color, float time = 4f, int size = 96)
        {
            bannerText.text = big; bannerSub.text = small;
            bannerText.fontSize = size;
            bannerText.color = color;
            bannerT = 0f; bannerLen = time;
        }

        public void Fade(float to, float speed = 1.5f) { fadeTarget = to; fadeSpeed = speed; }
        public void FadeNow(float a) { fadeTarget = a; var c = fade.color; c.a = a; fade.color = c; }
        public bool FadeDone => Mathf.Abs(fade.color.a - fadeTarget) < 0.01f;

        public void ShowTitle(bool on) { titleGroup.SetActive(on); hudGroup.SetActive(!on); }
        public void SetTitleText(string press, string hint) { titlePress.text = press; titleHint.text = hint; }

        /// <summary>a short how-to line above the prompt</summary>
        public void Tip(string s, float time = 6f) { tipText.text = s; tipT = time; }

        public void ShowPause(bool on, int selected = 0)
        {
            pauseGroup.SetActive(on);
            if (!on) return;
            Settings.Text(selected, out string n, out string v);
            setNames.text = n; setValues.text = v;
            pauseText.text =
                "<color=#f3c06a>W / S  or  D-pad</color>  pick        <color=#f3c06a>A / D</color>  change        <color=#f3c06a>Esc / Start</color>  back to the game\n\n" +
                "Move  WASD / left stick        Camera  mouse / right stick\n" +
                "Light attack  LMB / RB        Heavy attack  RMB / RT        Spin  F / Y\n" +
                "Roll  Space / B        Sprint  Shift / LT        Block  Ctrl or C / LB  (tap as a hit lands to parry)\n" +
                "Lock on  Tab, Q or MMB / R3        Drink flask  R / X        Use, rest  E / A";
        }
        public void ShowMenu(bool on, string text = "") { menuGroup.SetActive(on); menuText.text = text; }
        public void SetPrompt(string s) { prompt.text = s; }
        public void ShowHelp(bool on)
        {
            helpText.text = on ?
                "<b>LMB</b> attack   <b>RMB</b> heavy   <b>F</b> spin\n<b>Space</b> roll   <b>Ctrl</b> block   <b>Shift</b> sprint\n<b>Tab</b> lock on   <b>R</b> flask   <b>E</b> use\n<b>F1</b> hide this   <b>Esc</b> pause" : "";
        }

        public void Boss(Enemy e)
        {
            bossGroup.SetActive(e != null);
            if (e != null) bossName.text = e.kind.name;
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.unscaledDeltaTime;

            var c = fade.color; c.a = Mathf.MoveTowards(c.a, fadeTarget, dt * fadeSpeed); fade.color = c;
            hurtA = Mathf.Max(0f, hurtA - dt * 0.9f);
            var hc = hurt.color; hc.a = hurtA; hurt.color = hc;

            // banner: fade in, hold, fade out
            if (bannerLen > 0f)
            {
                bannerT += dt;
                float a = Mathf.Clamp01(bannerT / 0.6f) * Mathf.Clamp01((bannerLen - bannerT) / 1.0f);
                var bc = bannerText.color; bc.a = a; bannerText.color = bc;
                bannerSub.color = new Color(0.9f, 0.85f, 0.75f, a);
                bannerBand.color = new Color(0f, 0f, 0f, a * 0.55f);
                bannerText.rectTransform.localScale = Vector3.one * (1f + bannerT * 0.012f);
                if (bannerT > bannerLen) bannerLen = 0f;
            }

            toastT -= dt;
            toast.color = new Color(0.93f, 0.87f, 0.76f, Mathf.Clamp01(toastT));
            tipT -= dt;
            tipText.color = new Color(0.95f, 0.9f, 0.8f, Mathf.Clamp01(tipT * 2f));
            tipBand.color = new Color(0f, 0f, 0f, Mathf.Clamp01(tipT * 2f) * 0.75f);

            if (titleGroup.activeSelf)
            {
                titlePress.color = new Color(0.96f, 0.74f, 0.38f, 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.4f));
                return;
            }

            var p = g.player;
            if (p == null) return;
            hpBar.Set(p.hp / p.MaxHp, p.MaxHp * 0.78f, dt);
            stBar.Set(p.st / p.MaxSt, p.MaxSt * 2.6f, dt);
            levelText.text = "Level " + p.level;
            flaskText.text = p.flasks + " / " + p.maxFlasks;
            shownEmbers = Mathf.MoveTowards(shownEmbers, g.embers, Mathf.Max(30f, Mathf.Abs(g.embers - shownEmbers) * 3f) * dt);
            emberText.text = Mathf.RoundToInt(shownEmbers).ToString("N0");

            if (bossGroup.activeSelf && g.boss != null) bossBar.Set(g.boss.hp / g.boss.maxHp, 960f, dt);

            if (p.lockTarget != null)
            {
                Vector3 sp = g.cam.cam.WorldToScreenPoint(p.lockTarget.Center);
                bool vis = sp.z > 0f;
                lockImg.gameObject.SetActive(vis);
                if (vis)
                {
                    float k = root.rect.width / Screen.width;
                    lockImg.rectTransform.anchoredPosition = new Vector2(sp.x * k, sp.y * k);
                    lockImg.rectTransform.localScale = Vector3.one * (0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 6f));
                }
            }
            else lockImg.gameObject.SetActive(false);
            UpdateCompass(g);
            UpdateWorldUi(g, dt);
        }
    }
}
