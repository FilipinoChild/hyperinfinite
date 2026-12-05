using UnityEngine;
using UnityEngine.UI;

namespace HyperInfinite
{
    /// <summary>
    /// Spores in your eyes. While something calls Breathe each frame (a Spore Vent whose cloud you're standing
    /// in), the view fills with murk and with blotches of spores drifting up across the screen, thickest at
    /// the edges, and the level's own fog closes in to a few meters in the spores' color. Step out and it
    /// clears over a couple of seconds.
    ///
    /// It thickens and clears in steps, like frames of animation, and its blotches sit on a coarse grid, like
    /// big pixels. It makes itself the first time it's needed and draws under the HUD, so health, heat and
    /// the crosshair stay readable. Nothing needs adding to a scene.
    /// </summary>
    public class SporeHaze : MonoBehaviour
    {
        const float ThickenTime = 0.45f;     // seconds from clear to thick while in a cloud
        const float ClearTime = 2.6f;        // seconds to clear again once out of it
        const int Steps = 6;
        const int Blotches = 16;
        const float Grid = 8f;               // blotches sit on a grid this coarse, in canvas pixels
        const float ThickFog = 0.16f;        // how dense the level's fog gets: you see about eight meters
        const float Murk = 0.3f;             // how much of the view the flat murk takes at its thickest
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        static SporeHaze instance;

        Canvas canvas;
        Image murk;
        readonly RectTransform[] blotches = new RectTransform[Blotches];
        readonly Image[] blotchImages = new Image[Blotches];
        readonly Vector2[] position = new Vector2[Blotches], velocity = new Vector2[Blotches];
        readonly float[] strength = new float[Blotches];
        Color tint = new Color(0.76f, 0.82f, 0.25f);
        Color clearFog;
        float clearDensity, breathedAt = -10f, level;
        int shown;
        bool clearFogOn;

        /// <summary>How thick the spores in the player's eyes are: 0 clear, 1 thickest.</summary>
        public static float Level => instance ? instance.level : 0f;

        /// <summary>The player is standing in spores of this color. Call it every frame while they are.</summary>
        public static void Breathe(Color color)
        {
            if (!instance)
            {
                var go = new GameObject("Spore Haze");
                instance = go.AddComponent<SporeHaze>();
            }
            if (instance.level <= 0f && Time.time - instance.breathedAt > 1f) Sfx.Play(Sound.SporeChoke);
            instance.breathedAt = Time.time;
            instance.tint = color;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
        }

        void Awake()
        {
            clearFogOn = RenderSettings.fog;
            clearFog = RenderSettings.fogColor;
            clearDensity = RenderSettings.fogDensity;

            canvas = UiKit.NewCanvas("Spore Haze Canvas", transform, 4);   // under the HUD (10), over the gun
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster) Destroy(raycaster);   // nothing here is ever clicked
            murk = UiKit.Box("Murk", UiKit.Cover("Fill", canvas.transform), Middle, Middle, Vector2.zero, new Vector2(4000f, 2400f), Color.clear);
            murk.raycastTarget = false;

            // Blotches of spores: most crowd the edges of the view, a few cross the middle more faintly
            var random = new System.Random(5150);
            float Next() => (float)random.NextDouble();
            for (int i = 0; i < Blotches; i++)
            {
                bool edge = i < Blotches * 2 / 3;
                float size = Grid * (edge ? 16 + 4 * random.Next(0, 5) : 8 + 4 * random.Next(0, 4));
                float x = edge ? (Next() < 0.5f ? -1f : 1f) * Mathf.Lerp(560f, 980f, Next()) : Mathf.Lerp(-520f, 520f, Next());
                position[i] = new Vector2(x, Mathf.Lerp(-620f, 620f, Next()));
                velocity[i] = new Vector2(Mathf.Lerp(-14f, 14f, Next()), Mathf.Lerp(18f, 46f, Next()));
                strength[i] = edge ? Mathf.Lerp(0.42f, 0.7f, Next()) : Mathf.Lerp(0.16f, 0.3f, Next());
                Image image = UiKit.Box("Blotch " + (i + 1), canvas.transform, Middle, Middle, position[i], new Vector2(size, size * (Next() < 0.5f ? 1f : 0.75f)), Color.clear);
                image.raycastTarget = false;
                blotchImages[i] = image;
                blotches[i] = image.rectTransform;
            }
            canvas.enabled = false;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (shown > 0) SetFog(0f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool breathing = Time.time - breathedAt < 0.1f;
            level = Mathf.MoveTowards(level, breathing ? 1f : 0f, dt / (breathing ? ThickenTime : ClearTime));
            int step = Mathf.CeilToInt(level * Steps);
            if (step != shown)
            {
                shown = step;
                Show((float)step / Steps);
            }
            if (shown == 0) return;

            // The blotches drift up across the view and come round again
            for (int i = 0; i < Blotches; i++)
            {
                Vector2 p = position[i] + velocity[i] * dt;
                if (p.y > 700f) p.y -= 1400f;
                position[i] = p;
                var snapped = new Vector2(Mathf.Round(p.x / Grid) * Grid, Mathf.Round(p.y / Grid) * Grid);
                if (blotches[i].anchoredPosition != snapped) blotches[i].anchoredPosition = snapped;
            }
        }

        void Show(float amount)
        {
            canvas.enabled = amount > 0f;
            Color dark = Color.Lerp(tint, Color.black, 0.55f);
            dark.a = Murk * amount;
            murk.color = dark;
            for (int i = 0; i < Blotches; i++)
            {
                Color color = i % 3 == 0 ? Color.Lerp(tint, Color.black, 0.4f) : tint;
                color.a = strength[i] * amount;
                blotchImages[i].color = color;
            }
            SetFog(amount);
        }

        /// <summary>The level's own fog, thickened toward the spores' color: the cavern closes in.</summary>
        void SetFog(float amount)
        {
            if (amount <= 0f)
            {
                RenderSettings.fog = clearFogOn;
                RenderSettings.fogColor = clearFog;
                RenderSettings.fogDensity = clearDensity;
                return;
            }
            RenderSettings.fog = true;
            RenderSettings.fogColor = Color.Lerp(clearFogOn ? clearFog : Color.black, Color.Lerp(tint, Color.black, 0.6f), amount);
            RenderSettings.fogDensity = Mathf.Lerp(clearFogOn ? clearDensity : 0f, ThickFog, amount);
        }
    }
}
