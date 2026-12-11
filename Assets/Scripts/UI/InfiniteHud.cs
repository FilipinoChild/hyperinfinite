using UnityEngine;
using UnityEngine.UI;

namespace HyperInfinite
{
    /// <summary>
    /// What the HUD shows for INFINITE, built the same way as HyperHud, in gold.
    ///  - An INFINITE panel slides in over the HP panel (above HYPER's when both are on): its name in gold, the
    ///    seconds left, and a gold bar that empties as time runs out. In the last 3 seconds it blinks, then it slides away.
    ///  - INFINITE! pops up in big letters over the middle of the screen as it starts.
    ///  - With HYPER on at the same time, HYPER INFINITE! pops up even bigger, stepping between gold and cyan.
    ///  - The screen's edges glow gold: a bright flash as it starts, then a faint pulse, faster in the last seconds.
    ///    While HYPER's cyan edges are showing, the gold sits just inside them.
    ///
    /// PlayerHud makes one and ticks it. It sits on a canvas of its own, and while INFINITE is off a tick is one check.
    /// </summary>
    public class InfiniteHud
    {
        const float Width = 432f, Height = 72f, BarWidth = 396f, Margin = 36f, Chunk = 12f;
        const float Above = 162f, AboveHyper = 246f;   // over the HP panel, or over HYPER's panel when both are on
        const float BannerTime = 1f, ComboTime = 1.6f, WarnTime = 3f;

        static readonly Vector2 TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f), Middle = new Vector2(0.5f, 0.5f);
        static readonly Vector2[] Inward = { Vector2.down, Vector2.up, Vector2.right, Vector2.left };

        readonly HyperPower hyper;
        readonly GameObject root;
        readonly RectTransform panel;
        readonly Image fill;
        readonly Text title, seconds, banner, combo, untouchable;
        readonly Image[] edges = new Image[4];

        bool wasActive, inset;
        float slide;
        int shownSeconds = -1;
        Vector2 shownAt = new Vector2(float.NaN, float.NaN);

        public InfiniteHud(Transform canvas, HyperPower hyper)
        {
            this.hyper = hyper;
            RectTransform cover = UiKit.Cover("INFINITE", canvas);
            root = cover.gameObject;
            root.AddComponent<Canvas>();   // a canvas of its own, so the ticking bar only redraws itself

            edges[0] = Edge(cover, new Vector2(0f, 1f), new Vector2(1f, 1f), true);
            edges[1] = Edge(cover, new Vector2(0f, 0f), new Vector2(1f, 0f), true);
            edges[2] = Edge(cover, new Vector2(0f, 0f), new Vector2(0f, 1f), false);
            edges[3] = Edge(cover, new Vector2(1f, 0f), new Vector2(1f, 1f), false);

            panel = UiKit.Panel("INFINITE Panel", cover, Vector2.zero, Vector2.zero, new Vector2(Margin, Above), new Vector2(Width, Height));
            title = UiKit.Label("Name", panel, TopLeft, TopLeft, new Vector2(18f, -9f), new Vector2(200f, 30f), "INFINITE", 24, TextAnchor.MiddleLeft, Palette.Yellow);
            seconds = UiKit.Label("Seconds", panel, TopRight, TopRight, new Vector2(-18f, -9f), new Vector2(120f, 30f), "", 24, TextAnchor.MiddleRight, Palette.White);
            RectTransform track = UiKit.Track("Bar", panel, TopLeft, TopLeft, new Vector2(18f, -48f), new Vector2(BarWidth, 12f));
            fill = UiKit.Fill("Time", track, Palette.Yellow);
            UiKit.Border(track, Palette.Ink);

            banner = UiKit.Label("Banner", cover, Middle, Middle, new Vector2(0f, 170f), new Vector2(800f, 72f), "INFINITE!", 48, TextAnchor.MiddleCenter, Palette.Yellow);
            banner.enabled = false;
            combo = UiKit.Label("Combo", cover, Middle, Middle, new Vector2(0f, 90f), new Vector2(1400f, 96f), "HYPER INFINITE!", 64, TextAnchor.MiddleCenter, Palette.Yellow);
            combo.enabled = false;
            // While HYPER INFINITE lasts, after its big banner: INVULNERABLE, stepping between gold and cyan
            untouchable = UiKit.Label("Invulnerable", cover, Middle, Middle, new Vector2(0f, 120f), new Vector2(900f, 48f), "INVULNERABLE", 30, TextAnchor.MiddleCenter, Palette.Yellow);
            untouchable.enabled = false;
            root.SetActive(false);
        }

