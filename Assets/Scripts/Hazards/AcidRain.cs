using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// HAZARD 6. Acid Rain: every so often a sickly green cloud gathers overhead somewhere near the player and
    /// pours acid on the ground below it, slowly hurting anything standing underneath.
    ///
    /// HAZARD UNIQUE MECHANIC (6): the cloud hunts you, slowly, and you can hide from it. While it rains it drifts
    /// toward the player at a walk, so standing still in a fight gets you rained on; keep moving and it can't keep
    /// up. Anything solid between you and the cloud keeps the rain off: duck under a ledge, an overhang or an
    /// archway and you're dry. The acid isn't picky either: Arachturns caught under it burn too, so a pack can be
    /// led through it.
    ///
    /// Before it rains there's a warning: the cloud gathers for a couple of seconds with a rising rumble, and a
    /// ring on the ground shows where the rain will fall.
    ///
    /// Put one Acid Rain object anywhere in a level (where it is doesn't matter). It only rains while the
    /// level's waves are still going.
    /// </summary>
    public class AcidRain : MonoBehaviour
    {
        [Header("When")]
        [Tooltip("Seconds after the level starts before the first cloud.")]
        [SerializeField, Min(0f)] float firstCloudAfter = 25f;
        [Tooltip("Seconds between one cloud ending and the next one starting: somewhere between these two, picked afresh each time.")]
        [SerializeField] Vector2 timeBetween = new Vector2(12f, 20f);

        [Header("Where")]
        [Tooltip("A new cloud gathers this far from the player, in meters: somewhere between these two. Not right on top of you.")]
        [SerializeField] Vector2 distanceFromPlayer = new Vector2(3f, 8f);
        [Tooltip("How high the cloud hangs over the ground, in meters. It hangs lower under a low ceiling.")]
        [SerializeField, Min(2f)] float cloudHeight = 7f;

        [Header("The cloud")]
        [Tooltip("How far the rain reaches across the ground, in meters.")]
        [SerializeField, Min(1f)] float radius = 4f;
        [Tooltip("Seconds it gathers before it rains. This is the warning.")]
        [SerializeField, Min(0f)] float gatherTime = 2.2f;
        [Tooltip("Seconds it rains for.")]
        [SerializeField, Min(1f)] float rainTime = 8f;
        [Tooltip("How fast it drifts toward the player while it rains, in meters per second. Slower than walking.")]
        [SerializeField, Min(0f)] float driftSpeed = 1.3f;

        [Header("The acid")]
        [Tooltip("Damage to anything out in the rain, every tick.")]
        [SerializeField, Min(0f)] float damagePerTick = 3f;
        [Tooltip("Seconds between damage ticks.")]
        [SerializeField, Min(0.1f)] float tickInterval = 0.5f;
        [Tooltip("If on, the acid burns Arachturns too, not only the player.")]
        [SerializeField] bool hurtsEnemies = true;

        [Header("Look")]
        [SerializeField] Color cloud = new Color(0.24f, 0.30f, 0.18f);
        [SerializeField] Color cloudDark = new Color(0.12f, 0.15f, 0.10f);
        [Tooltip("The acid itself, the same bright green as the Spitters' globs and the acid pools.")]
        [SerializeField] Color acid = new Color(0.42f, 1f, 0.2f);
        [SerializeField] Color acidPale = new Color(0.8f, 1f, 0.6f);

        enum State { Waiting, Gathering, Raining }

        const float DropSpeed = 18f;     // meters per second the drops fall
        const int DropsPerSecond = 90;
        const int SplashesPerSecond = 22;

        readonly Collider[] caught = new Collider[64];
        readonly System.Collections.Generic.HashSet<IDamageable> burned = new System.Collections.Generic.HashSet<IDamageable>();

        State state = State.Waiting;
        Transform player;
        ScuttlerSpawner waves;
        Transform cloudPoint;            // follows the cloud, so the rain's sound comes from it
        Vector3 ground;                  // the spot on the ground under the middle of the cloud
        float height, timer, puffTimer, ringTimer, tickTimer, dropDebt, splashDebt;
        int rainLoop;

        void Start()
        {
            timer = firstCloudAfter;
            waves = FindAnyObjectByType<ScuttlerSpawner>();
            cloudPoint = new GameObject("Acid Rain Cloud").transform;
            cloudPoint.SetParent(transform, false);
        }

        void OnDisable()
        {
            Sfx.Stop(rainLoop);
            rainLoop = 0;
        }

        void Update()
        {
            if (!FindPlayer()) return;
            float dt = Time.deltaTime;
            timer -= dt;
            switch (state)
            {
                case State.Waiting:
                    bool wavesOver = waves && waves.AllCleared;
                    if (timer <= 0f && !wavesOver && !LevelFlow.Leaving) StartGathering();
                    break;
                case State.Gathering:
                    Gather(dt);
                    if (timer <= 0f) StartRaining();
                    break;
                case State.Raining:
                    Rain(dt);
                    if (timer <= 0f) Stop();
                    break;
            }
        }

        /// <summary>Picks a spot near the player and starts the cloud gathering over it.</summary>
        void StartGathering()
        {
            Vector2 way = Random.insideUnitCircle.normalized * Random.Range(distanceFromPlayer.x, distanceFromPlayer.y);
            Vector3 guess = player.position + new Vector3(way.x, 0f, way.y);
            if (!NavMesh.SamplePosition(guess, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                !NavMesh.SamplePosition(player.position, out hit, 5f, NavMesh.AllAreas))
            {
                timer = 3f;   // nowhere to put it: try again in a moment
                return;
            }
            ground = hit.position;
            height = HeightAt(ground);
            cloudPoint.position = ground + Vector3.up * height;
            state = State.Gathering;
            timer = gatherTime;
            puffTimer = ringTimer = 0f;
            Sfx.At(Sound.RainGather, cloudPoint.position, 1f, 1f);
        }

        /// <summary>The warning: the cloud thickens overhead and a ring on the ground shows where it will rain.</summary>
        void Gather(float dt)
        {
            float progress = gatherTime > 0f ? 1f - Mathf.Clamp01(timer / gatherTime) : 1f;
            puffTimer -= dt;
            if (puffTimer <= 0f)
            {
                puffTimer = 0.2f;
                Vector3 top = cloudPoint.position;
                PixelFx.Cloud(top, radius * Mathf.Lerp(0.5f, 0.9f, progress), cloud, cloudDark, Mathf.RoundToInt(Mathf.Lerp(3f, 10f, progress)), 1.1f, 0.55f, 0.25f);
                PixelFx.Converge(top, radius * 1.2f, cloudDark, 6, 0.4f, 0.3f);
            }
            ringTimer -= dt;
            if (ringTimer <= 0f)
            {
                ringTimer = Mathf.Lerp(0.6f, 0.25f, progress);   // faster as it gets closer
                PixelFx.Ring(ground + Vector3.up * 0.05f, radius, acid, 30, 0.3f, 0.16f);
            }
        }

        void StartRaining()
        {
            state = State.Raining;
            timer = rainTime;
            tickTimer = tickInterval * 0.5f;
            PixelFx.Flash(cloudPoint.position, acidPale, 1.6f, 0.08f);
            ScreenShake.AddAt(ground, 0.2f, radius * 3f);
            rainLoop = Sfx.Loop(Sound.AcidRain, cloudPoint, 1f, 1f);
        }

        void Rain(float dt)
        {
            // Drift toward the player, slower than they can walk, keeping to the ground under it
            Vector3 toward = player.position - ground;
            toward.y = 0f;
            if (toward.magnitude > 0.5f)
            {
                Vector3 next = ground + toward.normalized * driftSpeed * dt;
                if (NavMesh.SamplePosition(next, out NavMeshHit hit, 2f, NavMesh.AllAreas)) next = hit.position;
                ground = next;
                height = Mathf.MoveTowards(height, HeightAt(ground), dt * 2f);
                cloudPoint.position = ground + Vector3.up * height;
            }

            float fading = Mathf.Clamp01(timer / 1.2f);   // the last second or so, it thins out
            Vector3 top = cloudPoint.position;
            puffTimer -= dt;
            if (puffTimer <= 0f)
            {
                puffTimer = 0.2f;
                PixelFx.Cloud(top, radius * 0.9f, cloud, cloudDark, Mathf.RoundToInt(10 * fading) + 2, 1.1f, 0.55f, 0.25f);
            }
            ringTimer -= dt;
            if (ringTimer <= 0f)
            {
                ringTimer = 0.7f;
                PixelFx.Ring(ground + Vector3.up * 0.05f, radius, acid * 0.7f, 30, 0.5f, 0.12f);   // the edge of the rain
            }

            // The drops: little green squares falling fast, and splashes where they land
            dropDebt += DropsPerSecond * fading * dt;
            float fall = height / DropSpeed;
            while (dropDebt >= 1f)
            {
                dropDebt -= 1f;
                Vector2 spot = Random.insideUnitCircle * radius;
                Vector3 from = top + new Vector3(spot.x, Random.Range(-0.4f, 0.2f), spot.y);
                PixelFx.Mote(from, Vector3.down * DropSpeed, Random.value < 0.75f ? acid : acidPale, Random.Range(0.05f, 0.08f), fall);
            }
            splashDebt += SplashesPerSecond * fading * dt;
            while (splashDebt >= 1f)
            {
                splashDebt -= 1f;
                Vector2 spot = Random.insideUnitCircle * radius;
                PixelFx.Sparks(ground + new Vector3(spot.x, 0.05f, spot.y), Vector3.up, acid, 2, 2.5f, 0.2f);
            }
            if (rainLoop != 0) Sfx.SetLoop(rainLoop, fading, 1f);

            tickTimer -= dt;
            if (tickTimer <= 0f)
            {
                tickTimer = tickInterval;
                Burn(top);
            }
        }

        /// <summary>Hurts everything out in the rain: under the cloud, with nothing solid over it.</summary>
        void Burn(Vector3 top)
        {
            burned.Clear();
            Vector3 middle = ground + Vector3.up * (height * 0.5f);
            Vector3 halfSize = new Vector3(radius, height * 0.5f + 1f, radius);
            int count = Physics.OverlapBoxNonAlloc(middle, halfSize, caught, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider c = caught[i];
                if (!c) continue;
                IDamageable target = c.GetComponentInParent<IDamageable>();
                if (target == null || burned.Contains(target) || !(target is Component part)) continue;
                bool isPlayer = c.GetComponentInParent<PlayerControls>() != null;
                if (!isPlayer && !hurtsEnemies) continue;
                if (!(target is Health)) continue;   // only creatures burn: not vents, eggs or webs

                // Inside the circle of rain?
                Vector3 at = c.bounds.center;
                Vector3 offset = at - ground;
                offset.y = 0f;
                if (offset.sqrMagnitude > radius * radius) continue;
                burned.Add(target);
                if (Sheltered(at, top.y, part.transform.root)) continue;

                target.TakeDamage(new DamageInfo
                {
                    Amount = damagePerTick,
                    Kind = DamageKind.Hazard,
                    Point = at,
                    Direction = Vector3.down,
                    Distance = 0f,
                    Hits = 1,
                    Source = gameObject,
                });
                if (isPlayer) Sfx.Play(Sound.AcidSizzle, 0.7f, 1.15f);
                PixelFx.Sparks(at + Vector3.up * 0.8f, Vector3.up, acidPale, 3, 2f, 0.2f);
            }
        }

        /// <summary>True if something solid is between this spot and the cloud: a ledge, an overhang, a roof.</summary>
        static bool Sheltered(Vector3 at, float cloudY, Transform owner)
        {
            Vector3 from = at + Vector3.up * 0.9f;
            float up = cloudY - from.y;
            if (up <= 0.1f) return false;
            return Raycasts.Nearest(from, Vector3.up, up, owner, out RaycastHit hit, false) &&
                   hit.collider.GetComponentInParent<IDamageable>() == null;   // another creature isn't an umbrella
        }

        /// <summary>How high a cloud can hang over this spot: its usual height, or a little under the ceiling.</summary>
        float HeightAt(Vector3 spot)
        {
            Vector3 from = spot + Vector3.up * 0.5f;
            if (Physics.Raycast(from, Vector3.up, out RaycastHit hit, cloudHeight + 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return Mathf.Max(2.5f, hit.distance + 0.5f - 0.8f);
            return cloudHeight;
        }

        void Stop()
        {
            state = State.Waiting;
            timer = Random.Range(Mathf.Min(timeBetween.x, timeBetween.y), Mathf.Max(timeBetween.x, timeBetween.y));
            Sfx.Stop(rainLoop);
            rainLoop = 0;
        }

        bool FindPlayer()
        {
            if (player) return true;
            var controls = FindAnyObjectByType<PlayerControls>();
            if (!controls) return false;
            player = controls.transform;
            return true;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.42f, 1f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
