using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

namespace HyperInfinite
{
    /// <summary>
    /// The way down to the next level: a hole broken open in the ground, glowing from below, with shards of
    /// rock thrown up around its rim and cracks running out from it. LevelFlow opens one where a level's boss
    /// fell. Walk into it and onEntered is sent; LevelFlow does the rest.
    ///
    /// It's built in code when it opens, as one flat-colored low-poly mesh (no textures, no assets to wire up):
    /// HiveBreach.Open(where, color). It breaks open with a burst and a shake, then glows: a light that breathes
    /// in steps, squares of light rising out of it and rings pulsing across the ground, so it can be found from
    /// across the arena.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class HiveBreach : MonoBehaviour
    {
        const float Radius = 2.4f;            // the hole's, in meters
        const float OpenTime = 0.5f;          // seconds it takes to break open
        const float RingEvery = 0.9f, MoteRate = 16f;
        static readonly Color Pit = new Color(0.015f, 0.008f, 0.02f);
        static readonly Color Rock = new Color(0.2f, 0.11f, 0.13f);

        /// <summary>The player has walked into it.</summary>
        public UnityEvent onEntered = new UnityEvent();

        Color glow = new Color(0.36f, 0.9f, 0.46f);
        Transform player;
        Light lamp;
        Material material;
        Mesh mesh;
        float openedAt, nextRing, owed;
        int hum;
        bool entered;

        /// <summary>Breaks the ground open at <paramref name="where"/>, glowing in <paramref name="color"/>.</summary>
        public static HiveBreach Open(Vector3 where, Color color)
        {
            var go = new GameObject("Hive Breach");
            go.transform.position = where;
            var breach = go.AddComponent<HiveBreach>();
            breach.glow = color;
            breach.Build();
            return breach;
        }

        void Build()
        {
            Shader shader = Shader.Find("Sprites/Default");   // flat colors straight from the mesh; every build has it
            if (shader)
            {
                material = new Material(shader) { name = "Hive Breach" };
                mesh = Shape(glow);
                GetComponent<MeshFilter>().sharedMesh = mesh;
                var meshRenderer = GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }

            var lampObject = new GameObject("Glow");
            lampObject.transform.SetParent(transform, false);
            lampObject.transform.localPosition = Vector3.up * 1.2f;
            lamp = lampObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = glow;
            lamp.range = 14f;
            lamp.intensity = 6f;
            lamp.shadows = LightShadows.None;

            var controls = FindAnyObjectByType<PlayerControls>();
            if (controls) player = controls.transform;
            openedAt = Time.time;

            // It breaks open: rock thrown up, a shockwave and a jolt
            Vector3 ground = transform.position;
            PixelFx.Geyser(ground, Rock, Color.Lerp(Rock, Color.black, 0.5f), 40, 11f, 0.9f, 0.32f, 0.7f);
            PixelFx.Burst(ground + Vector3.up * 0.6f, glow, Color.white, 30, 8f, 0.6f, 0.2f);
            PixelFx.Ring(ground, Radius * 3f, glow, 40, 0.45f, 0.3f);
            PixelFx.Ring(ground, Radius * 2f, Color.white, 30, 0.3f, 0.24f);
            PixelFx.Flash(ground + Vector3.up, Color.white, 3f, 0.08f);
            ScreenShake.Add(0.9f);
            Sfx.At(Sound.BreachOpen, ground);
            hum = Sfx.Loop(Sound.BreachHum, transform);
            transform.localScale = Vector3.one * 0.25f;
        }

        void OnDestroy()
        {
            Sfx.Stop(hum);
            if (material) Destroy(material);
            if (mesh) Destroy(mesh);
        }

        void Update()
        {
            float age = Time.time - openedAt;
            // Opening: four sizes, like four frames of animation
            float open = Mathf.Clamp01(age / OpenTime);
            float scale = Mathf.Max(0.25f, Mathf.Ceil(open * 4f) / 4f);
            if (transform.localScale.x != scale) transform.localScale = Vector3.one * scale;

            // The light breathes in steps
            lamp.intensity = Mathf.Repeat(age * 1.4f, 1f) < 0.5f ? 6f : 4.6f;

            // Squares of light rise out of it, and rings pulse out across the ground
            Vector3 ground = transform.position;
            owed += MoteRate * Time.deltaTime;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 spot = Random.insideUnitCircle * (Radius * 0.6f);
                float pick = Random.value;
                PixelFx.Mote(ground + new Vector3(spot.x, 0.1f, spot.y), Vector3.up * Random.Range(3.5f, 6.5f),
                             pick < 0.6f ? glow : pick < 0.9f ? Color.Lerp(glow, Color.white, 0.6f) : Color.white, Random.Range(0.1f, 0.18f), 1.6f);
            }
            if (age >= nextRing)
            {
                nextRing = age + RingEvery;
                PixelFx.Ring(ground, Radius * 1.5f, glow, 18, 0.45f, 0.16f);
            }

            if (entered || !player || open < 1f) return;
            Vector3 offset = player.position - ground;
            float up = offset.y;
            offset.y = 0f;
            if (offset.sqrMagnitude > Radius * Radius * 0.6f || up < -1.5f || up > 2.5f) return;
            entered = true;
            PixelFx.Ring(ground, Radius * 2f, Color.white, 30, 0.3f, 0.24f);
            onEntered.Invoke();
        }

