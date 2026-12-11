using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// One of the Hive Core's vents, the mounds around the core that the Core Warden draws her Core Surge through.
    /// They rise out of the floor when she wakes. Most of the time a vent just smolders and shots do nothing to it.
    ///
    /// When she charges a surge, one vent lights up bright green and starts pulling the core's power into her.
    /// Shoot that vent before the surge goes off and it overloads: it bursts, the surge is called off, her shield
    /// breaks and she's stunned. A spent vent stays dark for a while before it can be used again.
    ///
    /// To tell them apart from the Spore Vents, they're much bigger, and glowing green veins run down the mound and
    /// spread out across the floor around it, like the core's own veins. The veins glow with the vent: dim green at
    /// rest, flickering bright while it charges, dark once it's spent.
    ///
    /// The Core Warden makes these from the Core Vent prefab (CoreWardenAI spawns them around the core).
    /// </summary>
    public class CoreVent : MonoBehaviour, IDamageable
    {
        enum State { Rising, Dormant, Charging, Spent }

        [Header("Wiring")]
        [SerializeField] Transform mound;
        [SerializeField] Renderer throat;
        [SerializeField] Light glowLight;

        [Header("Look")]
        [SerializeField] Color energy = new Color(0.45f, 1f, 0.55f);
        [SerializeField] Color energyDark = new Color(0.1f, 0.45f, 0.2f);
        [SerializeField, ColorUsage(false, true)] Color calmGlow = new Color(0.04f, 0.18f, 0.07f);
        [SerializeField, ColorUsage(false, true)] Color chargedGlow = new Color(0.8f, 3.2f, 1.2f);
        [Tooltip("What the veins are drawn with: something green that glows (the core's own Core Glow).")]
        [SerializeField] Material veinMaterial;
        [Tooltip("How many veins run down the mound and out across the floor.")]
        [SerializeField, Min(0)] int veins = 7;
        [Tooltip("How far the veins spread across the floor past the mound's edge, in meters.")]
        [SerializeField, Min(0f)] float veinReach = 3f;
        [Tooltip("The veins' glow at rest. Bright enough that they're always noticeable.")]
        [SerializeField, ColorUsage(false, true)] Color veinGlow = new Color(0.3f, 1.5f, 0.45f);
        [Tooltip("Seconds a vent stays dark after it overloads.")]
        [SerializeField, Min(0f)] float spentTime = 20f;

        const float RiseTime = 1f;
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly List<Renderer> veinParts = new List<Renderer>(64);
        MaterialPropertyBlock veinBlock;

        State state = State.Rising;
        CoreWardenAI queen;
        MaterialPropertyBlock block;
        Vector3 moundScale = Vector3.one;
        float timer, chargeTime, brightest, nextSpark, phase;
        float shownSize = -1f, shownGlow = -2f;

        /// <summary>True when it can be picked for a surge.</summary>
        public bool Ready => state == State.Dormant;
        public bool IsCharging => state == State.Charging;
        /// <summary>The glowing top, where the power comes out.</summary>
        public Vector3 Top => mound.position + Vector3.up * (1.1f * moundScale.y);

        void Awake()
        {
            if (!mound) mound = transform.childCount > 0 ? transform.GetChild(0) : transform;
            moundScale = mound.localScale;
            block = new MaterialPropertyBlock();
            if (glowLight) brightest = glowLight.intensity;
            phase = Random.value * 10f;
            timer = RiseTime;
            // Enemies walk around it, not into it
            var blocker = gameObject.AddComponent<NavMeshObstacle>();
            blocker.shape = NavMeshObstacleShape.Capsule;
            blocker.radius = 0.85f * moundScale.x;
            blocker.height = 1.2f * moundScale.y;
            blocker.center = Vector3.up * 0.6f * moundScale.y;
            blocker.carving = true;
            BuildVeins();
        }

        /// <summary>
        /// Lays the glowing veins: each one runs from near the top of the mound down its side (on the mound, so they
        /// swell with it), then wanders out across the floor, with a little branch part way.
        /// </summary>
        void BuildVeins()
        {
            if (veins <= 0 || !veinMaterial) return;
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            veinBlock = new MaterialPropertyBlock();
            for (int i = 0; i < veins; i++)
            {
                float angle = (360f * i / veins + Random.Range(-14f, 14f)) * Mathf.Deg2Rad;
                Vector3 out1 = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 side = new Vector3(-out1.z, 0f, out1.x);

                // Down the mound, in the mound's own space (about 0.85 wide and 1.1 tall before its scale)
                Vector3 previous = Vector3.zero;
                for (int k = 0; k <= 4; k++)
                {
                    float t = Mathf.Lerp(0.3f, 1.5f, k / 4f);
                    Vector3 point = out1 * (0.87f * Mathf.Sin(t)) + Vector3.up * (1.12f * Mathf.Cos(t)) + side * Random.Range(-0.06f, 0.06f);
                    if (k > 0) Segment(previous, point, mound, 0.07f, cube);
                    previous = point;
                }

                // Out across the floor, in the vent's space, wiggling as it goes and thinning toward its end
                float edge = 0.85f * moundScale.x;
                Vector3 floorPoint = out1 * edge + Vector3.up * 0.03f;
                for (int k = 1; k <= 4; k++)
                {
                    Vector3 next = out1 * (edge + veinReach * k / 4f) + side * Random.Range(-0.5f, 0.5f) + Vector3.up * 0.03f;
                    Segment(floorPoint, next, transform, Mathf.Lerp(0.22f, 0.08f, k / 4f), cube);
                    if (k == 2)
                    {
                        Vector3 branch = next + (out1 + side * (Random.value < 0.5f ? -1f : 1f)).normalized * veinReach * 0.4f;
                        Segment(next, branch, transform, 0.09f, cube);
                    }
                    floorPoint = next;
                }
            }
        }

        /// <summary>One straight piece of vein: a thin glowing bar from a to b, under parent.</summary>
        void Segment(Vector3 a, Vector3 b, Transform parent, float width, Mesh cube)
        {
            Vector3 along = b - a;
            if (along.sqrMagnitude < 0.0001f) return;
            var piece = new GameObject("Vein");
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = (a + b) * 0.5f;
            piece.transform.localRotation = Quaternion.LookRotation(along);
            piece.transform.localScale = new Vector3(width, width * 0.6f, along.magnitude + width * 0.5f);
            piece.AddComponent<MeshFilter>().sharedMesh = cube;
            var drawn = piece.AddComponent<MeshRenderer>();
            drawn.sharedMaterial = veinMaterial;
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            veinParts.Add(drawn);
        }

        public void Begin(CoreWardenAI owner)
        {
            queen = owner;
            PixelFx.Burst(transform.position + Vector3.up * 0.3f, energyDark, energy, 16, 5f, 0.45f, 0.16f);
            Sfx.At(Sound.TunnelerErupt, transform.position, 0.6f, 1.3f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            timer -= dt;
            switch (state)
            {
                case State.Rising:
                    if (timer <= 0f) state = State.Dormant;
                    break;
                case State.Charging:
                    if (Time.time >= nextSpark)
                    {
                        float progress = 1f - Mathf.Clamp01(timer / chargeTime);
                        nextSpark = Time.time + Mathf.Lerp(0.12f, 0.04f, progress);
                        Vector2 lean = Random.insideUnitCircle * 0.4f;
                        PixelFx.Mote(Top, new Vector3(lean.x, Random.Range(3f, 6f), lean.y), Random.value < 0.6f ? energy : Palette.White, Random.Range(0.1f, 0.18f), 0.5f);
                    }
                    break;
                case State.Spent:
                    if (timer <= 0f)
                    {
                        state = State.Dormant;
                        PixelFx.Burst(Top, energyDark, energy, 8, 3f, 0.4f, 0.12f);
                    }
                    break;
            }
            Animate();
        }

        /// <summary>The Core Warden picks this vent for a surge: it lights up and pulls in power for this long.</summary>
        public void StartCharging(float seconds)
        {
            state = State.Charging;
            chargeTime = Mathf.Max(0.1f, seconds);
            timer = chargeTime;
            PixelFx.Geyser(Top, energy, Palette.White, 18, 7f, 0.6f, 0.2f, 0.3f);
            PixelFx.Ring(transform.position, 2.2f, energy, 18, 0.35f, 0.2f);
            Sfx.At(Sound.VentHiss, Top, 1f, 0.8f);
        }

        /// <summary>The surge went off (or was called off): back to smoldering.</summary>
        public void StopCharging()
        {
            if (state == State.Charging) state = State.Dormant;
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (state != State.Charging)
            {
                // Nothing in it to hit: a few dull sparks
                if (damage.Amount > 0f) PixelFx.Sparks(damage.Point, -damage.Direction, energyDark, 3, 3f, 0.2f);
                return;
            }
            Overload();
        }

        /// <summary>Shot mid-charge: the power it was pulling in blows back out of it.</summary>
        void Overload()
        {
            state = State.Spent;
            timer = spentTime;
            Vector3 top = Top;
            PixelFx.Flash(top, Palette.White, 2.6f, 0.1f);
            PixelFx.Geyser(top, energy, Palette.White, 40, 12f, 0.9f, 0.3f, 0.6f);
            PixelFx.Burst(top, energy, energyDark, 30, 9f, 0.6f, 0.2f);
            PixelFx.Ring(transform.position, 4f, Palette.White, 30, 0.3f, 0.24f);
            PixelFx.Ring(transform.position, 6f, energy, 36, 0.4f, 0.26f);
            ScreenShake.AddAt(top, 0.6f, 25f);
            Sfx.At(Sound.VentBurst, top, 1f, 0.8f);
            Sfx.At(Sound.TunnelerErupt, top, 0.8f, 1.2f);
            if (queen) queen.VentOverloaded(this);
        }

        /// <summary>Sinks back into the floor and goes, when the fight is over.</summary>
        public void Retire()
        {
            PixelFx.Burst(Top, energyDark, energy, 12, 4f, 0.4f, 0.14f);
            Destroy(gameObject);
        }

        /// <summary>The mound's size and the throat's glow, in steps like frames of animation.</summary>
        void Animate()
        {
            float size, glow;
            float t = Time.time + phase;
            switch (state)
            {
                case State.Rising:
                    size = 1f - Mathf.Clamp01(timer / RiseTime);
                    glow = 0.2f;
                    break;
                case State.Charging:
                    float progress = 1f - Mathf.Clamp01(timer / chargeTime);
                    size = 1f + 0.2f * progress + 0.05f * Mathf.Sin(t * Mathf.Lerp(12f, 36f, progress));
                    glow = (int)(t * Mathf.Lerp(6f, 16f, progress)) % 2 == 0 ? 1f : 0.6f;   // flickers bright
                    break;
                case State.Spent:
                    size = 0.7f;
                    glow = -1f;   // dark
                    break;
                default:
                    size = 1f + 0.03f * Mathf.Sin(t * 2f);
                    glow = 0.15f + 0.1f * Mathf.Sin(t * 2f);
                    break;
            }
            float steppedSize = Mathf.Round(size * 20f) / 20f;
            if (steppedSize != shownSize)
            {
                shownSize = steppedSize;
                float wide = 1f + Mathf.Max(0f, 1f - steppedSize) * 0.3f;
                mound.localScale = new Vector3(moundScale.x * wide, moundScale.y * Mathf.Max(0.05f, steppedSize), moundScale.z * wide);
            }
            float steppedGlow = Mathf.Round(glow * 5f) / 5f;
            if (steppedGlow != shownGlow)
            {
                shownGlow = steppedGlow;
                Color color = steppedGlow < 0f ? Color.black : Color.Lerp(calmGlow, chargedGlow, steppedGlow);
                if (throat)
                {
                    block.SetColor(EmissionColor, color);
                    throat.SetPropertyBlock(block);
                }
                if (glowLight) glowLight.intensity = steppedGlow < 0f ? 0f : brightest * Mathf.Lerp(0.15f, 1.6f, steppedGlow);
                if (veinBlock != null)
                {
                    // The veins glow with the vent, never fading below noticeable until it's spent
                    Color vein = steppedGlow < 0f ? new Color(0.02f, 0.06f, 0.03f) : Color.Lerp(veinGlow, chargedGlow * 1.3f, steppedGlow);
                    veinBlock.SetColor(EmissionColor, vein);
                    veinBlock.SetColor(BaseColor, steppedGlow < 0f ? new Color(0.08f, 0.12f, 0.08f) : energy);
                    foreach (Renderer part in veinParts) if (part) part.SetPropertyBlock(veinBlock);
                }
            }
        }
    }
}
