using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace HyperInfinite
{
    /// <summary>
    /// Minor Silk Barrens hazard: a harmless-looking glowing crack that briefly spits embers.
    /// A long warning and a tiny hit area make it easy to sidestep. At most one 5-HP hit per flare.
    /// No physics collider, no gameplay objects blocked, and no additional art/audio dependencies.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CinderFissure : MonoBehaviour
    {
        enum Phase { Rest, Warning, Flare }

        [Header("Minor environmental hazard")]
        [SerializeField, Min(0f)] float damage = 5f;
        [SerializeField, Min(0.1f)] float damageRadius = 0.85f;
        [SerializeField, Min(0.1f)] float restSeconds = 8f;
        [SerializeField, Min(0.2f)] float warningSeconds = 1.25f;
        [SerializeField, Min(0.1f)] float flareSeconds = 0.65f;

        [Header("Appearance")]
        [SerializeField] Color stone = new Color(0.14f, 0.06f, 0.055f, 1f);
        [SerializeField] Color ember = new Color(0.95f, 0.29f, 0.06f, 1f);
        [SerializeField] Color flare = new Color(1f, 0.72f, 0.18f, 1f);

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Vector2[] CrackPath =
        {
            new Vector2(-1.10f, -0.06f), new Vector2(-0.65f, 0.12f),
            new Vector2(-0.21f, -0.10f), new Vector2(0.17f, 0.10f),
            new Vector2(0.62f, -0.09f), new Vector2(1.07f, 0.07f)
        };

        Material sharedVisualMaterial;
        Mesh outlineMesh, coreMesh;
        MeshRenderer outlineRenderer, coreRenderer;
        MaterialPropertyBlock block;
        PlayerControls player;
        Health playerHealth;
        Phase phase;
        float remaining, moteTimer;
        bool hitThisFlare;

        void Awake()
        {
            BuildVisuals();
            phase = Phase.Rest;
            remaining = Random.Range(2f, 4f); // not a trap that attacks instantly on spawn
        }

        void Start()
        {
            // Place the crack on walkable ground when possible, even if the arena floor moved.
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - transform.position.y) < 1.2f)
                transform.position = hit.position;
        }

        void Update()
        {
            if (LevelFlow.Leaving) return;
            remaining -= Time.deltaTime;
            switch (phase)
            {
                case Phase.Rest:
                    if (remaining <= 0f) StartWarning();
                    break;
                case Phase.Warning:
                    moteTimer -= Time.deltaTime;
                    if (moteTimer <= 0f)
                    {
                        moteTimer = 0.23f;
                        Vector3 p = transform.position + Vector3.up * 0.12f;
                        PixelFx.Mote(p + new Vector3(Random.Range(-0.8f, 0.8f), 0f, Random.Range(-0.2f, 0.2f)),
                            Vector3.up * Random.Range(0.55f, 1.2f), ember, 0.09f, 0.65f);
                    }
                    if (remaining <= 0f) StartFlare();
                    break;
                case Phase.Flare:
                    TryMinorHit();
                    if (remaining <= 0f) EndFlare();
                    break;
            }
        }

        void StartWarning()
        {
            phase = Phase.Warning;
            remaining = warningSeconds;
            moteTimer = 0f;
            Paint(coreRenderer, ember);
            PixelFx.Ring(transform.position, damageRadius, ember, 12, 0.45f, 0.12f);
        }

        void StartFlare()
        {
            phase = Phase.Flare;
            remaining = flareSeconds;
            hitThisFlare = false;
            Paint(coreRenderer, flare);
            Vector3 p = transform.position + Vector3.up * 0.1f;
            PixelFx.Sparks(p, Vector3.up, ember, 12, 2.2f, 0.45f);
            PixelFx.Ring(transform.position, damageRadius, flare, 14, 0.3f, 0.11f);
            TryMinorHit();
        }

        void TryMinorHit()
        {
            if (hitThisFlare || damage <= 0f) return;
            if (!player)
            {
                player = FindAnyObjectByType<PlayerControls>();
                if (!player) return;
                playerHealth = player.GetComponent<Health>();
                if (!playerHealth) playerHealth = player.GetComponentInParent<Health>();
            }
            if (!playerHealth || playerHealth.IsDead) return;
            Vector3 difference = player.transform.position - transform.position;
            if (difference.y < -0.6f || difference.y > 1.5f) return; // jumping clears the sparks
            difference.y = 0f;
            if (difference.sqrMagnitude > damageRadius * damageRadius) return;
            hitThisFlare = true;
            playerHealth.TakeDamage(new DamageInfo
            {
                Amount = damage,
                Kind = DamageKind.Hazard,
                Point = transform.position,
                Direction = Vector3.up,
                Distance = 0f,
                Hits = 1,
                Source = gameObject
            });
        }

        void EndFlare()
        {
            phase = Phase.Rest;
            remaining = restSeconds + Random.Range(-0.7f, 0.7f);
            Paint(coreRenderer, ember * 0.3f);
        }

        void BuildVisuals()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader) { Debug.LogWarning("CinderFissure: no suitable visual shader found.", this); return; }
            sharedVisualMaterial = new Material(shader) { name = "Cinder Fissure (Runtime)" };
            block = new MaterialPropertyBlock();
            outlineMesh = MakeStrip(0.25f, 0.035f);
            coreMesh = MakeStrip(0.105f, 0.041f);
            outlineRenderer = MakeVisual("Dark Crack", outlineMesh);
            coreRenderer = MakeVisual("Embers", coreMesh);
            Paint(outlineRenderer, stone);
            Paint(coreRenderer, ember * 0.3f);
        }

        MeshRenderer MakeVisual(string label, Mesh mesh)
        {
            GameObject part = new GameObject(label);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sharedVisualMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        static Mesh MakeStrip(float halfWidth, float height)
        {
            int segments = CrackPath.Length - 1;
            Vector3[] vertices = new Vector3[segments * 4];
            int[] triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                Vector2 a = CrackPath[i];
                Vector2 b = CrackPath[i + 1];
                Vector2 axis = (b - a).normalized;
                Vector2 side = new Vector2(-axis.y, axis.x) * halfWidth;
                int v = i * 4;
                vertices[v] = new Vector3(a.x - side.x, height, a.y - side.y);
                vertices[v + 1] = new Vector3(a.x + side.x, height, a.y + side.y);
                vertices[v + 2] = new Vector3(b.x - side.x, height, b.y - side.y);
                vertices[v + 3] = new Vector3(b.x + side.x, height, b.y + side.y);
                // Face upward so the crack remains visible on the ground.
                int t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
            }
            Mesh mesh = new Mesh { name = "Small Jagged Fissure" };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void Paint(MeshRenderer renderer, Color color)
        {
            if (!renderer) return;
            renderer.GetPropertyBlock(block);
            block.SetColor(BaseColor, color);
            block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(block);
        }

        void OnDestroy()
        {
            if (outlineMesh) Destroy(outlineMesh);
            if (coreMesh) Destroy(coreMesh);
            if (sharedVisualMaterial) Destroy(sharedVisualMaterial);
        }
    }
}
