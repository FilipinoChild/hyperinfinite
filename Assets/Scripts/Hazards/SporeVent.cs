using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// HAZARD 5. Spore Vents: fleshy mounds in the hive floor that breathe out clouds of spores on a timer.
    ///
    /// HAZARD UNIQUE MECHANIC (5): the cloud does no harm, but you can't see through it. A vent rests, then
    /// swells and hisses for a moment (the warning), then bursts, and its cloud hangs over the ground around
    /// it for a few seconds. Stand in the cloud and the spores get in your eyes: the view fills with murk and
    /// drifting blotches and the cavern closes in to a few meters (SporeHaze), and it takes a couple of
    /// seconds after you're out for your eyes to clear. Everything that hunts you can still find you.
    ///
    /// A vent can be shut for a while: shoot it or bash it and it seals over, its cloud thinning at once.
    /// It grows open again later.
    ///
    /// The Spore Vent prefab has the mound, its glowing throat, its hitbox and its light wired up. Drop one
    /// anywhere on the floor.
    /// </summary>
    [DisallowMultipleComponent]
    public class SporeVent : MonoBehaviour, IDamageable
    {
        enum State { Resting, Swelling, Venting, Sealed }

        [Header("Wiring")]
        [Tooltip("The mound: it breathes, swells and bursts.")]
        [SerializeField] Transform mound;
        [Tooltip("The glowing throat in the top of the mound. It brightens as the vent swells.")]
        [SerializeField] Renderer throat;
        [Tooltip("Optional: a light that brightens with the throat.")]
        [SerializeField] Light glowLight;
        [Tooltip("What shots hit. Left on while sealed, so a sealed vent still blocks the way.")]
        [SerializeField] Collider hitbox;

        [Header("Timing")]
        [Tooltip("Seconds it rests between clouds: somewhere between these two, picked afresh each time.")]
        [SerializeField] Vector2 restTime = new Vector2(8f, 13f);
        [Tooltip("Seconds of swelling and hissing before it bursts. This is the warning.")]
        [SerializeField, Min(0f)] float warningTime = 1.3f;
        [Tooltip("Seconds its cloud hangs in the air.")]
        [SerializeField, Min(0.5f)] float cloudTime = 6f;

        [Header("The cloud")]
        [Tooltip("How far the cloud reaches across the ground, in meters.")]
        [SerializeField, Min(1f)] float cloudRadius = 5f;
        [Tooltip("How high the cloud reaches, in meters. Jump or stand above it and your eyes stay clear.")]
        [SerializeField, Min(1f)] float cloudHeight = 3.2f;

        [Header("Sealed by a hit")]
        [Tooltip("Seconds a vent stays shut after it's shot or bashed.")]
        [SerializeField, Min(0f)] float sealTime = 14f;

        [Header("Look")]
        [SerializeField] Color spore = new Color(0.76f, 0.82f, 0.25f);
        [SerializeField] Color sporeDark = new Color(0.36f, 0.45f, 0.14f);
        [SerializeField] Color flesh = new Color(0.42f, 0.16f, 0.36f);
        [Tooltip("The throat's glow at rest, and just before it bursts.")]
        [SerializeField, ColorUsage(false, true)] Color calmGlow = new Color(0.2f, 0.26f, 0.05f);
        [SerializeField, ColorUsage(false, true)] Color angryGlow = new Color(1.9f, 2.2f, 0.4f);

        const float PuffEvery = 0.4f;     // seconds between the puffs that keep a cloud thick
        const float GrowTime = 0.9f;      // seconds a cloud takes to spread to its full reach
        const int Steps = 5;              // sizes the mound steps through, like frames of animation
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        // The player, found once and shared by every vent
        static Transform player;

        State state = State.Resting;
        Vector3 moundScale = Vector3.one;
        MaterialPropertyBlock block;
        float timer, puffTimer, phase, brightest;
        float shownSize = -1f, shownGlow = -1f;

        /// <summary>True while its cloud hangs in the air.</summary>
        public bool IsVenting => state == State.Venting;
        public bool IsSealed => state == State.Sealed;
        public float CloudRadius => cloudRadius;

        void Awake()
        {
            if (!mound) mound = transform.childCount > 0 ? transform.GetChild(0) : transform;
            if (!hitbox) hitbox = GetComponentInChildren<Collider>();
            NavMeshBlock.Add(hitbox);   // enemies walk round the mound, and none comes up inside it
            moundScale = mound.localScale;
            block = new MaterialPropertyBlock();
            if (glowLight) brightest = glowLight.intensity;
            phase = Random.value * 10f;
            // Each vent starts somewhere in its rest, so a field of them never bursts in unison
            timer = Random.Range(restTime.x * 0.3f, Mathf.Max(restTime.x, restTime.y));
        }

        void Update()
        {
            float dt = Time.deltaTime;
            timer -= dt;
            switch (state)
            {
                case State.Resting:
                    if (timer <= 0f) StartSwelling();
                    break;
                case State.Swelling:
                    Swell(dt);
                    if (timer <= 0f) Burst();
                    break;
                case State.Venting:
                    Vent(dt);
                    if (timer <= 0f) Rest();
                    break;
                default:
                    if (timer <= 0f) Reopen();
                    break;
            }
            Animate();
        }

        void Rest()
        {
            state = State.Resting;
            timer = Random.Range(Mathf.Min(restTime.x, restTime.y), Mathf.Max(restTime.x, restTime.y));
        }

        void StartSwelling()
        {
            state = State.Swelling;
            timer = warningTime;
            puffTimer = 0f;
            Sfx.At(Sound.VentHiss, transform.position);
        }

        /// <summary>The warning: wisps of spores leak out of the throat, faster and faster.</summary>
        void Swell(float dt)
        {
            puffTimer -= dt;
            if (puffTimer > 0f) return;
            float progress = warningTime > 0f ? 1f - Mathf.Clamp01(timer / warningTime) : 1f;
            puffTimer = Mathf.Lerp(0.16f, 0.05f, progress);
            Vector2 lean = Random.insideUnitCircle * 0.5f;
            PixelFx.Mote(Top(), new Vector3(lean.x, Random.Range(1.5f, 3f), lean.y), Random.value < 0.7f ? spore : sporeDark, Random.Range(0.08f, 0.14f), 0.7f);
        }

        void Burst()
        {
            state = State.Venting;
            timer = cloudTime;
            puffTimer = 0f;
            Vector3 top = Top();
            PixelFx.Geyser(top, spore, sporeDark, 26, 8f, 0.9f, 0.24f, 0.55f);
            PixelFx.Ring(transform.position, cloudRadius, spore, 30, 0.5f, 0.22f);   // how far the cloud will reach
            PixelFx.Flash(top, Color.white, 0.9f, 0.06f);
            ScreenShake.AddAt(transform.position, 0.3f, 12f);
            Sfx.At(Sound.VentBurst, top);
        }

        /// <summary>Keeps the cloud thick, and gets in the eyes of a player standing in it.</summary>
        void Vent(float dt)
        {
            float spread = Mathf.Clamp01((cloudTime - timer) / GrowTime);
            float reach = cloudRadius * Mathf.Lerp(0.35f, 1f, spread);
            puffTimer -= dt;
            if (puffTimer <= 0f)
            {
                puffTimer = PuffEvery;
                // Thinner in its last moments, so it can be seen to be going
                int count = timer < 1.2f ? 7 : 15;
                PixelFx.Cloud(transform.position + Vector3.up * 0.3f, reach, spore, sporeDark, count, 2.2f, 0.34f, cloudHeight / Mathf.Max(reach, 0.01f));
                Vector2 lean = Random.insideUnitCircle * 0.6f;
                PixelFx.Mote(Top(), new Vector3(lean.x, Random.Range(2f, 4f), lean.y), spore, 0.14f, 0.8f);
            }

            if (!player)
            {
                var controls = FindAnyObjectByType<PlayerControls>();
                if (!controls) return;
                player = controls.transform;
            }
            Vector3 offset = player.position - transform.position;
            float up = offset.y;
            offset.y = 0f;
            if (offset.sqrMagnitude <= reach * reach && up > -1.5f && up < cloudHeight) SporeHaze.Breathe(spore);
        }

        /// <summary>Shot or bashed: it seals over for a while, and its cloud thins at once.</summary>
        public void TakeDamage(DamageInfo damage)
        {
            if (state == State.Sealed || sealTime <= 0f) return;
            state = State.Sealed;
            timer = sealTime;
            Vector3 top = Top();
            PixelFx.Burst(top, flesh, sporeDark, 18, 6f, 0.5f, 0.16f);
            PixelFx.Ring(transform.position, 1.6f, flesh, 14, 0.25f, 0.18f);
            Sfx.At(Sound.VentSeal, top);
        }

        void Reopen()
        {
            PixelFx.Burst(Top(), sporeDark, flesh, 10, 4f, 0.4f, 0.14f);
            Rest();
        }

        Vector3 Top() => mound.position + Vector3.up * (1.1f * moundScale.y);

        /// <summary>
        /// The mound's size and the throat's glow for the moment, each in a few steps like frames of
        /// animation, and only touched when they move to the next step.
        /// </summary>
        void Animate()
        {
            float size, glow;
            float t = Time.time + phase;
            switch (state)
            {
                case State.Swelling:
                    float progress = warningTime > 0f ? 1f - Mathf.Clamp01(timer / warningTime) : 1f;
                    size = 1f + 0.26f * progress + 0.04f * Mathf.Sin(t * Mathf.Lerp(14f, 34f, progress));
                    glow = Mathf.Lerp(0.15f, 1f, progress);
                    break;
                case State.Venting:
                    float since = cloudTime - timer;
                    size = since < 0.12f ? 0.74f : 1f + 0.05f * Mathf.Sin(t * 9f);   // it slumps as it bursts, then shudders
                    glow = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(since / cloudTime));
                    break;
                case State.Sealed:
                    size = 0.6f;
                    glow = -1f;   // dark
                    break;
                default:
                    size = 1f + 0.035f * Mathf.Sin(t * 2.2f);
                    glow = 0.1f * (0.5f + 0.5f * Mathf.Sin(t * 2.2f));
                    break;
            }

            float steppedSize = Mathf.Round(size * Steps * 4f) / (Steps * 4f);
            if (steppedSize != shownSize)
            {
                shownSize = steppedSize;
                // What it loses in height it gains in width, like a bag of something wet
                float wide = 1f + (1f - steppedSize) * 0.45f;
                mound.localScale = new Vector3(moundScale.x * wide, moundScale.y * steppedSize, moundScale.z * wide);
            }
            float steppedGlow = Mathf.Round(glow * Steps) / Steps;
            if (steppedGlow != shownGlow)
            {
                shownGlow = steppedGlow;
                Color color = steppedGlow < 0f ? Color.black : Color.Lerp(calmGlow, angryGlow, steppedGlow);
                if (throat)
                {
                    block.SetColor(EmissionColor, color);
                    throat.SetPropertyBlock(block);
                }
                if (glowLight) glowLight.intensity = steppedGlow < 0f ? 0f : brightest * Mathf.Lerp(0.3f, 1f, steppedGlow);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            player = null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.76f, 0.82f, 0.25f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, cloudRadius);
        }
    }
}
