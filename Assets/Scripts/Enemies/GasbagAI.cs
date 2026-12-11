using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// ENEMY 7. The Gasbag: a slow, swollen Arachturn that bursts with immense force.
    ///
    /// ENEMY UNIQUE MECHANIC (7): it's a walking bomb, for both sides. It waddles toward you, gurgling so you can
    /// hear it coming, and once it's close it stops, swells up and flashes for about a second, then bursts, hurting
    /// and throwing everything nearby, other Arachturns included. Kill it before it gets close and it bursts right
    /// where it stands: a Gasbag in the middle of a pack is a bomb you can set off with one blast, and Arachturns
    /// take double damage from it. A burst that catches another Gasbag sets that one off too, so they chain.
    ///
    /// It needs a NavMeshAgent and Health on the same object; the Gasbag prefab has them, with the sprite's holder
    /// (a FaceCamera) and its hitbox. Put the prefab in a row of the wave spawner's More Enemies and it joins the waves.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(Health))]
    public class GasbagAI : MonoBehaviour
    {
        enum State { Waddling, Swelling, Burst }

        // The gas inside it, picked from its sprite's own palette (lime sacs, olive shadows, pale shine),
        // and the color its warning flashes
        static readonly Color Gas = new Color(0.72f, 0.87f, 0.10f), DarkGas = new Color(0.33f, 0.47f, 0.06f);
        static readonly Color PaleGas = new Color(0.88f, 0.96f, 0.45f);
        static readonly Color WarningTint = new Color(1f, 0.35f, 0.2f);

        [Header("Waddling")]
        [Tooltip("Seconds between path updates.")]
        [SerializeField, Min(0.05f)] float repathInterval = 0.3f;
        [Tooltip("It stops and starts to swell once it's this close to the player, in meters.")]
        [SerializeField, Min(0.5f)] float triggerRange = 3.2f;

        [Header("Bursting")]
        [Tooltip("Seconds it swells before it bursts. This is your chance to get away, or to shoot it first.")]
        [SerializeField, Min(0.1f)] float fuseTime = 1.1f;
        [Tooltip("Everything within this many meters is caught in the burst.")]
        [SerializeField, Min(0.5f)] float blastRadius = 5f;
        [Tooltip("Damage right at the middle of the burst. It falls off toward the edge.")]
        [SerializeField, Min(0f)] float blastDamage = 45f;
        [Tooltip("Share of the damage still done at the very edge of the burst.")]
        [SerializeField, Range(0f, 1f)] float edgeDamage = 0.35f;
        [Tooltip("Arachturns caught in it take this many times more, so it's a bomb worth setting off.")]
        [SerializeField, Min(0f)] float enemyMultiplier = 2f;
        [Tooltip("How hard the burst throws the player away from it, in meters per second.")]
        [SerializeField, Min(0f)] float knockback = 10f;
        [Tooltip("How fast the burst throws the player into the air, in meters per second.")]
        [SerializeField, Min(0f)] float launch = 6f;
        [Tooltip("How much bigger it gets as it swells: 0.6 is 60%.")]
        [SerializeField, Range(0f, 1.5f)] float swellSize = 0.6f;

        [Header("The plume it leaves")]
        [Tooltip("Seconds its gas cloud hangs over the spot after it bursts.")]
        [SerializeField, Min(0f)] float plumeTime = 5f;
        [Tooltip("How far the gas cloud reaches across the ground, in meters.")]
        [SerializeField, Min(0.5f)] float plumeRadius = 3.5f;
        [Tooltip("How high the gas cloud reaches, in meters.")]
        [SerializeField, Min(0.5f)] float plumeHeight = 2.8f;
        [Tooltip("Damage to a player standing in the gas, every half second.")]
        [SerializeField, Min(0f)] float plumeDamage = 3f;

        readonly Collider[] caught = new Collider[64];
        readonly HashSet<IDamageable> seen = new HashSet<IDamageable>();
        readonly List<IDamageable> targets = new List<IDamageable>(16);
        readonly List<Vector3> points = new List<Vector3>(16);
        readonly List<bool> isPlayer = new List<bool>(16);

        NavMeshAgent agent;
        Health health;
        FaceCamera sprite;
        Transform player;
        PlayerMotor playerMotor;
        State state = State.Waddling;
        Vector3 restScale;
        float fuse, repathTimer, nextMote, nextGurgle;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            sprite = GetComponentInChildren<FaceCamera>();
            restScale = transform.localScale;
        }

        void OnEnable()  { health.onDied.AddListener(OnDied); }
        void OnDisable() { health.onDied.RemoveListener(OnDied); }

        void Start()
        {
            PlayerControls controls = FindAnyObjectByType<PlayerControls>();
            if (!controls)
            {
                Debug.LogWarning("GasbagAI: no player found in the scene.", this);
                enabled = false;
                return;
            }
            player = controls.transform;
            playerMotor = controls.GetComponent<PlayerMotor>();
            nextGurgle = Time.time + Random.Range(0.3f, 2f);   // a pack doesn't gurgle in unison
        }

        void Update()
        {
            if (state == State.Burst || !player) return;
            float dt = Time.deltaTime;

            if (state == State.Waddling)
            {
                repathTimer -= dt;
                if (repathTimer <= 0f)
                {
                    repathTimer = repathInterval;
                    if (agent.isOnNavMesh) agent.SetDestination(player.position);
                }
                if (Time.time >= nextGurgle)
                {
                    nextGurgle = Time.time + Random.Range(1.6f, 3.2f);
                    Sfx.At(Sound.GasbagGurgle, transform.position + Vector3.up * 0.8f);
                }
                if (FlatDistanceToPlayer() <= triggerRange) StartSwelling();
                return;
            }

            // Swelling: it puffs up, flashes faster and faster, and leaks gas until the fuse runs out
            fuse -= dt;
            float progress = 1f - Mathf.Clamp01(fuse / fuseTime);
            transform.localScale = restScale * (1f + swellSize * progress * progress);
            bool flashOn = Mathf.Repeat(Time.time * Mathf.Lerp(4f, 16f, progress), 1f) < 0.5f;
            if (sprite) sprite.Tint = flashOn ? WarningTint : Color.white;
            if (Time.time >= nextMote)
            {
                nextMote = Time.time + 0.04f;
                Vector3 at = transform.position + Vector3.up * Random.Range(0.6f, 1.8f) + Random.insideUnitSphere * 0.5f;
                PixelFx.Mote(at, Vector3.up * 1.2f, Random.value < 0.6f ? Gas : DarkGas, Random.Range(0.08f, 0.13f), 0.6f);
            }
            ScreenShake.AddAt(transform.position, 0.04f * progress, 10f);
            if (fuse <= 0f) Burst();
        }

        void StartSwelling()
        {
            state = State.Swelling;
            fuse = fuseTime;
            if (agent.isOnNavMesh) agent.isStopped = true;   // plant its feet
            Sfx.At(Sound.GasbagSwell, transform.position + Vector3.up * 0.8f);
        }

        /// <summary>Killed before it could burst on its own: it bursts right where it stands.</summary>
        void OnDied()
        {
            if (state != State.Burst) Burst();
        }

        /// <summary>
        /// The burst: everything within reach is hurt (less toward the edge), Arachturns twice as much, and the
        /// player is thrown away and up. Then it's gone.
        /// </summary>
        void Burst()
        {
            if (state == State.Burst) return;
            state = State.Burst;
            Vector3 center = transform.position + Vector3.up * 0.8f;

            // Find everything first, then hurt it, so a Gasbag set off by this one can't upset the list part way through
            seen.Clear();
            targets.Clear();
            points.Clear();
            isPlayer.Clear();
            int count = Physics.OverlapSphereNonAlloc(center, blastRadius, caught, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = caught[i];
                if (!c || c.transform.IsChildOf(transform)) continue;
                IDamageable target = c.GetComponentInParent<IDamageable>();
                if (target == null || !seen.Add(target)) continue;
                targets.Add(target);
                points.Add(c.bounds.ClosestPoint(center));
                isPlayer.Add(c.GetComponentInParent<PlayerControls>() != null);
            }

            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i] is Object alive && !alive) continue;   // gone since it was found
                float distance = Vector3.Distance(center, points[i]);
                float share = Mathf.Lerp(1f, edgeDamage, Mathf.Clamp01(distance / blastRadius));
                targets[i].TakeDamage(new DamageInfo
                {
                    Amount = blastDamage * share * (isPlayer[i] ? 1f : enemyMultiplier),
                    Kind = DamageKind.Burst,
                    Point = points[i],
                    Direction = (points[i] - center).normalized,
                    Distance = distance,
                    Hits = 1,
                    Source = gameObject,
                });
                if (isPlayer[i] && playerMotor)
                {
                    Vector3 away = player.position - transform.position;
                    away.y = 0f;
                    if (away.sqrMagnitude < 0.01f) away = transform.forward;
                    playerMotor.Push(away.normalized * knockback * share);
                    playerMotor.Launch(launch * share);
                }
            }

            // A big green burst you can see across the arena
            PixelFx.Flash(center, Color.white, 2.2f, 0.08f);
            PixelFx.Burst(center, Gas, DarkGas, 40, 10f, 0.6f, 0.22f);
            PixelFx.Burst(center, new Color(0.93f, 0.40f, 0.05f), new Color(0.45f, 0.12f, 0.03f), 14, 7f, 0.5f, 0.2f);   // bits of its orange shell
            PixelFx.Ring(transform.position, blastRadius, Gas, 36, 0.35f, 0.28f);
            PixelFx.Ring(transform.position, blastRadius * 0.55f, Color.white, 24, 0.25f, 0.22f);
            PixelFx.Cloud(center, blastRadius * 0.6f, Gas, DarkGas, 18, 1.6f, 0.35f, 0.6f);
            PixelFx.Geyser(center, PaleGas, Gas, 22, 9f, 0.8f, 0.3f, 0.5f);   // the plume shooting up out of it
            if (plumeTime > 0f) GasPlume.Spawn(transform.position, plumeRadius, plumeHeight, plumeTime, plumeDamage, Gas, DarkGas, PaleGas);
            ScreenShake.AddAt(center, 0.8f, 18f);
            Sfx.At(Sound.GasbagBurst, center);

            // And it's gone: dying runs EnemyDeath and counts the kill. (If it's already dead, it was shot, and that's done.)
            if (!health.IsDead)
            {
                health.TakeDamage(new DamageInfo
                {
                    Amount = health.Max * 10f,
                    Kind = DamageKind.Burst,
                    Point = center,
                    Direction = Vector3.up,
                    Distance = 0f,
                    Hits = 1,
                    Source = gameObject,
                });
            }
        }

        /// <summary>Distance to the player along the ground, ignoring height.</summary>
        float FlatDistanceToPlayer()
        {
            Vector3 difference = player.position - transform.position;
            difference.y = 0f;
            return difference.magnitude;
        }
    }
}