        /// <summary>
        /// The hole, its glow, the shards round its rim and the cracks running out, as flat-colored faces. The
        /// glow is two bright discs inside the dark one, so it steps from black to light like a pixel gradient.
        /// </summary>
        static Mesh Shape(Color glow)
        {
            var vertices = new List<Vector3>(256);
            var colors = new List<Color>(256);
            var triangles = new List<int>(256);
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;   // a mesh's colors aren't converted for us
            void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                color.a = 1f;
                if (linear) color = color.linear;
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
                triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + 2);
            }
            Vector3 On(float angle, float radius, float height) => new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            void Disc(float radius, float height, int sides, Color color, float jag)
            {
                var random = new System.Random(sides * 31 + (int)(radius * 100f));
                float first = radius * (1f + jag * ((float)random.NextDouble() - 0.5f)), last = first;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    float next = i == sides - 1 ? first : radius * (1f + jag * ((float)random.NextDouble() - 0.5f));
                    Face(new Vector3(0f, height, 0f), On(b, next, height), On(a, last, height), color);
                    last = next;
                }
            }

            Disc(Radius, 0.04f, 14, Pit, 0.22f);                                       // the hole
            Disc(Radius * 0.66f, 0.05f, 11, Color.Lerp(glow, Color.black, 0.45f), 0.3f);  // light from below...
            Disc(Radius * 0.36f, 0.06f, 8, Color.Lerp(glow, Color.white, 0.35f), 0.3f);   // ...brightest in the middle

            // Shards of rock thrown up round the rim, leaning outward, each face its own shade
            var rng = new System.Random(20261204);
            const int Shards = 11;
            for (int i = 0; i < Shards; i++)
            {
                float a = (i + 0.2f * (float)rng.NextDouble()) * Mathf.PI * 2f / Shards;
                float half = Mathf.PI / Shards * (0.55f + 0.3f * (float)rng.NextDouble());
                float height = 0.5f + 0.9f * (float)rng.NextDouble();
                Vector3 left = On(a - half, Radius * 0.96f, 0f), right = On(a + half, Radius * 0.96f, 0f);
                Vector3 back = On(a, Radius * (1.3f + 0.2f * (float)rng.NextDouble()), 0f);
                Vector3 tip = On(a, Radius * 1.12f, height);
                float shade = 0.75f + 0.5f * (float)rng.NextDouble();
                Face(left, right, tip, Rock * (0.55f * shade));     // the face toward the hole, in shadow
                Face(right, back, tip, Rock * (1.15f * shade));
                Face(back, left, tip, Rock * (0.85f * shade));
            }

            // Cracks running out across the ground
            const int Cracks = 7;
            for (int i = 0; i < Cracks; i++)
            {
                float a = (i + 0.5f + 0.4f * ((float)rng.NextDouble() - 0.5f)) * Mathf.PI * 2f / Cracks;
                float length = Radius * (1.7f + 0.9f * (float)rng.NextDouble());
                float bend = 0.25f * ((float)rng.NextDouble() - 0.5f);
                Vector3 start = On(a, Radius * 1.02f, 0.035f), elbow = On(a + bend, length * 0.6f, 0.035f), end = On(a + bend * 2.2f, length, 0.035f);
                Vector3 side = On(a + Mathf.PI * 0.5f, 0.16f, 0f);
                Face(start - side, start + side, elbow, Pit);
                Face(elbow - side * 0.6f, elbow + side * 0.6f, end, Pit);
                Face(start + side, elbow + side * 0.6f, elbow - side * 0.6f, Pit);
            }

            var shape = new Mesh { name = "Hive Breach" };
            shape.SetVertices(vertices);
            shape.SetColors(colors);
            shape.SetTriangles(triangles, 0);
            shape.RecalculateBounds();
            return shape;
        }
    }
}
