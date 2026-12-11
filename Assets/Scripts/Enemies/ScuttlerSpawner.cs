using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace HyperInfinite
{
    /// Sends packs of Scuttlers in waves, each bigger than the one before. The next pack doesn't wait for the
    /// last to be wiped out: it comes once only a few are left, so the fight never goes quiet. It also waits
    /// while there's no room under a cap on how many can be alive at once. A big pack splits between two
    /// spawn points. From a chosen pack on, Spitters come along and hang back behind the Scuttlers.
    ///
    /// Every newcomer is put somewhere it can walk to from its spawn point in a straight line, on the NavMesh and
    /// inside the play area (EnemyPlacement), so however many come, none ends up inside a wall or rock, on top of one,
    /// or outside the arena. A spawn point with no such ground near it is left out, with a warning. Spitters fill
    /// rings around the spawn point, the side away from the player first.
    ///
    /// More Enemies takes any other kind of enemy: add a row with its prefab, the wave it joins from and how
    /// many come, and it arrives with the packs, counted in the waves like the rest. Nothing else needs changing.
    ///
    /// Everything that arrives bursts up out of the ground in a puff of dust, so a wave is seen coming.
    ///
    /// A wave only ends when everything it brought is dead, so a StallGuard watches every enemy this sends: one that's
    /// lost (stuck off the NavMesh, cut off on top of something, fallen out, or out of sight and getting nowhere) comes
    /// back up at the spawn point nearest the player, and the game never stalls.
    public class ScuttlerSpawner : MonoBehaviour
    {
        [Header("What and where")]
        [SerializeField] GameObject scuttlerPrefab;
        [Tooltip("A pack appears at one of these, chosen at random.")]
        [SerializeField] Transform[] spawnPoints = new Transform[0];

        [Header("Packs")]
        [SerializeField, Min(1)] int firstPackSize = 3;
        [Tooltip("How many more Scuttlers each new pack has.")]
        [SerializeField, Min(0)] int packGrowth = 1;
        [SerializeField, Min(1)] int maxPackSize = 8;
        [Tooltip("How many packs to send in total. 0 keeps going forever.")]
        [SerializeField, Min(0)] int packsToSpawn = 5;
        [Tooltip("Seconds after there's room for the next pack before it arrives.")]
        [SerializeField, Min(0f)] float timeBetweenPacks = 3f;
        [Tooltip("The next pack comes while this many of the last are still alive, so the fight never goes quiet. 0 waits until they're all dead.")]
        [SerializeField, Min(0)] int nextPackWhenLeft = 3;
        [Tooltip("Never more than this many Scuttlers alive at once; the next pack waits for room. A pack bigger than this still comes once the arena is empty.")]
        [SerializeField, Min(1)] int maxAlive = 22;
        [Tooltip("How spread out a pack is when it appears, in meters.")]
        [SerializeField, Min(0f)] float clusterRadius = 1.5f;
        [Tooltip("A pack bigger than this splits between two spawn points, so it comes at you from two sides. 0 never splits.")]
        [SerializeField, Min(0)] int splitAbove = 8;

        [Header("Ranged support")]   // SPITTER
        [Tooltip("The Spitter prefab. Leave empty for Scuttler-only packs.")]
        [SerializeField] GameObject spitterPrefab;
        [Tooltip("Spitters join packs from this pack number on (1 = the first pack).")]
        [SerializeField, Min(1)] int spittersFromPack = 2;
        [SerializeField, Min(0)] int spittersPerPack = 1;

        [Tooltip("How many more Spitters each new pack has.")]
        [SerializeField, Min(0)] int spitterGrowth = 1;
        [SerializeField, Min(0)] int maxSpittersPerPack = 4;
        [Tooltip("How far apart Spitters stand when they appear, in meters. A big group fills rings around the spawn point.")]
        [SerializeField, Min(0.5f)] float spitterSpacing = 2f;

        [Header("Armored support")]
        [Tooltip("Bigback prefab. Leave empty to disable armored enemies.")]
        [SerializeField] GameObject bigbackPrefab;
        [SerializeField, Min(1)] int bigbacksFromPack = 3;
        [SerializeField, Min(0)] int bigbacksPerPack = 1;
        [SerializeField, Min(0)] int maxBigbacksPerPack = 2;

        int BigbackCount(int index) => bigbackPrefab && index + 1 >= bigbacksFromPack
            ? Mathf.Min(maxBigbacksPerPack, bigbacksPerPack + (index + 1 - bigbacksFromPack) / 2) : 0;

        /// <summary>One more kind of enemy that joins the waves.</summary>
        [System.Serializable]
        public class Reinforcement
        {
            [Tooltip("The enemy's prefab. A row with none is skipped.")]
            public GameObject prefab;
            [Tooltip("It joins from this wave on (1 = the first).")]
            [Min(1)] public int fromPack = 1;
            [Tooltip("How many come in the first wave it joins.")]
            [Min(0)] public int perPack = 1;
            [Tooltip("One more comes for every this many waves after that. 0 never adds any.")]
            [Min(0)] public int oneMoreEvery = 2;
            [Tooltip("Never more than this many in one wave.")]
            [Min(0)] public int maxPerPack = 3;

            /// <summary>How many come with pack <paramref name="index"/>, counting from 0.</summary>
            public int Count(int index)
            {
                if (!prefab || index + 1 < fromPack) return 0;
                int more = oneMoreEvery > 0 ? (index + 1 - fromPack) / oneMoreEvery : 0;
                return Mathf.Min(maxPerPack, perPack + more);
            }
        }

        [Header("More enemies")]
        [Tooltip("Any other kinds of enemy that join the waves. Add a row for each, with its prefab.")]
        [SerializeField] Reinforcement[] reinforcements = new Reinforcement[0];

        [Header("Arriving")]
        [Tooltip("The color of the dust thrown up where an enemy arrives: the ground's own color.")]
        [SerializeField] Color arrivalDust = new Color(0.62f, 0.3f, 0.22f);

        int ReinforcementCount(int index)
        {
            int total = 0;
            for (int i = 0; i < reinforcements.Length; i++)
                if (reinforcements[i] != null) total += reinforcements[i].Count(index);
            return total;
        }

        [Header("Events")]
        [Tooltip("Sent with the pack number, starting at 1.")]
        public UnityEvent<int> onPackSpawned = new UnityEvent<int>();
        [Tooltip("Every pack has been sent and killed. The boss fight can start here.")]
        public UnityEvent onAllPacksCleared = new UnityEvent();
        [Tooltip("Every enemy a pack brought is dead, even if the next pack is already in. Sent with its wave number.")]
        public UnityEvent<int> onWaveCleared = new UnityEvent<int>();

        /// <summary>One wave's enemies, to tell when they're all dead.</summary>
        class PackRecord
        {
            public int wave;
            public readonly List<GameObject> members = new List<GameObject>(24);
        }
        readonly List<PackRecord> packs = new List<PackRecord>(8);
        readonly Stack<PackRecord> spareRecords = new Stack<PackRecord>(8);

        readonly List<GameObject> alive = new List<GameObject>();   // every enemy this spawner sent that's still alive
        readonly List<GameObject> lastPack = new List<GameObject>(24);   // the pack just sent, Spitters included
        readonly List<Vector3> placed = new List<Vector3>(32);   // where this pack's Spitters will stand
        readonly List<int> usable = new List<int>(8);   // the spawn points with ground to come up on
        Vector3[] anchors;                                 // each one's place on the NavMesh
        StallGuard guard;
        int packsSpawned;
        float timer;
        bool cleared, waiting;
        Transform player;

        const int SpitterRings = 6;      // rings tried around the spawn point before the rest share it
        const float ComeBackAway = 8f;   // a lost enemy comes back up at least this far from the player

        // Read-only, for the HUD's wave counter.
        /// <summary>The wave in progress (the pack last sent), starting at 1; 0 before the first.</summary>
        public int Wave => packsSpawned;
        /// <summary>How many waves there are in all; 0 means they keep coming.</summary>
        public int TotalWaves => packsToSpawn;
        /// <summary>Enemies this spawner sent that are still alive, from any wave.</summary>
        public int ScuttlersLeft
        {
            get
            {
                int count = 0;
                for (int i = 0; i < alive.Count; i++) if (alive[i]) count++;
                return count;
            }
        }
        /// <summary>Seconds until the next wave arrives, while it's on its way; 0 otherwise.</summary>
        public float NextWaveIn => waiting && !cleared ? Mathf.Max(0f, timer) : 0f;
        /// <summary>Every wave has been sent and killed.</summary>
        public bool AllCleared => cleared;
        /// <summary>The last wave whose enemies are all dead, and when; 0 and long ago before the first. For the HUD's WAVE N CLEARED.</summary>
        public int LastClearedWave { get; private set; }
        public float LastClearedTime { get; private set; } = -100f;
        /// <summary>The enemies of the pack just sent, Spitters included, for whatever listens to onPackSpawned (PowerUpDrops' safety net).</summary>
        public IReadOnlyList<GameObject> LastPack => lastPack;

        void Awake()
        {
            guard = new StallGuard(this);
        }

        void Update()
        {
            // A destroyed object counts as null in Unity, so this drops the dead ones from the list
            alive.RemoveAll(scuttler => scuttler == null);
            guard.Tick(Time.deltaTime, Player());
            CheckWavesCleared();

            // Every pack sent and killed: announce it once, then stop
            int total = TotalWaves;
            if (total > 0 && packsSpawned >= total)
            {
                if (alive.Count == 0 && !cleared)
                {
                    cleared = true;
                    onAllPacksCleared.Invoke();
                    Debug.Log("All Scuttler packs cleared");
                }
                return;
            }

            // The next pack comes once the last is down to a few, and there's room for it under the cap.
            int next = PackSize(packsSpawned) + BigbackCount(packsSpawned) + ReinforcementCount(packsSpawned);
            bool room = alive.Count <= nextPackWhenLeft && (alive.Count == 0 || alive.Count + next <= maxAlive);
            if (!room)
            {
                waiting = false;
                return;
            }
            if (!waiting)
            {
                waiting = true;
                timer = packsSpawned == 0 ? 1f : timeBetweenPacks;   // a short pause before the first pack
            }
            timer -= Time.deltaTime;
            if (timer > 0f) return;

            waiting = false;
            SpawnPack();
        }

        /// <summary>A wave is cleared once every enemy it brought is dead, whatever else is still alive.</summary>
        void CheckWavesCleared()
        {
            for (int p = packs.Count - 1; p >= 0; p--)
            {
                PackRecord pack = packs[p];
                bool anyAlive = false;
                for (int i = 0; i < pack.members.Count; i++)
                    if (pack.members[i]) { anyAlive = true; break; }
                if (anyAlive) continue;
                packs.RemoveAt(p);
                spareRecords.Push(pack);
                LastClearedWave = pack.wave;
                LastClearedTime = Time.time;
                onWaveCleared.Invoke(pack.wave);
            }
        }

        /// <summary>How big pack <paramref name="index"/> is, counting from 0.</summary>
        int PackSize(int index) => Mathf.Min(maxPackSize, firstPackSize + packGrowth * index);

        void SpawnPack()
        {
            if (!scuttlerPrefab || !FindAnchors())
            {
                Debug.LogWarning("ScuttlerSpawner needs a Scuttler prefab and at least one spawn point on the NavMesh, inside the play area.", this);
                enabled = false;
                return;
            }

            int count = usable.Count;
            int firstSlot = Random.Range(0, count);
            int first = usable[firstSlot];
            lastPack.Clear();
            int size = PackSize(packsSpawned);
            // A big pack splits: every other Scuttler comes from a second, different spawn point.
            int second = splitAbove > 0 && size > splitAbove && count > 1 ? usable[(firstSlot + Random.Range(1, count)) % count] : first;

            Vector3 firstAnchor = anchors[first];
            Vector3 secondAnchor = anchors[second];
            for (int i = 0; i < size; i++)
            {
                bool even = i % 2 == 0;
                Transform point = spawnPoints[even ? first : second];
                Vector3 anchor = even ? firstAnchor : secondAnchor;
                // Scatter each Scuttler a little around the spawn point, on ground it can walk to from there
                Vector2 offset = Random.insideUnitCircle * clusterRadius;
                Vector3 position = EnemyPlacement.Walkable(anchor, anchor + new Vector3(offset.x, 0f, offset.y), out Vector3 spot) ? spot : anchor;

                GameObject scuttler = Instantiate(scuttlerPrefab, position, point.rotation);
                alive.Add(scuttler);
                lastPack.Add(scuttler);
                Arrive(position, false);
            }
            Arrive(firstAnchor, true);
            if (second != first) Arrive(secondAnchor, true);

            // SPITTER: from a chosen pack on, Spitters hang back behind the pack's first spawn point
            int spitterCount = 0;
            if (spitterPrefab && packsSpawned + 1 >= spittersFromPack)
            {
                Transform spitterPoint = spawnPoints[first];
                // How many Spitters this pack gets: starts at Spitters Per Pack, then grows each pack
                int packsWithSpitters = packsSpawned + 1 - spittersFromPack;
                spitterCount = Mathf.Min(maxSpittersPerPack, spittersPerPack + spitterGrowth * packsWithSpitters);
                PlaceSpitters(firstAnchor, spitterCount);
                for (int i = 0; i < spitterCount; i++)
                {
                    GameObject spitter = Instantiate(spitterPrefab, placed[i], spitterPoint.rotation);
                    alive.Add(spitter);
                    lastPack.Add(spitter);   // a Spitter is part of its wave, for the HYPER safety net too
                    Arrive(placed[i], false);
                }
            }

            // Use the same NavMesh and play-area checks as the other enemies.
            // Keep Bigbacks in the pack records so wave completion and drops include them.
            int bigbacks = BigbackCount(packsSpawned);
            int armoredSpawned = 0;
            if (spitterCount == 0) placed.Clear();
            for (int i = 0; i < bigbacks; i++)
            {
                int pointIndex = usable[(firstSlot + i) % count];
                Transform point = spawnPoints[pointIndex];
                Vector3 anchor = anchors[pointIndex];
                Vector3 position = anchor;
                bool found = false;
                for (int ring = 1; ring <= 3 && !found; ring++)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        float angle = (k + i * 3) * Mathf.PI / 4f;
                        Vector3 wanted = anchor + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (clusterRadius + ring * 2f);
                        if (EnemyPlacement.Walkable(anchor, wanted, out Vector3 spot) && Clear(spot, 2f))
                        {
                            position = spot;
                            found = true;
                            break;
                        }
                    }
                }
                // If no separated spot exists, fall back to the anchor only if it is valid.
                if (!found && !EnemyPlacement.Walkable(anchor, anchor, out position)) continue;
                GameObject bigback = Instantiate(bigbackPrefab, position, point.rotation);
                placed.Add(position);
                alive.Add(bigback);
                lastPack.Add(bigback);
                armoredSpawned++;
                Arrive(position, true);
            }

            // MORE ENEMIES: every other kind, spread around the pack's spawn points, clear of what's already placed
            int others = 0;
            for (int r = 0; r < reinforcements.Length; r++)
            {
                Reinforcement kind = reinforcements[r];
                int wanted = kind != null ? kind.Count(packsSpawned) : 0;
                for (int i = 0; i < wanted; i++)
                {
                    int pointIndex = usable[(firstSlot + 1 + r + i) % count];
                    Transform point = spawnPoints[pointIndex];
                    if (!Separate(anchors[pointIndex], others, out Vector3 position)) continue;
                    GameObject enemy = Instantiate(kind.prefab, position, point.rotation);
                    placed.Add(position);
                    alive.Add(enemy);
                    lastPack.Add(enemy);   // part of its wave, like the rest
                    others++;
                    Arrive(position, true);
                }
            }

            for (int i = 0; i < lastPack.Count; i++) guard.Add(lastPack[i]);
            packsSpawned++;
            PackRecord record = spareRecords.Count > 0 ? spareRecords.Pop() : new PackRecord();
            record.wave = packsSpawned;
            record.members.Clear();
            record.members.AddRange(lastPack);
            packs.Add(record);
            onPackSpawned.Invoke(packsSpawned);
            Debug.Log("Pack " + packsSpawned + ": " + size + " Scuttlers, " + spitterCount + " Spitters, " + armoredSpawned + " Bigbacks, " + others + " others");
        }

        /// <summary>
        /// Somewhere near <paramref name="anchor"/> that's walkable and a couple of meters clear of everything already
        /// placed this pack: rings around the spawn point, from the inside out. Falls back to the spawn point itself.
        /// </summary>
        bool Separate(Vector3 anchor, int salt, out Vector3 position)
        {
            for (int ring = 1; ring <= 3; ring++)
            {
                for (int k = 0; k < 8; k++)
                {
                    float angle = (k + salt * 3) * Mathf.PI / 4f + ring * 0.4f;
                    Vector3 wanted = anchor + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (clusterRadius + ring * 2f);
                    if (EnemyPlacement.Walkable(anchor, wanted, out position) && Clear(position, 2f)) return true;
                }
            }
            return EnemyPlacement.Walkable(anchor, anchor, out position);
        }

        /// <summary>
        /// The puff where an enemy comes up out of the ground: a ring of dust and a flash, and for the big ones and
        /// each spawn point, clods thrown up as well.
        /// </summary>
        void Arrive(Vector3 position, bool big)
        {
            PixelFx.Ring(position, big ? 1.8f : 1f, arrivalDust, big ? 14 : 8, 0.25f, big ? 0.2f : 0.14f);
            if (!big) return;
            PixelFx.Geyser(position, arrivalDust, Color.Lerp(arrivalDust, Color.black, 0.45f), 10, 6f, 0.6f, 0.2f);
            PixelFx.Flash(position + Vector3.up * 0.7f, Palette.White, 0.7f, 0.05f);
        }

        /// <summary>
        /// Each spawn point's place on the NavMesh, which every newcomer from it must be able to walk to, worked out
        /// once (the NavMesh is built as the level loads and doesn't change). A spawn point with none near it, or
        /// outside the play area, is left out with a warning, rather than putting enemies where they can't move.
        /// False if none is left.
        /// </summary>
        bool FindAnchors()
        {
            if (anchors != null) return usable.Count > 0;
            anchors = new Vector3[spawnPoints.Length];
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (!spawnPoints[i]) continue;
                if (EnemyPlacement.Ground(spawnPoints[i].position, out anchors[i])) usable.Add(i);
                else Debug.LogWarning("ScuttlerSpawner: " + spawnPoints[i].name + " has no NavMesh within 3 m inside the play area, so nothing comes from it.", spawnPoints[i]);
            }
            return usable.Count > 0;
        }

        /// <summary>
        /// Fills <see cref="placed"/> with where <paramref name="count"/> Spitters stand: rings around the spawn point,
        /// from the inside out, about <see cref="spitterSpacing"/> apart, each on ground it can walk to. The half of
        /// each ring away from the player fills first, so they hang back behind the Scuttlers. If the spawn point is
        /// too hemmed in for them all, the rest share it, and their agents push them apart.
        /// </summary>
        void PlaceSpitters(Vector3 anchor, int count)
        {
            placed.Clear();
            Transform target = Player();
            // The direction away from the player, as an angle; any if there's no player.
            float back = Random.value * Mathf.PI * 2f;
            if (target)
            {
                Vector3 away = anchor - target.position;
                if (away.x * away.x + away.z * away.z > 0.01f) back = Mathf.Atan2(away.z, away.x);
            }
            float apart = spitterSpacing * 0.8f;   // a spot can move a little onto the NavMesh
            for (int pass = 0; pass < 2 && placed.Count < count; pass++)   // the back halves, then the rest
            {
                for (int ring = 1; ring <= SpitterRings && placed.Count < count; ring++)
                {
                    float radius = clusterRadius + ring * spitterSpacing;
                    int slots = Mathf.Max(6, Mathf.FloorToInt(2f * Mathf.PI * radius / spitterSpacing));
                    for (int k = 0; k < slots && placed.Count < count; k++)
                    {
                        // Out from straight behind, alternating sides: 0, +1, -1, +2, -2 ...
                        int step = (k + 1) / 2 * (k % 2 == 0 ? 1 : -1);
                        float turn = step * 2f * Mathf.PI / slots;
                        if ((Mathf.Abs(turn) <= Mathf.PI * 0.5f) != (pass == 0)) continue;
                        float angle = back + turn + (ring % 2) * Mathf.PI / slots;   // every other ring staggered
                        Vector3 wanted = anchor + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                        if (EnemyPlacement.Walkable(anchor, wanted, out Vector3 spot) && Clear(spot, apart)) placed.Add(spot);
                    }
                }
            }
            while (placed.Count < count) placed.Add(anchor);
        }

        /// <summary>The player, found once.</summary>
        Transform Player()
        {
            if (!player)
            {
                var controls = FindAnyObjectByType<PlayerControls>();
                if (controls) player = controls.transform;
            }
            return player;
        }

        // ---- For the StallGuard -------------------------------------------------------------------

        /// <summary>The lowest spawn point's height: roughly the floor, for telling an enemy has fallen out.</summary>
        internal float FloorHeight
        {
            get
            {
                float low = transform.position.y;
                if (anchors == null) return low;
                for (int i = 0; i < usable.Count; i++) low = i == 0 ? anchors[usable[i]].y : Mathf.Min(low, anchors[usable[i]].y);
                return low;
            }
        }

        /// <summary>The spawn point nearest <paramref name="at"/>, on the NavMesh. False before any pack has come.</summary>
        internal bool NearestAnchor(Vector3 at, out Vector3 anchor)
        {
            anchor = at;
            float best = float.PositiveInfinity;
            if (anchors == null) return false;
            for (int i = 0; i < usable.Count; i++)
            {
                float d = (anchors[usable[i]] - at).sqrMagnitude;
                if (d < best) { best = d; anchor = anchors[usable[i]]; }
            }
            return best < float.PositiveInfinity;
        }

        /// <summary>
        /// Where a lost enemy comes back up: the spawn point nearest the player that's at least
        /// <see cref="ComeBackAway"/> meters from them (the farthest, if none is), a little to one side of it, so a
        /// few brought back together don't stand in one spot.
        /// </summary>
        internal bool ComeBackSpot(Vector3 near, out Vector3 spot)
        {
            spot = near;
            if (!FindAnchors()) return false;
            int best = -1, farthest = -1;
            float bestDistance = float.PositiveInfinity, farDistance = -1f;
            for (int i = 0; i < usable.Count; i++)
            {
                Vector3 gap = anchors[usable[i]] - near;
                gap.y = 0f;
                float d = gap.magnitude;
                if (d >= ComeBackAway && d < bestDistance) { bestDistance = d; best = usable[i]; }
                if (d > farDistance) { farDistance = d; farthest = usable[i]; }
            }
            Vector3 anchor = anchors[best >= 0 ? best : farthest];
            Vector2 offset = Random.insideUnitCircle * clusterRadius;
            spot = EnemyPlacement.Walkable(anchor, anchor + new Vector3(offset.x, 0f, offset.y), out Vector3 beside) ? beside : anchor;
            return true;
        }

        /// <summary>The puff of dust as a lost enemy comes back up.</summary>
        internal void ArriveAt(Vector3 spot) => Arrive(spot, true);

        bool Clear(Vector3 spot, float apart)
        {
            for (int i = 0; i < placed.Count; i++)
                if ((placed[i] - spot).sqrMagnitude < apart * apart) return false;
            return true;
        }
    }
}