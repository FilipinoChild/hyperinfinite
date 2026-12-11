using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// ENEMY 5. The Tunneler: an Arachturn that travels underground and erupts beneath you.
    ///
    /// ENEMY UNIQUE MECHANIC (5): underground it can't be seen or hurt. All that shows is the ground
    /// churning where it passes, a low rumble, and the view trembling as it closes in. When it gets under
    /// you it stops, and the tremor is the only warning: rings close in on the spot, the floor jumps and
    /// the rumble swells for most of a second. Then it bursts up through the floor, hurting and throwing
    /// into the air anyone still standing there.
    ///
    /// Out of the ground it can be shot, bashed and branded like anything else. It crawls after you and
    /// bites for a few seconds, then digs back down and comes again. Dodging pays: an eruption that hits
    /// nobody leaves it stuck and dazed for a while longer, out in the open.
    ///
    /// A heavy bash shakes it out of the ground. Land one close to where it's tunneling, even mid-tremor,
    /// and it's thrown up stunned, with its eruption called off.
    ///
    /// It needs a NavMeshAgent and Health on the same object; the Tunneler prefab has them, with the
    /// sprite's holder (a FaceCamera), its hitbox and its two pictures wired up. Put the prefab in a row of
    /// the wave spawner's More Enemies and it joins the waves.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(Health))]
    public class TunnelerAI : MonoBehaviour
    {
        enum State { Burrowed, Tremor, Surfaced, Digging, Unearthed }

        // The game's violet for the Tunneler, and what its warning flashes
        static readonly Color Violet = new Color(0.69f, 0.19f, 1f), PaleViolet = new Color(0.87f, 0.66f, 1f);
        static readonly Color WarningTint = new Color(1f, 0.3f, 0.2f);

        [Header("Underground")]
        [Tooltip("How fast it tunnels, in meters per second. Faster than you run, so it always catches up.")]
        [SerializeField, Min(0.5f)] float burrowSpeed = 8f;
        [Tooltip("It stops and starts its tremor once it's this close to being right under you, in meters.")]
        [SerializeField, Min(0.2f)] float strikeRange = 1.3f;
        [Tooltip("Seconds it stays down after arriving or digging in before it can come up under you.")]
        [SerializeField, Min(0f)] float minBurrowTime = 1.6f;
        [Tooltip("The ground's own color here, for the dirt it throws up.")]
        [SerializeField] Color dust = new Color(0.3f, 0.2f, 0.36f);

        [Header("Erupting")]
        [Tooltip("Seconds of tremor before it bursts up. This is your chance to get off the spot.")]
        [SerializeField, Min(0.1f)] float tremorTime = 0.85f;
        [Tooltip("It hits everything within this many meters of where it comes up.")]
        [SerializeField, Min(0.5f)] float eruptRadius = 2.3f;
        [SerializeField, Min(0f)] float eruptDamage = 22f;
        [Tooltip("How fast it throws you into the air, in meters per second.")]
        [SerializeField, Min(0f)] float launchSpeed = 9.5f;

        [Header("Out of the ground")]
        [Tooltip("Seconds it stays up before digging back down.")]
        [SerializeField, Min(0.5f)] float surfaceTime = 3.4f;
        [Tooltip("Extra seconds it's stuck, dazed, if its eruption hit nobody.")]
        [SerializeField, Min(0f)] float missedDaze = 1.3f;
        [SerializeField, Min(0f)] float crawlSpeed = 2.8f;
        [SerializeField, Min(0f)] float biteRange = 2.3f;
        [SerializeField, Min(0f)] float biteDamage = 10f;
        [Tooltip("Seconds of warning before a bite lands: it rears back and flashes.")]
        [SerializeField, Min(0f)] float biteWindup = 0.35f;
        [SerializeField, Min(0.1f)] float biteCooldown = 1.2f;
        [Tooltip("Seconds it takes to dig back down. It can still be hit for the first half.")]
        [SerializeField, Min(0.1f)] float digTime = 0.7f;

        [Header("Shaken out by a heavy bash")]
        [Tooltip("A heavy bash that lands within this many meters of it while it's underground throws it up, stunned.")]
        [SerializeField, Min(0f)] float unearthRange = 5.5f;
        [SerializeField, Min(0f)] float unearthStun = 2.6f;

        [Header("Parts (the prefab wires these up)")]
        [Tooltip("The sprite's holder, with the FaceCamera. It rises out of the floor and sinks back into it.")]
        [SerializeField] Transform body;
        [Tooltip("What shots and bashes hit. Switched off while it's underground.")]
        [SerializeField] Collider hitbox;
        [Tooltip("The quad that shows the sprite.")]
        [SerializeField] Renderer picture;
        [Tooltip("Its picture at rest, and with its jaws wide: erupting and biting.")]
        [SerializeField] Material restMaterial, jawsMaterial;

        const float SinkDepth = 2.7f;        // how far under the floor the sprite sits while it's down, in meters
        const float RiseTime = 0.22f;        // seconds it takes to burst all the way out
        const float ChurnEvery = 0.07f;      // seconds between clods thrown up along its path
        const float RepathEvery = 0.25f;
        const float MaxBurrowTime = 12f;     // never longer than this underground, where it can't be hit, while you're up

        // The player, found once and shared by every Tunneler
        static PlayerControls sharedPlayer;

        NavMeshAgent agent;
        Health health;
        FaceCamera sprite;
        Transform player;
        PlayerMotor playerMotor;
        Health playerLife;
        IDamageable playerHealth;
        ShotgunMelee melee;

        State state = State.Burrowed;
        Vector3 strikePoint;
        float stateTimer, burrowedFor, repathTimer, churnTimer, pulseTimer, biteTimer, windupTimer, jawsUntil;
        float restHeight, raised, agentRadius, blockedFor;   // raised: 0 under the floor, 1 fully out
        int rumble;
        bool windingUp, dazed, shownJaws;

        /// <summary>True while it's under the ground, where nothing can hit it.</summary>
        public bool IsUnderground => state == State.Burrowed || state == State.Tremor;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            if (!body && transform.childCount > 0) body = transform.GetChild(transform.childCount - 1);
            sprite = body ? body.GetComponent<FaceCamera>() : GetComponentInChildren<FaceCamera>();
            if (!hitbox) hitbox = GetComponentInChildren<Collider>();
            if (!picture && body) picture = body.GetComponentInChildren<Renderer>();
            restHeight = body ? body.localPosition.y : 0f;
            agentRadius = agent.radius;
        }

        void Start()
        {
            if (!sharedPlayer) sharedPlayer = FindAnyObjectByType<PlayerControls>();
            if (!sharedPlayer)
            {
                Debug.LogWarning("TunnelerAI: no player found in the scene.", this);
                enabled = false;
                return;
            }
            player = sharedPlayer.transform;
            playerMotor = sharedPlayer.GetComponent<PlayerMotor>();
            playerLife = sharedPlayer.GetComponent<Health>();
            playerHealth = sharedPlayer.GetComponentInChildren<IDamageable>();
            melee = sharedPlayer.GetComponentInChildren<ShotgunMelee>();
            if (melee) melee.onHeavyBash.AddListener(OnHeavyBash);
            rumble = Sfx.Loop(Sound.TunnelerRumble, transform, 0.6f);
            EnterBurrowed();
            burrowedFor = Random.value * 0.6f;   // so a few that arrive together don't all come up at once
        }

        void OnDestroy()
        {
            if (melee) melee.onHeavyBash.RemoveListener(OnHeavyBash);
            Sfx.Stop(rumble);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (state)
            {
                case State.Burrowed: Burrowed(dt); break;
                case State.Tremor: Tremor(dt); break;
                case State.Surfaced: Surfaced(dt); break;
                case State.Digging: Digging(dt); break;
                case State.Unearthed: Unearthed(dt); break;
            }
            ShowBody(dt);
        }

        // ---- Underground ------------------------------------------------------------------------

        void EnterBurrowed()
        {
            state = State.Burrowed;
            burrowedFor = blockedFor = 0f;
            raised = 0f;
            windingUp = dazed = false;
            if (hitbox) hitbox.enabled = false;
            if (picture) picture.enabled = false;
            if (sprite)
            {
                sprite.Squash = 0f;
                sprite.Tint = Color.white;
            }
            agent.radius = 0.05f;      // underground, nothing has to walk round it
            agent.speed = burrowSpeed;
            agent.stoppingDistance = 0f;
            if (agent.isOnNavMesh) agent.isStopped = false;
            Sfx.SetLoop(rumble, 0.6f, 1f);
        }

        void Burrowed(float dt)
        {
            burrowedFor += dt;
            repathTimer -= dt;
            if (repathTimer <= 0f && agent.isOnNavMesh)
            {
                repathTimer = RepathEvery;
                agent.SetDestination(player.position);
                DigThrough();
            }

            // The only signs of it: the ground churning along its path, and the view trembling as it closes in
            churnTimer -= dt;
            if (churnTimer <= 0f)
            {
                churnTimer = ChurnEvery;
                Vector3 here = transform.position;
                PixelFx.Geyser(here, dust, Color.Lerp(dust, Color.black, 0.4f), 2, 3.2f, 0.4f, 0.16f, 0.5f);
                if (Random.value < 0.25f) PixelFx.Mote(here + Vector3.up * 0.1f, Vector3.up * 1.5f, Violet, 0.09f, 0.5f);
                ScreenShake.AddAt(here, 0.05f, 7f);
            }

            bool playerUp = !playerLife || !playerLife.IsDead;
            if (playerUp && burrowedFor >= minBurrowTime && FlatDistance(transform.position, player.position) <= strikeRange) StartTremor();
            else if (playerUp && burrowedFor >= MaxBurrowTime) StartTremor();   // it can't get under you: it comes up under you anyway
        }

        /// <summary>
        /// There's no way round on foot: you're up on a mound, or it came up on one and you jumped off. It's
        /// underground, so after a moment at the end of what path there is it digs straight through to under you.
        /// </summary>
        void DigThrough()
        {
            bool stuck = !agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete && agent.remainingDistance < 0.8f;
            blockedFor = stuck ? blockedFor + RepathEvery : 0f;
            if (blockedFor < 0.75f) return;
            blockedFor = 0f;
            if (NavMesh.SamplePosition(player.position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) agent.Warp(hit.position);
        }

        void StartTremor()
        {
            state = State.Tremor;
            stateTimer = tremorTime;
            pulseTimer = 0f;
            // It comes up right under where you are now
            strikePoint = NavMesh.SamplePosition(player.position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) ? hit.position : transform.position;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.Warp(strikePoint);
            }
            Sfx.At(Sound.TunnelerTremor, strikePoint);
            Sfx.SetLoop(rumble, 1f, 1.25f);
        }

        void Tremor(float dt)
        {
            stateTimer -= dt;
            pulseTimer -= dt;
            if (pulseTimer <= 0f)
            {
                // Rings close in on the spot, faster and faster, and the floor jumps
                float progress = 1f - Mathf.Clamp01(stateTimer / tremorTime);
                pulseTimer = Mathf.Lerp(0.24f, 0.1f, progress);
                PixelFx.Converge(strikePoint, eruptRadius, progress > 0.6f ? PaleViolet : Violet, 18, pulseTimer * 1.4f, 0.2f);
                Vector2 spot = Random.insideUnitCircle * eruptRadius;
                PixelFx.Geyser(strikePoint + new Vector3(spot.x, 0f, spot.y), dust, Color.Lerp(dust, Color.black, 0.4f), 3, 4f, 0.4f, 0.16f, 0.4f);
                ScreenShake.AddAt(strikePoint, 0.1f + 0.15f * progress, 9f);
            }
            if (stateTimer <= 0f) Erupt();
        }

        /// <summary>It bursts up through the floor: anyone still on the spot is hurt and thrown into the air.</summary>
        void Erupt()
        {
            Vector3 ground = strikePoint;
            PixelFx.Geyser(ground, dust, Color.Lerp(dust, Color.black, 0.45f), 34, 11f, 0.85f, 0.3f, 0.6f);
            PixelFx.Burst(ground + Vector3.up * 0.8f, Violet, PaleViolet, 20, 8f, 0.5f, 0.18f);
            PixelFx.Ring(ground, eruptRadius * 1.5f, Violet, 30, 0.3f, 0.26f);
            PixelFx.Ring(ground, eruptRadius, Color.white, 22, 0.2f, 0.2f);
            PixelFx.Flash(ground + Vector3.up * 1.2f, Color.white, 1.6f, 0.07f);
            ScreenShake.AddAt(ground, 0.75f, 16f);
            Sfx.At(Sound.TunnelerErupt, ground);

            bool hit = false;
            Vector3 toPlayer = player.position - ground;
            float height = toPlayer.y;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude <= eruptRadius * eruptRadius && height > -1f && height < 2.4f && playerHealth != null
                && (!playerLife || !playerLife.IsDead))
            {
                hit = true;
                playerHealth.TakeDamage(new DamageInfo
                {
                    Amount = eruptDamage,
                    Kind = DamageKind.Burst,
                    Point = ground,
                    Direction = Vector3.up,
                    Distance = toPlayer.magnitude,
                    Hits = 1,
                    Source = gameObject,
                });
                if (playerMotor)
                {
                    playerMotor.Launch(launchSpeed);
                    Vector3 away = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : Random.insideUnitSphere;
                    away.y = 0f;
                    playerMotor.Push(away * 3.5f);
                }
            }
            Surface(hit ? 0f : missedDaze, true);
            if (!hit && missedDaze > 0f) Sfx.At(Sound.TunnelerDazed, ground + Vector3.up, 0.7f);   // missed and stuck: you can hear it's your chance
        }

        // ---- Out of the ground ------------------------------------------------------------------

        void Surface(float daze, bool jaws)
        {
            state = State.Surfaced;
            stateTimer = surfaceTime + daze;
            dazed = daze > 0f;
            biteTimer = biteCooldown * 0.6f;
            windingUp = false;
            if (hitbox) hitbox.enabled = true;
            if (picture) picture.enabled = true;
            if (jaws) jawsUntil = Time.time + 0.45f;
            agent.radius = agentRadius;
            agent.speed = crawlSpeed;
            agent.stoppingDistance = biteRange * 0.7f;
            if (agent.isOnNavMesh) agent.isStopped = dazed;
            Sfx.SetLoop(rumble, 0f, 1f);
        }

        void Surfaced(float dt)
        {
            stateTimer -= dt;
            if (dazed)
            {
                // Stuck where it came up, shaking its head
                if (sprite) sprite.Squash = 0.05f * Mathf.Sin(Time.time * 26f);
                if (stateTimer <= surfaceTime)
                {
                    dazed = false;
                    if (sprite) sprite.Squash = 0f;
                    if (agent.isOnNavMesh) agent.isStopped = false;
                }
                return;
            }

            if (windingUp)
            {
                windupTimer -= dt;
                if (sprite) sprite.Tint = Mathf.Repeat(windupTimer * 14f, 1f) < 0.5f ? WarningTint : Color.white;
                if (windupTimer <= 0f) Bite();
                return;
            }
            if (stateTimer <= 0f)
            {
                StartDigging();
                return;
            }

            repathTimer -= dt;
            if (repathTimer <= 0f && agent.isOnNavMesh)
            {
                repathTimer = RepathEvery;
                agent.SetDestination(player.position);
            }
            biteTimer -= dt;
            bool playerUp = !playerLife || !playerLife.IsDead;
            if (biteTimer <= 0f && playerUp && FlatDistance(transform.position, player.position) <= biteRange
                && Mathf.Abs(player.position.y - transform.position.y) < 2.2f)
            {
                windingUp = true;
                windupTimer = biteWindup;
                if (sprite) sprite.Squash = 0.22f;   // reared back
                if (agent.isOnNavMesh) agent.isStopped = true;
                Sfx.At(Sound.TunnelerWindup, transform.position);
            }
        }

        void Bite()
        {
            windingUp = false;
            biteTimer = biteCooldown;
            jawsUntil = Time.time + 0.3f;
            if (sprite)
            {
                sprite.Tint = Color.white;
                sprite.Squash = -0.2f;   // lunging down
            }
            if (agent.isOnNavMesh) agent.isStopped = false;
            Sfx.At(Sound.TunnelerBite, transform.position);
            float distance = FlatDistance(transform.position, player.position);
            if (distance > biteRange + 0.6f || Mathf.Abs(player.position.y - transform.position.y) > 2.2f || playerHealth == null) return;
            playerHealth.TakeDamage(new DamageInfo
            {
                Amount = biteDamage,
                Kind = DamageKind.Bite,
                Point = player.position,
                Direction = (player.position - transform.position).normalized,
                Distance = distance,
                Hits = 1,
                Source = gameObject,
            });
        }

        void StartDigging()
        {
            state = State.Digging;
            stateTimer = digTime;
            churnTimer = 0f;
            if (sprite)
            {
                sprite.Squash = 0f;
                sprite.Tint = Color.white;
            }
            if (agent.isOnNavMesh) agent.isStopped = true;
            Sfx.At(Sound.TunnelerDig, transform.position);
        }

        void Digging(float dt)
        {
            stateTimer -= dt;
            churnTimer -= dt;
            if (churnTimer <= 0f)
            {
                churnTimer = ChurnEvery;
                PixelFx.Geyser(transform.position, dust, Color.Lerp(dust, Color.black, 0.4f), 4, 5f, 0.5f, 0.2f, 0.7f);
            }
            if (hitbox && hitbox.enabled && stateTimer <= digTime * 0.5f) hitbox.enabled = false;   // too deep to hit now
            if (stateTimer <= 0f) EnterBurrowed();
        }

        // ---- Shaken out by a heavy bash ---------------------------------------------------------

        void OnHeavyBash(float power)
        {
            if (!IsUnderground || !player || health.IsDead) return;
            if (FlatDistance(transform.position, player.position) > unearthRange) return;
            // Thrown up out of the ground where it is, stunned, its eruption called off
            Vector3 ground = transform.position;
            state = State.Unearthed;
            stateTimer = unearthStun;
            if (hitbox) hitbox.enabled = true;
            if (picture) picture.enabled = true;
            agent.radius = agentRadius;
            if (agent.isOnNavMesh) agent.isStopped = true;
            Sfx.SetLoop(rumble, 0f, 1f);
            PixelFx.Geyser(ground, dust, Color.Lerp(dust, Color.black, 0.45f), 24, 9f, 0.7f, 0.26f, 0.7f);
            PixelFx.Ring(ground, 2.2f, PaleViolet, 20, 0.25f, 0.2f);
            PixelFx.Flash(ground + Vector3.up, Color.white, 1.2f, 0.07f);
            Sfx.At(Sound.TunnelerErupt, ground, 0.8f, 1.25f);
            Sfx.At(Sound.TunnelerDazed, ground + Vector3.up);
        }

        void Unearthed(float dt)
        {
            stateTimer -= dt;
            if (sprite)
            {
                sprite.Squash = -0.15f + 0.05f * Mathf.Sin(Time.time * 26f);   // knocked flat and reeling
                sprite.Tint = Color.white;
            }
            if (stateTimer > 0f) return;
            if (sprite) sprite.Squash = 0f;
            Surface(0f, false);
            stateTimer = surfaceTime * 0.5f;   // it has had enough: it digs in again soon
        }

        // ---- Showing it -------------------------------------------------------------------------

        /// <summary>
        /// Raises the sprite out of the floor and sinks it back in, a few steps at a time like frames of
        /// animation, and swaps in its wide-jawed picture while it erupts or bites.
        /// </summary>
        void ShowBody(float dt)
        {
            if (!body) return;
            float target = state == State.Surfaced || state == State.Unearthed ? 1f : 0f;
            float speed = state == State.Digging ? 1f / digTime : 1f / RiseTime;
            raised = Mathf.MoveTowards(raised, target, dt * speed);
            float shown = Mathf.Round(raised * 5f) / 5f;
            Vector3 p = body.localPosition;
            float y = restHeight - SinkDepth * (1f - shown);
            if (p.y != y)
            {
                p.y = y;
                body.localPosition = p;
            }
            bool jaws = Time.time < jawsUntil || windingUp;
            if (jaws != shownJaws && picture && restMaterial && jawsMaterial)
            {
                shownJaws = jaws;
                if (sprite) sprite.Show(jaws ? jawsMaterial : restMaterial);
                else picture.sharedMaterial = jaws ? jawsMaterial : restMaterial;
            }
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
