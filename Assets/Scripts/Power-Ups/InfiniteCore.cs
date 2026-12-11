using UnityEngine;
using UnityEngine.Events;

namespace HyperInfinite
{
    /// <summary>
    /// An INFINITE core lying on the ground, waiting to be picked up: INFINITE's answer to the HYPER core, in gold.
    /// A spinning low-poly crystal (a tall double point, so it reads differently from HYPER's) hovering over where
    /// it fell, with a beam of gold pixel squares rising off it, rings pulsing across the ground under it and a
    /// warm light. Walk into it to turn INFINITE on. It only waits so long: it blinks for its last few seconds,
    /// then breaks up and is gone.
    ///
    /// The crystal's mesh is built in code, once, and shared by every core. PowerUpDrops makes cores from the
    /// Infinite Core prefab.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class InfiniteCore : MonoBehaviour
    {
        [Tooltip("Seconds INFINITE lasts once this is picked up.")]
        [SerializeField, Min(1f)] float duration = 10f;
        [Tooltip("Seconds before it fades away if nobody picks it up.")]
        [SerializeField, Min(1f)] float lifetime = 8f;
        [Tooltip("It blinks for this many of its last seconds.")]
        [SerializeField, Min(0f)] float blinkFor = 2.5f;
        [Tooltip("How close the player must come to pick it up, in meters across the ground.")]
        [SerializeField, Min(0.2f)] float pickupRadius = 1.6f;
        [Tooltip("How high it hovers, in meters.")]
        [SerializeField, Min(0f)] float hover = 1.1f;
        [Tooltip("Degrees it turns each second.")]
        [SerializeField] float spin = 160f;
        [Tooltip("How high the beam of squares rises, in meters.")]
        [SerializeField, Min(0f)] float beamHeight = 7f;
        [Tooltip("Squares the beam sends up each second.")]
        [SerializeField, Min(0f)] float beamRate = 26f;

        public UnityEvent onPickedUp = new UnityEvent();
        public UnityEvent onFaded = new UnityEvent();

        const float Pitch = 1.25f;   // its chime and hum, a little higher than HYPER's, so the two can be told apart by ear

        static Mesh shape;
        GameObject player;
        MeshRenderer body;
        Light lamp;
        Vector3 ground;
        float born, owed, nextRing;
        int hum;

        void Awake()
        {
            GetComponent<MeshFilter>().sharedMesh = Shape();
            body = GetComponent<MeshRenderer>();
            var glow = new GameObject("Glow");
            glow.transform.SetParent(transform, false);
            lamp = glow.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = Palette.Yellow;
            lamp.range = 7f;
            lamp.intensity = 3f;
            lamp.shadows = LightShadows.None;
        }

        void Start()
        {
            ground = transform.position;
            born = Time.time;
            var controls = FindAnyObjectByType<PlayerControls>();
            if (controls) player = controls.gameObject;
            // It arrives with a flash and a ring, so it's noticed in the middle of a fight.
            PixelFx.Flash(ground + Vector3.up * hover, Palette.White, 1.2f, 0.08f);
            PixelFx.Ring(ground, 2.2f, Palette.Yellow, 24, 0.35f, 0.2f);
            PixelFx.Burst(ground + Vector3.up * hover, Palette.Yellow, Palette.Amber, 16, 4f, 0.4f, 0.12f);
            Sfx.At(Sound.CoreDrop, ground + Vector3.up * hover, 1f, Pitch);
            hum = Sfx.Loop(Sound.CoreHum, transform, 1f, Pitch);
        }

        void OnDestroy()
        {
            Sfx.Stop(hum);
        }

        /// <summary>Seconds left before it fades.</summary>
        public float TimeLeft => Mathf.Max(0f, lifetime - (Time.time - born));

        void Update()
        {
            float age = Time.time - born;
            if (age >= lifetime)
            {
                Fade();
                return;
            }

            // Pops up out of the kill, then hovers, bobbing and turning.
            float rise = 1f - (1f - Mathf.Clamp01(age / 0.35f)) * (1f - Mathf.Clamp01(age / 0.35f));
            transform.SetPositionAndRotation(ground + Vector3.up * (hover * rise + 0.12f * Mathf.Sin(age * 2.5f)),
                                             Quaternion.Euler(0f, age * spin, 0f));

            // The light breathes in steps; in its last seconds the core blinks.
            bool shown = age < lifetime - blinkFor || Mathf.Repeat(age * 6f, 1f) < 0.6f;
            body.enabled = lamp.enabled = shown;
            lamp.intensity = Mathf.Repeat(age * 2f, 1f) < 0.5f ? 3f : 2.4f;

            Beam(age);
            if (player && InReach()) PickUp();
        }

        /// <summary>A column of gold, amber and white squares rising off it, and rings pulsing out across the ground.</summary>
        void Beam(float age)
        {
            owed += beamRate * Time.deltaTime;
            float speed = beamHeight / 1.4f;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 jitter = Random.insideUnitCircle * 0.15f;
                Vector3 at = ground + new Vector3(jitter.x, Random.Range(0.3f, 1.4f), jitter.y);
                float pick = Random.value;
                Color color = pick < 0.5f ? Palette.Yellow : pick < 0.85f ? Palette.Amber : Palette.White;
                PixelFx.Mote(at, Vector3.up * speed, color, Random.Range(0.08f, 0.12f), 1.4f);
            }
            if (age >= nextRing)
            {
                nextRing = age + 0.7f;
                PixelFx.Ring(ground, 1.3f, Palette.Yellow, 14, 0.4f, 0.14f);
            }
        }

