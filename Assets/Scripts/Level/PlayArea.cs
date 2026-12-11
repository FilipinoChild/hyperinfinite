using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// The arena's playable space, and what keeps the player in it and within the enemies' reach.
    ///
    /// The arena's own walls are only 6 m tall, and a blast jump with a double jump on top, a climb onto one of the
    /// tall rock spires by the walls, or a jump from an arch could clear them. So when the scene starts this raises
    /// an invisible wall up to <see cref="wallHeight"/> along each side, over the arena's own. They're on the
    /// Ignore Raycast layer: they stop the player, but shots, bashes and enemies' checks pass straight through them,
    /// so nothing sparks against an invisible wall in the sky. They have no renderer, so the NavMesh ignores them.
    ///
    /// As a last resort, PlayerRespawn checks <see cref="Contains"/>: anyone who ends up outside is put back on the
    /// last ground they stood on inside, and ground outside is never remembered as safe.
    ///
    /// No perching: PlayerRespawn asks <see cref="OutOfReach"/> where the player stands, and where they'd come down
    /// when they're in the air. Out of reach means no enemy can bite you there. With Enemy Reach on, that's judged from
    /// where the enemies can actually walk: once the NavMesh is built, this reads it, keeps the one big piece the
    /// enemies walk on (not the little islands on top of rocks they can't climb to), and works out for every spot
    /// whether a Scuttler can get within its bite (<see cref="reachAcross"/> along the ground) and is no more than
    /// <see cref="perchHeight"/> below you. So the tops of the spires and arches, the middle of a wide boulder and a
    /// pocket behind rocks all count, whatever their height, and anything an enemy can reach never does. With it off,
    /// only being higher than <see cref="perchHeight"/> above the floor counts.
    ///
    /// Touching down out of reach and jumping off again is fine. Standing (or being stuck) out of reach for
    /// <see cref="perchGrace"/> seconds, or spending <see cref="perchLimit"/> seconds over out-of-reach ground in all,
    /// standing or hopping, puts you back on the last ground you stood on within reach. Jumping doesn't reset either:
    /// only standing on ground an enemy can reach does. It never pushes or lifts you.
    ///
    /// Put one on the arena's root, centered on the floor. The size is the inside of the walls.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayArea : MonoBehaviour
    {
        const int IgnoreRaycastLayer = 2;
        const float ReachCell = 0.25f;     // the reach map's squares, in meters
        const float JoinStep = 0.6f;       // NavMesh in neighbouring squares this close in height is the same ground

        [Tooltip("Width and depth of the playable space, from the inside face of one wall to the other, in meters.")]
        [SerializeField] Vector2 size = new Vector2(63.7f, 63.7f);
        [Tooltip("How tall the invisible walls are, from the floor. Far more than any jump, blast jump or climb can reach.")]
        [SerializeField, Min(1f)] float wallHeight = 60f;
        [Tooltip("How thick the invisible walls are, in meters, built outward from the playable space.")]
        [SerializeField, Min(0.1f)] float wallThickness = 2f;
        [Tooltip("How far past the walls counts as outside, in meters, so brushing against one never does.")]
        [SerializeField, Min(0f)] float margin = 1f;

        [Header("No perching")]
        [Tooltip("Higher than this above the ground the enemies stand on, nothing can reach you: Scuttlers pounce about 3.2 m. With Enemy Reach off it's measured from the floor. 0 allows standing anywhere.")]
        [SerializeField, Min(0f)] float perchHeight = 3.3f;
        [Tooltip("Seconds you can stand (or be stuck) out of reach before you're put back: long enough to land and jump off again.")]
        [SerializeField, Min(0f)] float perchGrace = 0.6f;
        [Tooltip("Seconds you can spend over out-of-reach ground in all, standing or hopping, before you're put back. Jumping doesn't reset it; only standing where an enemy can reach does.")]
        [SerializeField, Min(0f)] float perchLimit = 1.2f;
        [Tooltip("Judge reach from where the enemies can actually walk (the NavMesh), so wide boulder tops and pockets behind rocks count as out of reach too, not only height. Off: only standing higher than Perch Height above the floor counts.")]
        [SerializeField] bool enemyReach;
        [Tooltip("How far across the ground a Scuttler can bite from, in meters: its attack range.")]
        [SerializeField, Min(0f)] float reachAcross = 1.8f;

        static PlayArea current;

        // The reach map: for each square, the highest ground an enemy can stand on within reachAcross of it, or
        // negative infinity if there's none. Built once, the first time it's needed after the NavMesh exists.
        float[] reachTop;
        int reachCols, reachRows;
        float reachX0, reachZ0;
        bool reachTried, reachReady;

        /// <summary>Seconds a player may stand out of reach before being put back.</summary>
        public float PerchGrace => perchGrace;
        /// <summary>Seconds a player may spend over out-of-reach ground in all, standing or hopping, before being put back.</summary>
        public float PerchLimit => perchLimit;

        /// <summary>The play area of the scene that's running, if it has one.</summary>
        public static PlayArea Current => current;

        void Awake()
        {
            BuildWalls();
        }

        void Start()
        {
            if (enemyReach) EnsureReachMap();   // every Awake has run, so the NavMesh is built; read it now, not mid-fight
        }

        void OnEnable()
        {
            current = this;
        }

        void OnDisable()
        {
            if (current == this) current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            current = null;   // with domain reload off, nothing from the last Play carries over
        }

        /// <summary>True if <paramref name="point"/> is inside the walls, give or take the margin. Height doesn't count.</summary>
        public bool Contains(Vector3 point) => Contains(point, margin);

        /// <summary>
        /// True if <paramref name="point"/> is inside the walls, with <paramref name="slack"/> meters to spare past
        /// them; a negative slack asks for that much room inside them instead. Height doesn't count.
        /// </summary>
        public bool Contains(Vector3 point, float slack)
        {
            Vector3 local = point - transform.position;
            return Mathf.Abs(local.x) <= size.x * 0.5f + slack && Mathf.Abs(local.z) <= size.y * 0.5f + slack;
        }

        /// <summary>
        /// True if no enemy can bite someone with their feet at <paramref name="point"/>: nowhere an enemy can stand
        /// within reach across, or all of it more than the perch height below. Without the NavMesh to go by (Enemy
        /// Reach off, or no NavMesh in the scene), true if it's more than the perch height above the floor.
        /// </summary>
        public bool OutOfReach(Vector3 point)
        {
            if (perchHeight <= 0f) return false;
            if (enemyReach && EnsureReachMap())
            {
                int i = Mathf.FloorToInt((point.x - reachX0) / ReachCell);
                int k = Mathf.FloorToInt((point.z - reachZ0) / ReachCell);
                if (i < 0 || k < 0 || i >= reachCols || k >= reachRows) return true;
                return point.y - reachTop[k * reachCols + i] > perchHeight;   // nothing near: minus infinity, always out
            }
            return point.y - transform.position.y > perchHeight;
        }

        /// <summary>
        /// Reads the NavMesh into the reach map. The NavMesh is drawn into squares (two layers each, for ground with
        /// something walkable on top of it); squares next to each other at nearly the same height are one piece of
        /// ground; the biggest piece is where the enemies walk; and its height is spread out to every square within
        /// reach across. False if there's no NavMesh to read.
        /// </summary>
        bool EnsureReachMap()
        {
            if (reachTried) return reachReady;
            reachTried = true;
            NavMeshTriangulation nav = NavMesh.CalculateTriangulation();
            Vector3[] v = nav.vertices;
            int[] t = nav.indices;
            if (v == null || t == null || t.Length < 3)
            {
                Debug.LogWarning("PlayArea on " + name + " found no NavMesh, so reach is judged by height alone.", this);
                return false;
            }

            float halfX = size.x * 0.5f + margin + 1f, halfZ = size.y * 0.5f + margin + 1f;
            Vector3 middle = transform.position;
            reachX0 = middle.x - halfX;
            reachZ0 = middle.z - halfZ;
            reachCols = Mathf.CeilToInt(2f * halfX / ReachCell);
            reachRows = Mathf.CeilToInt(2f * halfZ / ReachCell);
            int cells = reachCols * reachRows;

            // 1. Draw every NavMesh triangle into the squares whose middles it covers, and the squares its corners are in.
            var layers = new float[cells * 2];
            for (int n = 0; n < layers.Length; n++) layers[n] = float.NaN;
            for (int n = 0; n + 2 < t.Length; n += 3)
            {
                Vector3 a = v[t[n]], b = v[t[n + 1]], c = v[t[n + 2]];
                Stamp(layers, a.x, a.z, a.y);
                Stamp(layers, b.x, b.z, b.y);
                Stamp(layers, c.x, c.z, c.y);
                float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(area) < 1e-6f) continue;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - reachX0) / ReachCell));
                int i1 = Mathf.Min(reachCols - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - reachX0) / ReachCell));
                int k0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - reachZ0) / ReachCell));
                int k1 = Mathf.Min(reachRows - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - reachZ0) / ReachCell));
                for (int k = k0; k <= k1; k++)
                {
                    float z = reachZ0 + (k + 0.5f) * ReachCell;
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = reachX0 + (i + 0.5f) * ReachCell;
                        float wa = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / area;
                        float wb = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / area;
                        float wc = 1f - wa - wb;
                        if (wa < -1e-4f || wb < -1e-4f || wc < -1e-4f) continue;
                        Stamp(layers, x, z, wa * a.y + wb * b.y + wc * c.y);
                    }
                }
            }

            // 2. Join neighbouring squares (all eight ways round) at nearly the same height into pieces.
            var parent = new int[cells * 2];
            for (int n = 0; n < parent.Length; n++) parent[n] = n;
            for (int k = 0; k < reachRows; k++)
            for (int i = 0; i < reachCols; i++)
            for (int l = 0; l < 2; l++)
            {
                int here = (k * reachCols + i) * 2 + l;
                if (float.IsNaN(layers[here])) continue;
                JoinTo(layers, parent, here, i + 1, k);
                JoinTo(layers, parent, here, i, k + 1);
                JoinTo(layers, parent, here, i + 1, k + 1);
                JoinTo(layers, parent, here, i - 1, k + 1);
            }

            // 3. The biggest piece is the ground the enemies walk on.
            var count = new int[cells * 2];
            int main = -1, best = 0;
            for (int n = 0; n < layers.Length; n++)
            {
                if (float.IsNaN(layers[n])) continue;
                int root = Find(parent, n);
                if (++count[root] > best) { best = count[root]; main = root; }
            }
            if (main < 0) return false;
            var top = new float[cells];
            for (int n = 0; n < cells; n++)
            {
                top[n] = float.NegativeInfinity;
                for (int l = 0; l < 2; l++)
                {
                    float h = layers[n * 2 + l];
                    if (!float.IsNaN(h) && Find(parent, n * 2 + l) == main && h > top[n]) top[n] = h;
                }
            }

            // 4. Spread it: each square takes the highest enemy ground within reach across, and half a square more,
            // so where a square's edge falls never puts ground an enemy can reach out of it.
            float across = reachAcross + ReachCell * 0.5f;
            int r = Mathf.CeilToInt(across / ReachCell);
            float reach2 = across * across;
            int span = 2 * r + 1, shapes = 0;
            var offI = new int[span * span];
            var offK = new int[span * span];
            for (int dk = -r; dk <= r; dk++)
            for (int di = -r; di <= r; di++)
            {
                if ((di * di + dk * dk) * ReachCell * ReachCell > reach2) continue;
                offI[shapes] = di;
                offK[shapes++] = dk;
            }
            reachTop = new float[cells];
            for (int n = 0; n < cells; n++) reachTop[n] = float.NegativeInfinity;
            for (int k = 0; k < reachRows; k++)
            for (int i = 0; i < reachCols; i++)
            {
                float h = top[k * reachCols + i];
                if (float.IsNegativeInfinity(h)) continue;
                for (int o = 0; o < shapes; o++)
                {
                    int ii = i + offI[o], kk = k + offK[o];
                    if (ii < 0 || kk < 0 || ii >= reachCols || kk >= reachRows) continue;
                    int m = kk * reachCols + ii;
                    if (h > reachTop[m]) reachTop[m] = h;
                }
            }
            reachReady = true;
            return true;
        }

        /// <summary>Records NavMesh at height <paramref name="h"/> in the square holding (x, z): the same layer if it's close to one already there.</summary>
        void Stamp(float[] layers, float x, float z, float h)
        {
            int i = Mathf.FloorToInt((x - reachX0) / ReachCell), k = Mathf.FloorToInt((z - reachZ0) / ReachCell);
            if (i < 0 || k < 0 || i >= reachCols || k >= reachRows) return;
            int n = (k * reachCols + i) * 2;
            for (int l = 0; l < 2; l++)
            {
                float there = layers[n + l];
                if (float.IsNaN(there)) { layers[n + l] = h; break; }
                if (Mathf.Abs(there - h) < JoinStep) { layers[n + l] = Mathf.Max(there, h); break; }
            }
            if (!float.IsNaN(layers[n + 1]) && layers[n + 1] < layers[n])
            {
                float low = layers[n + 1];
                layers[n + 1] = layers[n];
                layers[n] = low;
            }
        }

        void JoinTo(float[] layers, int[] parent, int here, int i, int k)
        {
            if (i < 0 || k < 0 || i >= reachCols || k >= reachRows) return;
            int n = (k * reachCols + i) * 2;
            for (int l = 0; l < 2; l++)
            {
                float h = layers[n + l];
                if (float.IsNaN(h) || Mathf.Abs(h - layers[here]) > JoinStep) continue;
                int a = Find(parent, here), b = Find(parent, n + l);
                if (a != b) parent[a] = b;
            }
        }

        static int Find(int[] parent, int n)
        {
            while (parent[n] != n)
            {
                parent[n] = parent[parent[n]];
                n = parent[n];
            }
            return n;
        }

        /// <summary>Four tall boxes just outside the playable space, overlapping at the corners so there's no gap.</summary>
        void BuildWalls()
        {
            var holder = new GameObject("Invisible Walls");
            holder.layer = IgnoreRaycastLayer;
            holder.transform.SetParent(transform, false);
            float halfX = size.x * 0.5f, halfZ = size.y * 0.5f, t = wallThickness, h = wallHeight;
            Wall(holder.transform, "North", new Vector3(0f, h * 0.5f, halfZ + t * 0.5f), new Vector3(size.x + 2f * t, h, t));
            Wall(holder.transform, "South", new Vector3(0f, h * 0.5f, -halfZ - t * 0.5f), new Vector3(size.x + 2f * t, h, t));
            Wall(holder.transform, "East", new Vector3(halfX + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, size.y + 2f * t));
            Wall(holder.transform, "West", new Vector3(-halfX - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, size.y + 2f * t));
        }

        static void Wall(Transform parent, string name, Vector3 center, Vector3 extent)
        {
            var wall = new GameObject(name);
            wall.layer = IgnoreRaycastLayer;
            wall.transform.SetParent(parent, false);
            var box = wall.AddComponent<BoxCollider>();
            box.center = center;
            box.size = extent;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.19f, 0.78f, 1f, 0.6f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * wallHeight * 0.5f, new Vector3(size.x, wallHeight, size.y));
        }

        /// <summary>
        /// Selected and playing: the reach map, as squares at floor level. Red where someone standing on the floor
        /// would be out of reach (no enemy ground within reach across), so rocks and pockets the enemies can't get
        /// round show up.
        /// </summary>
        void OnDrawGizmosSelected()
        {
            if (!reachReady) return;
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
            var square = new Vector3(ReachCell * 0.9f, 0.02f, ReachCell * 0.9f);
            float y = transform.position.y + 0.05f;
            for (int k = 0; k < reachRows; k++)
            for (int i = 0; i < reachCols; i++)
            {
                if (!float.IsNegativeInfinity(reachTop[k * reachCols + i])) continue;
                var center = new Vector3(reachX0 + (i + 0.5f) * ReachCell, y, reachZ0 + (k + 0.5f) * ReachCell);
                if (Contains(center, -0.5f)) Gizmos.DrawCube(center, square);
            }
        }
    }
}