        static Image Edge(RectTransform cover, Vector2 anchorMin, Vector2 anchorMax, bool horizontal)
        {
            Image side = UiKit.Box("Edge", cover, anchorMin, anchorMin, Vector2.zero, Vector2.zero, Palette.Yellow);
            RectTransform rect = side.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(anchorMin.x == anchorMax.x ? anchorMin.x : 0.5f, anchorMin.y == anchorMax.y ? anchorMin.y : 0.5f);
            rect.sizeDelta = horizontal ? new Vector2(0f, Chunk) : new Vector2(Chunk, 0f);
            return side;
        }

        public void Tick(float dt)
        {
            InfiniteBuff buff = InfiniteBuff.Current;
            bool on = InfiniteBuff.IsActive && buff;
            if (!on && !root.activeSelf) return;   // nothing to show: one check a frame
            float now = Time.time;
            if (on && !wasActive) root.SetActive(true);
            wasActive = on;
            bool hyperOn = hyper && hyper.IsActive;

            // Slides in from the left a pixel step at a time, and back out when it's over.
            slide = Mathf.MoveTowards(slide, on ? 1f : 0f, dt * 5f);
            if (!on && slide <= 0f)
            {
                root.SetActive(false);
                banner.enabled = combo.enabled = untouchable.enabled = false;
                return;
            }
            var at = new Vector2(Margin - (Width + Margin) * Mathf.Round((1f - slide) * 12f) / 12f, hyperOn ? AboveHyper : Above);
            if (at != shownAt)
            {
                shownAt = at;
                panel.anchoredPosition = at;
            }

            float left = buff ? buff.Remaining : 0f;
            bool warning = on && left < WarnTime;
            bool blink = Mathf.Repeat(Time.unscaledTime * 6f, 1f) < 0.5f;
            UiKit.SetFill(fill, buff ? buff.Remaining01 : 0f, BarWidth);
            fill.color = warning && blink ? Palette.White : Palette.Yellow;
            title.color = warning && blink ? Palette.White : Palette.Yellow;

            int whole = Mathf.CeilToInt(left);
            if (whole != shownSeconds)
            {
                shownSeconds = whole;
                seconds.text = whole + " S";
            }

            // HYPER INFINITE! when both come on together: bigger, and stepping between gold and cyan.
            float sinceCombo = buff ? now - buff.ComboAt : 99f;
            combo.enabled = on && hyperOn && sinceCombo < ComboTime;
            if (combo.enabled)
            {
                combo.rectTransform.localScale = Vector3.one * (sinceCombo < 0.08f ? 1.6f : sinceCombo < 0.16f ? 1.25f : 1f);
                combo.color = blink ? Palette.Yellow : Palette.Cyan;
            }

            untouchable.enabled = on && InfiniteBuff.ComboActive && !combo.enabled;
            if (untouchable.enabled) untouchable.color = Mathf.Repeat(Time.unscaledTime * 3f, 1f) < 0.5f ? Palette.Yellow : Palette.Cyan;

            // INFINITE! over the middle as it starts: pops big, settles, blinks white and gold.
            float sinceStart = buff ? now - buff.StartedAt : 99f;
            banner.enabled = on && sinceStart < BannerTime && !combo.enabled;
            if (banner.enabled)
            {
                banner.rectTransform.localScale = Vector3.one * (sinceStart < 0.08f ? 1.5f : sinceStart < 0.16f ? 1.2f : 1f);
                banner.color = blink ? Palette.White : Palette.Yellow;
            }

            // The edges: a bright flash to start (and for HYPER INFINITE), then a faint pulse. All in steps.
            float flashFrom = Mathf.Min(sinceStart, combo.enabled ? sinceCombo : 99f);
            float glow;
            if (flashFrom < 0.12f) glow = 0.5f;
            else if (flashFrom < 0.24f) glow = 0.32f;
            else if (flashFrom < 0.36f) glow = 0.16f;
            else glow = Mathf.Repeat(now * (warning ? 4f : 1.5f), 1f) < 0.5f ? 0.1f : 0.06f;
            if (!on) glow = 0f;
            if (InfiniteBuff.ComboActive && glow < 0.14f) glow = 0.14f;   // HYPER INFINITE keeps them bright
            Color edge = InfiniteBuff.ComboActive && Mathf.Repeat(now * 3f, 1f) >= 0.5f ? Palette.Cyan : Palette.Yellow;
            edge.a = glow;
            for (int i = 0; i < edges.Length; i++) edges[i].color = edge;

            // Just inside HYPER's cyan edges while they're showing, so the two colors sit side by side.
            if (hyperOn != inset)
            {
                inset = hyperOn;
                for (int i = 0; i < edges.Length; i++) edges[i].rectTransform.anchoredPosition = inset ? Inward[i] * Chunk : Vector2.zero;
            }
        }
    }
}