        bool InReach()
        {
            Vector3 offset = player.transform.position - ground;
            float up = offset.y;
            offset.y = 0f;
            return offset.sqrMagnitude <= pickupRadius * pickupRadius && up > -1.5f && up < 2.5f;
        }

        void PickUp()
        {
            InfiniteBuff.Give(player, duration);
            Vector3 middle = transform.position;
            PixelFx.Flash(middle, Palette.White, 1.6f, 0.1f);
            PixelFx.Burst(middle, Palette.Yellow, Palette.White, 30, 7f, 0.5f, 0.16f);
            PixelFx.Ring(ground, 3.5f, Palette.Amber, 30, 0.35f, 0.22f);
            onPickedUp.Invoke();
            Destroy(gameObject);
        }

        void Fade()
        {
            PixelFx.Burst(transform.position, Palette.Yellow, Palette.Steel, 14, 3f, 0.4f, 0.1f);
            Sfx.At(Sound.CoreFade, transform.position, 1f, Pitch);
            onFaded.Invoke();
            Destroy(gameObject);
        }

        /// <summary>
        /// The crystal: a tall double point with an eight-sided middle, every face flat so it reads as low-poly like
        /// the HYPER core. About 1.2 meters tall. Built once and shared.
        /// </summary>
        static Mesh Shape()
        {
            if (shape) return shape;
            const int sides = 8;
            var top = new Vector3(0f, 0.62f, 0f);
            var bottom = new Vector3(0f, -0.62f, 0f);
            var middle = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                middle[i] = new Vector3(Mathf.Cos(a) * 0.28f, 0f, Mathf.Sin(a) * 0.28f);
            }

            var vertices = new Vector3[sides * 2 * 3];
            var triangles = new int[vertices.Length];
            int n = 0;
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                // Unity treats clockwise as the front; swap so the face points away from the middle.
                Vector3 center = (a + b + c) / 3f;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), center) < 0f) (b, c) = (c, b);
                vertices[n] = a; vertices[n + 1] = b; vertices[n + 2] = c;
                triangles[n] = n; triangles[n + 1] = n + 1; triangles[n + 2] = n + 2;
                n += 3;
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Face(top, middle[i], middle[j]);
                Face(middle[i], bottom, middle[j]);
            }

            shape = new Mesh { name = "Infinite Core", vertices = vertices, triangles = triangles };
            shape.RecalculateNormals();   // no shared corners, so every face is flat
            shape.RecalculateBounds();
            return shape;
        }
    }
}
