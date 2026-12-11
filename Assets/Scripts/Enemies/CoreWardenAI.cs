using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// BOSS 2. The Core Warden, waiting at the heart of the Hive Core. She wakes once level 2's waves are cleared.
    ///
    /// BROOD SHIELD: she carries egg sacs that circle her body. While any sac is whole, she's shielded and her body
    /// shrugs off every hit (her bar turns turquoise). Burst every sac and the shield drops: she reels for a moment, and
    /// she can be hurt until her sacs grow back. Every sac that bursts lets out a Scuttler.
    ///
    /// CORE SURGE: every so often she plants herself and draws on the Hive Core. One of the vents around the core
    /// lights up bright green and power streams from it into her. When the charge is done, shockwaves roll out
    /// across the whole cavern from the core, one after another: jump over each one (or be up high) or it hits you.
    /// But shoot the glowing vent while it charges and it overloads: the surge is called off, her shield breaks,
    /// and she's stunned, taking extra damage. That's the moment to unload on her.
    ///
    /// PHASES: her health is fought down in four stages, at the quarter marks on her bar. A hit that would take her
    /// past a mark stops right on it, and she shifts: she rears up roaring (nothing hurts her for a moment), throws
    /// the player back with a blast, and regrows her whole Brood Shield. So however hard she's hit (HYPER INFINITE,
    /// say), each quarter has to be earned: break the shield again, then hurt her.
    ///
    /// Between those she stalks the player and spits fans of acid globs (the Spitters' own globs, so they can be
    /// shot out of the air). Below half health she enrages: more sacs, more globs, more shockwaves, surges sooner.
    ///
    /// Needs a NavMeshAgent, Health and Boss on the same object, with a FaceCamera sprite as a child. LevelFlow's
    /// Boss To Wake switches her on.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(Health))]
    public class CoreWardenAI : MonoBehaviour, IDamageGate
    {
        enum State { Waking, Stalking, SpitWindup, Charging, Surging, Stunned }

        static readonly Color Energy = new Color(0.45f, 1f, 0.55f);
        static readonly Color SacGlow = BroodSac.Turquoise;   // her shield's color: the sacs, the bar, the blocked hits

        [Header("Look")]
        [Tooltip("Her pose while she charges a Core Surge. Optional: without it she keeps her usual one.")]
        [SerializeField] Sprite chargeSprite;
        [Tooltip("Her pose while she's stunned, and when she falls. Optional.")]
        [SerializeField] Sprite stunnedSprite;

        [Header("Waking up")]
        [Tooltip("Seconds she takes to rise before she starts fighting.")]
        [SerializeField, Min(0f)] float wakeTime = 2f;

        [Header("Acid spit")]
        [SerializeField] SpitterGlob globPrefab;
        [Tooltip("Seconds between fans of globs.")]
        [SerializeField, Min(0.5f)] float spitInterval = 3.5f;
        [Tooltip("Seconds of warning before a fan: she rears up and flashes.")]
        [SerializeField, Min(0f)] float spitWindup = 0.6f;
        [SerializeField, Min(1)] int globsPerFan = 5;
        [Tooltip("Degrees from one edge of the fan to the other.")]
        [SerializeField, Range(0f, 120f)] float fanAngle = 40f;
        [Tooltip("How high above her feet the globs come out.")]
        [SerializeField, Min(0f)] float mouthHeight = 2.4f;

        [Header("Brood Shield")]
        [SerializeField, Min(1)] int sacCount = 4;
        [Tooltip("Health of each egg sac.")]
        [SerializeField, Min(1f)] float sacHealth = 40f;
        [SerializeField] Mesh sacMesh;
        [SerializeField] Material sacMaterial;
        [SerializeField, Min(0.1f)] float sacSize = 0.9f;
        [Tooltip("How far from her middle the sacs circle, in meters.")]
        [SerializeField, Min(0.5f)] float sacRadius = 2.6f;
        [SerializeField, Min(0f)] float sacHeight = 2.4f;
        [Tooltip("Degrees per second the sacs circle her.")]
        [SerializeField] float sacSpin = 30f;
        [Tooltip("Seconds a new set of sacs takes to grow. They can't be hurt until they're grown.")]
        [SerializeField, Min(0.1f)] float sacGrowTime = 2.5f;
        [Tooltip("Seconds her shield stays down once every sac is burst.")]
        [SerializeField, Min(0f)] float shieldDownTime = 12f;
        [Tooltip("Seconds she reels when her shield breaks.")]
        [SerializeField, Min(0f)] float breakStun = 2f;
        [Tooltip("What hatches from a burst sac, and what she calls to her side. Optional.")]
        [SerializeField] GameObject hatchling;

        [Header("Calling her brood")]
        [Tooltip("Seconds between calls. Each call brings Scuttlers crawling up out of the floor around her.")]
        [SerializeField, Min(1f)] float summonInterval = 9f;
        [SerializeField, Min(0)] int summonCount = 3;
        [Tooltip("Extra Scuttlers each call once she's enraged.")]
        [SerializeField, Min(0)] int enragedExtraSummons = 2;
        [Tooltip("How far from her they come up, in meters.")]
        [SerializeField, Min(1f)] float summonRadius = 6f;
        [Tooltip("She stops calling (and burst sacs stop hatching) while this many of her brood are alive.")]
        [SerializeField, Min(1)] int maxBrood = 12;

        [Header("Core Surge")]
        [SerializeField] CoreVent ventPrefab;
        [Tooltip("Where the Hive Core is. The vents ring it and the shockwaves roll out from it.")]
        [SerializeField] Vector3 corePoint = Vector3.zero;
        [SerializeField, Min(1)] int ventCount = 4;
        [Tooltip("How far from the core the vents rise, in meters.")]
        [SerializeField, Min(1f)] float ventRadius = 8.5f;
        [Tooltip("Seconds after she wakes before her first surge.")]
        [SerializeField, Min(0f)] float firstSurgeAfter = 10f;
        [Tooltip("Seconds between surges.")]
        [SerializeField, Min(2f)] float surgeInterval = 22f;
        [Tooltip("Seconds a vent charges before the surge goes off. This is the window to shoot it.")]
        [SerializeField, Min(0.5f)] float surgeCharge = 3.5f;
        [SerializeField, Min(1)] int shockwaves = 3;
        [Tooltip("Seconds between shockwaves.")]
        [SerializeField, Min(0.1f)] float shockwaveGap = 0.8f;
        [Tooltip("How fast the shockwaves roll out, in meters per second.")]
        [SerializeField, Min(1f)] float shockwaveSpeed = 13f;
        [Tooltip("How far the shockwaves roll before they die out, in meters.")]
        [SerializeField, Min(1f)] float shockwaveReach = 34f;
        [SerializeField, Min(0f)] float shockwaveDamage = 20f;
        [Tooltip("Anything higher than this above the floor is over the shockwave: jump, or stand up high.")]
        [SerializeField, Min(0f)] float shockwaveHeight = 0.9f;
        [Tooltip("Seconds she's stunned when a vent overloads.")]
        [SerializeField, Min(0f)] float overloadStun = 6f;
        [Tooltip("Damage she takes while stunned is multiplied by this.")]
        [SerializeField, Min(1f)] float stunnedDamageTaken = 1.5f;

        [Header("Phases")]
        [Tooltip("Shares of her health where she stops and shifts to her next phase: no hit can take her past one at once.")]
        [SerializeField] float[] phaseAt = { 0.75f, 0.5f, 0.25f };
        [Tooltip("Seconds she rears up and roars between phases. Nothing hurts her meanwhile.")]
        [SerializeField, Min(0f)] float phaseShiftTime = 2.5f;
        [Tooltip("How far her phase blast throws the player back, in meters per second, at the closest.")]
        [SerializeField, Min(0f)] float phaseKnockback = 14f;
        [Tooltip("The phase blast reaches this far, in meters.")]
        [SerializeField, Min(0f)] float phaseBlastRadius = 10f;

        [Header("Enrage")]
        [SerializeField, Range(0f, 1f)] float enrageBelow = 0.5f;

        class Wave { public float radius; public bool hit; public float drawTimer; }

        NavMeshAgent agent;
        Health health;
        Boss boss;
        FaceCamera sprite;
        SpriteRenderer body;         // draws her: its picture is swapped for her poses
        Sprite restSprite;           // her usual pose
        Transform player;
        PlayerMotor playerMotor;
        IDamageable playerHealth;
        State state = State.Waking;
        bool enraged;
        float summonTimer;
        int phase;                   // how many phase marks she has passed
        bool phasePending;           // a hit just stopped on a mark: shift on the next frame
        float phaseLockUntil = -1f;  // nothing hurts her until then
        float stateTimer, spitTimer, surgeTimer, repathTimer, shieldDownTimer, blockedFeedback, waveTimer, sacAngle, nextMote;
        int wavesLeft;
        CoreVent chargingVent;
        readonly List<BroodSac> sacs = new List<BroodSac>(8);
        readonly List<CoreVent> vents = new List<CoreVent>(6);
        readonly List<Wave> waves = new List<Wave>(6);
        readonly List<GameObject> hatched = new List<GameObject>(8);

        public bool Shielded => sacs.Count > 0;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            boss = GetComponent<Boss>();
            sprite = GetComponentInChildren<FaceCamera>();
            body = sprite ? sprite.GetComponent<SpriteRenderer>() : null;
            if (body) restSprite = body.sprite;
        }

        /// <summary>Shows one of her poses: charging, stunned, or (with null) her usual one.</summary>
        void Pose(Sprite pose)
        {
            if (body) body.sprite = pose ? pose : restSprite;
        }

        void OnEnable()  { health.onDied.AddListener(OnDied); }
        void OnDisable() { health.onDied.RemoveListener(OnDied); }

        void Start()
        {
            PlayerControls controls = FindAnyObjectByType<PlayerControls>();
            if (!controls)
            {
                Debug.LogWarning("CoreWardenAI: no player found in the scene.", this);
                enabled = false;
                return;
            }
            player = controls.transform;
            playerMotor = controls.GetComponent<PlayerMotor>();
            playerHealth = controls.GetComponentInChildren<IDamageable>();
            // She rises on the far side of the core from the player, never on top of them (her body is solid,
            // and coming up around the player would trap them inside it)
            Vector3 fromCore = player.position - corePoint;
            fromCore.y = 0f;
            if (fromCore.sqrMagnitude < 1f) fromCore = Vector3.forward;
            Vector3 rise = corePoint - fromCore.normalized * 16f;
            if (NavMesh.SamplePosition(rise, out NavMeshHit hit, 6f, NavMesh.AllAreas) ||
                NavMesh.SamplePosition(transform.position, out hit, 6f, NavMesh.AllAreas)) agent.Warp(hit.position);

            // She rises out of the hive floor
            state = State.Waking;
            stateTimer = wakeTime;
            Plant();
            Vector3 middle = transform.position + Vector3.up * 1.5f;
            PixelFx.Flash(middle, Palette.White, 3f, 0.1f);
            PixelFx.Geyser(transform.position, SacGlow, Energy, 40, 10f, 0.9f, 0.3f, 0.7f);
            PixelFx.Ring(transform.position, 6f, SacGlow, 36, 0.4f, 0.26f);
            ScreenShake.AddAt(transform.position, 0.8f, 40f);
            Sfx.At(Sound.TunnelerErupt, transform.position, 1f, 0.7f);
            Sfx.At(Sound.HiveEnrage, middle, 1f, 0.8f);

            SpawnVents();
            GrowSacs();
            spitTimer = spitInterval;
            surgeTimer = firstSurgeAfter;
            summonTimer = wakeTime + 2f;   // her first call comes soon after she's up
            UpdateStatus();
        }

        void Update()
        {
            if (!player || health.IsDead) return;
            float dt = Time.deltaTime;
            if (phasePending)
            {
                phasePending = false;
                PhaseShift();
            }
            if (!enraged && health.Fraction <= enrageBelow) Enrage();
            SpinSacs(dt);
            TickShield(dt);
            TickWaves(dt);
            if (blockedFeedback > 0f) blockedFeedback -= dt;

            // Calling her brood runs on its own clock, whatever else she's doing (but not while stunned)
            if (state != State.Waking && state != State.Stunned)
            {
                summonTimer -= dt;
                if (summonTimer <= 0f)
                {
                    summonTimer = summonInterval;
                    Summon();
                }
            }

            switch (state)
            {
                case State.Waking:
                    stateTimer -= dt;
                    if (sprite) sprite.Squash = Mathf.Lerp(-0.4f, 0f, 1f - Mathf.Clamp01(stateTimer / Mathf.Max(0.01f, wakeTime)));
                    if (stateTimer <= 0f) Walk();
                    break;

                case State.Stalking:
                    repathTimer -= dt;
                    if (repathTimer <= 0f)
                    {
                        repathTimer = 0.4f;
                        if (agent.isOnNavMesh) agent.SetDestination(player.position);
                    }
                    spitTimer -= dt;
                    surgeTimer -= dt;
                    if (surgeTimer <= 0f && StartCharging()) break;
                    if (spitTimer <= 0f) StartSpit();
                    break;

                case State.SpitWindup:
                    stateTimer -= dt;
                    float progress = 1f - Mathf.Clamp01(stateTimer / Mathf.Max(0.01f, spitWindup));
                    if (sprite)
                    {
                        sprite.Squash = 0.15f * progress;
                        sprite.Tint = Mathf.Repeat(Time.time * 10f, 1f) < 0.5f ? new Color(0.6f, 1f, 0.4f) : Color.white;
                    }
                    if (stateTimer <= 0f) Spit();
                    break;

                case State.Charging:
                    Charge(dt);
                    break;

                case State.Surging:
                    stateTimer -= dt;
                    if (stateTimer <= 0f) Walk();
                    break;

                case State.Stunned:
                    stateTimer -= dt;
                    if (sprite)
                    {
                        sprite.Squash = -0.25f;
                        sprite.Tint = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f ? new Color(1f, 1f, 0.6f) : Color.white;
                    }
                    if (Time.time >= nextMote)
                    {
                        // Dizzy sparks circling her head
                        nextMote = Time.time + 0.08f;
                        float a = Time.time * 6f;
                        Vector3 head = transform.position + Vector3.up * 3.4f + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.2f;
                        PixelFx.Mote(head, Vector3.up * 0.3f, Palette.Yellow, 0.16f, 0.3f);
                    }
                    if (stateTimer <= 0f) Walk();
                    break;
            }
        }

        void Walk()
        {
            state = State.Stalking;
            Pose(null);
            if (agent.isOnNavMesh) agent.isStopped = false;
            if (sprite)
            {
                sprite.Squash = 0f;
                sprite.Tint = Color.white;
            }
            UpdateStatus();
        }

        void Plant()
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
        }

        // ---- Acid spit --------------------------------------------------------------------------

        void StartSpit()
        {
            state = State.SpitWindup;
            stateTimer = spitWindup;
            Plant();
            Sfx.At(Sound.SpitterAim, transform.position + Vector3.up * mouthHeight, 1f, 0.7f);
        }

        void Spit()
        {
            spitTimer = spitInterval * (enraged ? 0.75f : 1f);
            Vector3 mouth = transform.position + Vector3.up * mouthHeight;
            Vector3 aim = player.position + Vector3.up * 0.9f - mouth;
            int count = globsPerFan + (enraged ? 2 : 0);
            float spread = fanAngle * (enraged ? 1.3f : 1f);
            if (globPrefab)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = count > 1 ? Mathf.Lerp(-spread * 0.5f, spread * 0.5f, i / (count - 1f)) : 0f;
                    SpitterGlob glob = Instantiate(globPrefab, mouth, Quaternion.identity);
                    glob.Launch(Quaternion.AngleAxis(angle, Vector3.up) * aim, gameObject);
                }
            }
            PixelFx.Cone(mouth, aim.normalized, 25f, new Color(0.42f, 1f, 0.2f), Palette.White, 14);
            Sfx.At(Sound.SpitterSpit, mouth, 1f, 0.7f);
            Walk();
        }

        // ---- Brood Shield -----------------------------------------------------------------------

        /// <summary>Grows a fresh set of egg sacs around her. While any is whole, she's shielded.</summary>
        void GrowSacs()
        {
            int count = sacCount + (enraged ? 2 : 0);
            for (int i = 0; i < count; i++)
            {
                var sac = new GameObject("Brood Sac");
                sac.transform.SetParent(transform, false);
                if (sacMesh) sac.AddComponent<MeshFilter>().sharedMesh = sacMesh;
                var shell = sac.AddComponent<MeshRenderer>();
                if (sacMaterial) shell.sharedMaterial = sacMaterial;
                shell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // A trigger, so it never blocks anyone, but shots still find it (it can be hurt)
                var hitbox = sac.AddComponent<SphereCollider>();
                hitbox.isTrigger = true;
                hitbox.radius = 0.7f;
                hitbox.center = Vector3.up * 0.5f;
                var part = sac.AddComponent<BroodSac>();
                part.Begin(this, sacHealth, sacGrowTime, sacSize);
                sacs.Add(part);
            }
            SpinSacs(0f);
            Sfx.At(Sound.EggSwell, transform.position + Vector3.up * sacHeight, 1f, 0.8f);
            UpdateStatus();
        }

        /// <summary>The sacs circle her, bobbing, so they can be hit from any side.</summary>
        void SpinSacs(float dt)
        {
            sacAngle += sacSpin * dt;
            int count = sacs.Count;
            for (int i = 0; i < count; i++)
            {
                if (!sacs[i]) continue;
                float angle = (sacAngle + 360f * i / count) * Mathf.Deg2Rad;
                float bob = 0.25f * Mathf.Sin(Time.time * 2f + i * 1.7f);
                sacs[i].transform.localPosition = new Vector3(Mathf.Cos(angle) * sacRadius, sacHeight + bob + (i % 2) * 0.6f - 0.3f, Mathf.Sin(angle) * sacRadius);
            }
        }

        /// <summary>Called by a sac as it bursts.</summary>
        public void SacBurst(BroodSac sac)
        {
            sacs.Remove(sac);
            if (hatchling && NavMesh.SamplePosition(sac.transform.position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                hatched.RemoveAll(h => !h);
                if (hatched.Count < maxBrood) hatched.Add(Instantiate(hatchling, hit.position, Quaternion.identity));
            }
            if (sacs.Count == 0) BreakShield(breakStun);
            UpdateStatus();
        }

        void BreakShield(float stun)
        {
            foreach (BroodSac sac in sacs)
                if (sac) Destroy(sac.gameObject);
            sacs.Clear();
            shieldDownTimer = shieldDownTime;
            Vector3 middle = transform.position + Vector3.up * sacHeight;
            PixelFx.Flash(middle, Palette.White, 3f, 0.1f);
            PixelFx.Burst(middle, SacGlow, Palette.White, 36, 9f, 0.6f, 0.2f);
            PixelFx.Ring(transform.position, 5f, SacGlow, 36, 0.35f, 0.24f);
            ScreenShake.AddAt(middle, 0.5f, 30f);
            Sfx.At(Sound.HiveStagger, middle, 1f, 0.85f);
            if (stun > 0f) Stun(stun);
            UpdateStatus();
        }

        void TickShield(float dt)
        {
            if (sacs.Count > 0 || state == State.Waking) return;
            if (state != State.Stunned) shieldDownTimer -= dt;   // the clock waits while she's stunned
            if (shieldDownTimer <= 0f) GrowSacs();
        }

        /// <summary>Health asks this about every hit: blocked while shielded, worth more while she's stunned.</summary>
        public bool Allow(ref DamageInfo damage)
        {
            if (state == State.Waking || Time.time < phaseLockUntil) return false;
            if (sacs.Count > 0)
            {
                if (blockedFeedback <= 0f)
                {
                    blockedFeedback = 0.08f;
                    PixelFx.Flash(damage.Point, Palette.PaleCyan, 0.5f, 0.08f);
                    PixelFx.Sparks(damage.Point, -damage.Direction, SacGlow, 8, 5f, 0.25f);
                    Sfx.At(Sound.VentSeal, damage.Point, 0.6f, 1.6f);
                }
                return false;
            }
            if (state == State.Stunned) damage.Amount *= stunnedDamageTaken;

            // A hit that would take her past her next phase mark stops right on it
            if (phaseAt != null && phase < phaseAt.Length)
            {
                float mark = phaseAt[phase] * health.Max;
                if (health.Current - damage.Amount <= mark)
                {
                    damage.Amount = health.Current - mark;
                    phase++;
                    phasePending = true;
                    phaseLockUntil = float.MaxValue;   // until the shift starts on the next frame
                    if (damage.Amount <= 0f) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Between phases: she rears up roaring and can't be hurt, a blast throws the player back, anything she was
        /// doing is called off, and her whole Brood Shield grows back.
        /// </summary>
        void PhaseShift()
        {
            CancelCharge();
            state = State.Waking;   // the same rearing-up as when she first wakes
            stateTimer = phaseShiftTime;
            phaseLockUntil = Time.time + phaseShiftTime;
            Plant();
            Pose(chargeSprite);
            if (sprite) sprite.Tint = Color.white;

            Vector3 middle = transform.position + Vector3.up * 2f;
            PixelFx.Flash(middle, Palette.White, 3.5f, 0.12f);
            PixelFx.Burst(middle, SacGlow, Energy, 44, 10f, 0.6f, 0.22f);
            PixelFx.Ring(transform.position, phaseBlastRadius, SacGlow, 48, 0.45f, 0.3f);
            PixelFx.Ring(transform.position, phaseBlastRadius * 0.6f, Palette.White, 32, 0.35f, 0.24f);
            ScreenShake.AddAt(middle, 0.9f, 40f);
            Sfx.At(Sound.HiveEnrage, middle, 1f, 0.7f);
            Sfx.At(Sound.TunnelerErupt, transform.position, 1f, 0.8f);

            // The blast: shoves the player away (it doesn't hurt)
            Vector3 away = player.position - transform.position;
            away.y = 0f;
            float distance = away.magnitude;
            if (playerMotor && distance < phaseBlastRadius)
            {
                float strength = 1f - distance / phaseBlastRadius;
                playerMotor.Push((distance > 0.01f ? away / distance : transform.forward) * phaseKnockback * Mathf.Max(0.4f, strength));
                playerMotor.Launch(5f * Mathf.Max(0.4f, strength));
            }

            foreach (BroodSac sac in sacs) if (sac) Destroy(sac.gameObject);
            sacs.Clear();
            GrowSacs();
            UpdateStatus();
        }

        void Stun(float seconds)
        {
            if (state == State.Charging) CancelCharge();
            float already = state == State.Stunned ? stateTimer : 0f;   // a stun on a stun doesn't cut it short
            state = State.Stunned;
            stateTimer = Mathf.Max(seconds, already);
            Pose(stunnedSprite);
            Plant();
            UpdateStatus();
        }

        /// <summary>
        /// She calls her brood: Scuttlers dig up out of the floor in a ring around her, each with a puff of dirt.
        /// More fodder for the player's shotgun, and more hits to heal from when venting.
        /// </summary>
        void Summon()
        {
            if (!hatchling) return;
            hatched.RemoveAll(h => !h);
            int count = Mathf.Min(summonCount + (enraged ? enragedExtraSummons : 0), maxBrood - hatched.Count);
            if (count <= 0) return;
            Sfx.At(Sound.HiveSummon, transform.position + Vector3.up * 2f, 1f, 0.85f);
            float turn = Random.value * 360f;
            for (int i = 0; i < count; i++)
            {
                float angle = (turn + 360f * i / count) * Mathf.Deg2Rad;
                Vector3 spot = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * summonRadius;
                if (!NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
                hatched.Add(Instantiate(hatchling, hit.position, Quaternion.identity));
                PixelFx.Burst(hit.position + Vector3.up * 0.2f, new Color(0.3f, 0.2f, 0.36f), Palette.EggPink, 10, 4f, 0.4f, 0.14f);
                PixelFx.Ring(hit.position, 1.2f, Palette.EggPink, 12, 0.25f, 0.14f);
            }
        }

        // ---- Core Surge -------------------------------------------------------------------------

        void SpawnVents()
        {
            if (!ventPrefab) return;
            for (int i = 0; i < ventCount; i++)
            {
                // Each vent's spot, nudged around the ring if the player is standing on it (a vent rising under the
                // player would trap them inside its mound)
                float degrees = 45f + 360f * i / ventCount;
                Vector3 spot = corePoint;
                for (int tries = 0; tries < 6; tries++)
                {
                    float angle = (degrees + tries * 15f) * Mathf.Deg2Rad;
                    spot = corePoint + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ventRadius;
                    Vector3 gap = player.position - spot;
                    gap.y = 0f;
                    if (gap.magnitude > 4f) break;
                }
                if (!NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
                CoreVent vent = Instantiate(ventPrefab, hit.position, Quaternion.identity);
                vent.Begin(this);
                vents.Add(vent);
            }
        }

        /// <summary>Picks a vent and starts drawing power through it. False if none is ready.</summary>
        bool StartCharging()
        {
            chargingVent = null;
            int ready = 0;
            foreach (CoreVent v in vents) if (v && v.Ready) ready++;
            if (ready == 0)
            {
                surgeTimer = 3f;   // every vent is spent: try again soon
                return false;
            }
            int pick = Random.Range(0, ready);
            foreach (CoreVent v in vents)
            {
                if (!v || !v.Ready) continue;
                if (pick-- == 0) { chargingVent = v; break; }
            }
            state = State.Charging;
            stateTimer = surgeCharge;
            Pose(chargeSprite);
            Plant();
            chargingVent.StartCharging(surgeCharge);
            Sfx.At(Sound.HiveWindup, transform.position, 1f, 0.7f);
            Sfx.At(Sound.HiveSummon, transform.position + Vector3.up * 2f, 1f, 0.75f);
            UpdateStatus();
            return true;
        }

        /// <summary>
        /// While a vent charges: power streams from it to her, the core's edge pulses, and she swells and flashes green.
        /// </summary>
        void Charge(float dt)
        {
            stateTimer -= dt;
            float progress = 1f - Mathf.Clamp01(stateTimer / surgeCharge);
            waveTimer -= dt;
            if (waveTimer <= 0f)
            {
                waveTimer = Mathf.Lerp(0.18f, 0.06f, progress);
                Vector3 chest = transform.position + Vector3.up * 2f;
                if (chargingVent) PixelFx.Bolt(chargingVent.Top, chest, Random.value < 0.5f ? Energy : Palette.White, Mathf.Lerp(0.06f, 0.16f, progress), 0.08f);
                PixelFx.Converge(chest, 2.5f, Energy, 6, 0.3f, 0.16f);
                PixelFx.Ring(corePoint + Vector3.up * 0.3f, 7f, Energy * 0.8f, 30, 0.2f, 0.2f);
            }
            if (sprite)
            {
                sprite.Squash = 0.2f * progress;
                sprite.Tint = Mathf.Repeat(Time.time * Mathf.Lerp(4f, 14f, progress), 1f) < 0.5f ? new Color(0.55f, 1f, 0.6f) : Color.white;
            }
            ScreenShake.AddAt(corePoint, 0.05f * progress, 40f);
            if (stateTimer <= 0f) ReleaseSurge();
        }

        void CancelCharge()
        {
            if (chargingVent) chargingVent.StopCharging();
            chargingVent = null;
        }

        /// <summary>The charge is done: the shockwaves start rolling out from the core.</summary>
        void ReleaseSurge()
        {
            CancelCharge();
            Pose(null);
            surgeTimer = surgeInterval * (enraged ? 0.7f : 1f);
            wavesLeft = shockwaves + (enraged ? 1 : 0);
            state = State.Surging;
            stateTimer = wavesLeft * shockwaveGap + 0.6f;
            SendWave();
            if (sprite)
            {
                sprite.Tint = Color.white;
                sprite.Squash = -0.3f;
            }
            UpdateStatus();
        }

        void SendWave()
        {
            wavesLeft--;
            waves.Add(new Wave { radius = 1.5f });
            PixelFx.Flash(corePoint + Vector3.up * 3.5f, Palette.White, 2.5f, 0.08f);
            PixelFx.Burst(corePoint + Vector3.up * 1f, Energy, Palette.White, 24, 8f, 0.5f, 0.2f);
            ScreenShake.AddAt(corePoint, 0.5f, 50f);
            Sfx.At(Sound.HiveSlam, corePoint, 1f, 0.8f);
            waveTimer = shockwaveGap;
        }

        /// <summary>Rolls every shockwave outward, draws it, and hits a player it passes under who's on the floor.</summary>
        void TickWaves(float dt)
        {
            if (state == State.Surging && wavesLeft > 0)
            {
                waveTimer -= dt;
                if (waveTimer <= 0f) SendWave();
            }
            if (waves.Count == 0) return;

            Vector3 offset = player.position - corePoint;
            float playerUp = player.position.y - corePoint.y;
            offset.y = 0f;
            float playerDistance = offset.magnitude;
            bool grounded = Physics.Raycast(player.position + Vector3.up * 0.3f, Vector3.down, 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (int i = waves.Count - 1; i >= 0; i--)
            {
                Wave w = waves[i];
                float before = w.radius;
                w.radius += shockwaveSpeed * dt;
                if (w.radius > shockwaveReach)
                {
                    waves.RemoveAt(i);
                    continue;
                }
                // Drawn a few times a second as a ring of chunks, like frames of animation
                w.drawTimer -= dt;
                if (w.drawTimer <= 0f)
                {
                    w.drawTimer = 0.05f;
                    int chunks = Mathf.Clamp(Mathf.RoundToInt(w.radius * 5f), 16, 140);
                    PixelFx.Ring(corePoint + Vector3.up * 0.15f, w.radius, Energy, chunks, 0.1f, 0.34f);
                    PixelFx.Ring(corePoint + Vector3.up * 0.45f, w.radius - 0.4f, Palette.White, chunks / 2, 0.08f, 0.2f);
                }
                // Passed under the player this frame?
                if (w.hit || playerDistance < before - 0.6f || playerDistance > w.radius + 0.6f) continue;
                if (!grounded || playerUp > shockwaveHeight) continue;   // jumped it, or up high
                w.hit = true;
                playerHealth?.TakeDamage(new DamageInfo
                {
                    Amount = shockwaveDamage,
                    Kind = DamageKind.Hazard,
                    Point = player.position,
                    Direction = playerDistance > 0.01f ? offset / playerDistance : Vector3.forward,
                    Distance = playerDistance,
                    Hits = 1,
                    Source = gameObject,
                });
                if (playerMotor)
                {
                    playerMotor.Push((playerDistance > 0.01f ? offset / playerDistance : Vector3.forward) * 6f);
                    playerMotor.Launch(4f);
                }
            }
        }

        /// <summary>Called by the charging vent when the player shoots it: everything she was building blows up on her.</summary>
        public void VentOverloaded(CoreVent vent)
        {
            if (vent != chargingVent) return;
            chargingVent = null;
            surgeTimer = surgeInterval * (enraged ? 0.7f : 1f);
            Vector3 chest = transform.position + Vector3.up * 2f;
            PixelFx.Bolt(vent.Top, chest, Palette.White, 0.3f, 0.15f);
            PixelFx.Burst(chest, Energy, Palette.White, 30, 8f, 0.5f, 0.2f);
            Sfx.At(Sound.HiveStagger, chest, 1f, 0.8f);
            if (sacs.Count > 0) BreakShield(0f);
            Stun(overloadStun);
        }

        // ---- Enrage, death, the bar ----------------------------------------------------------------

        void Enrage()
        {
            enraged = true;
            Vector3 middle = transform.position + Vector3.up * 2f;
            Sfx.At(Sound.HiveEnrage, middle, 1f, 0.75f);
            PixelFx.Burst(middle, SacGlow, Energy, 36, 9f, 0.5f, 0.2f);
            PixelFx.Ring(transform.position, 8f, SacGlow, 40, 0.4f, 0.26f);
            PixelFx.Ring(transform.position, 4f, Energy, 24, 0.3f, 0.2f);
            surgeTimer = Mathf.Min(surgeTimer, 4f);
        }

        void OnDied()
        {
            Pose(stunnedSprite);   // slumps where she falls
            CancelCharge();
            waves.Clear();
            foreach (BroodSac sac in sacs) if (sac) Destroy(sac.gameObject);
            sacs.Clear();
            foreach (CoreVent v in vents) if (v) v.Retire();
            vents.Clear();
            if (boss) boss.Status = null;
        }

        /// <summary>What the boss bar shows next to her name, and its color.</summary>
        void UpdateStatus()
        {
            if (!boss) return;
            boss.Shielded = sacs.Count > 0;
            boss.Status = state == State.Waking && phase > 0 ? "PHASE " + (phase + 1)
                        : state == State.Stunned ? "STUNNED" : sacs.Count > 0 ? "BROOD SHIELD" : null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.45f, 1f, 0.55f, 0.6f);
            Gizmos.DrawWireSphere(corePoint, ventRadius);
        }
    }
}
