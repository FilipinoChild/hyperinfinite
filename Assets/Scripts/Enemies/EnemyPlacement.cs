using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// Where an enemy may come into the fight. Every way enemies arrive uses these rules: the wave spawner, the
    /// bosses calling their brood, and the stall guard bringing back one that's lost. A spot counts only if:
    ///  - it's on the NavMesh, so the enemy can move from the moment it appears;
    ///  - it's inside the play area, clear of its walls;
    ///  - something can walk to it in a straight line from where the enemy is coming from, across no wall, rock
    ///    or drop, and at about the same height. So it's on the same ground as the fight: never inside a rock, on
    ///    top of one it couldn't climb down from, or behind a wall where it can't be seen or shot.
    /// </summary>
    public static class EnemyPlacement
    {
        const float WallInset = 1f;      // enemies come in at least this far inside the play area's walls
        const float MaxStep = 1.5f;      // and no higher or lower than where they're coming from by more than this
        const float SnapDistance = 1f;   // how far a wanted spot may move to reach the NavMesh

        /// <summary>
        /// The NavMesh under or near <paramref name="near"/> (within <paramref name="search"/> meters), inside the play
        /// area. For spawn points, and for finding the ground a boss stands on.
        /// </summary>
        public static bool Ground(Vector3 near, out Vector3 spot, float search = 3f)
        {
            spot = near;
            if (!NavMesh.SamplePosition(near, out NavMeshHit hit, search, NavMesh.AllAreas)) return false;
            PlayArea area = PlayArea.Current;
            if (area && !area.Contains(hit.position, -WallInset)) return false;
            spot = hit.position;
            return true;
        }

        /// <summary>
        /// True if something can stand near <paramref name="wanted"/>, and where: on the NavMesh, inside the play area,
        /// about as high as <paramref name="from"/>, and with a straight walk to it from there that crosses no wall,
        /// rock or drop. <paramref name="from"/> must be on the NavMesh (from <see cref="Ground"/>).
        /// </summary>
        public static bool Walkable(Vector3 from, Vector3 wanted, out Vector3 spot)
        {
            spot = from;
            if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, SnapDistance, NavMesh.AllAreas)) return false;
            if (Mathf.Abs(hit.position.y - from.y) > MaxStep) return false;
            PlayArea area = PlayArea.Current;
            if (area && !area.Contains(hit.position, -WallInset)) return false;
            if (NavMesh.Raycast(from, hit.position, out _, NavMesh.AllAreas)) return false;
            spot = hit.position;
            return true;
        }

        /// <summary>
        /// A spot about <paramref name="radius"/> meters from <paramref name="from"/> in the direction
        /// <paramref name="degrees"/>, by <see cref="Walkable"/>'s rules. If that's blocked it tries turning a little
        /// either way, then closer in. False if nowhere near it will do.
        /// </summary>
        public static bool Around(Vector3 from, float radius, float degrees, out Vector3 spot)
        {
            for (int ring = 0; ring < 3; ring++)
            {
                float r = radius * (1f - 0.3f * ring);
                for (int turn = 0; turn < 5; turn++)
                {
                    float step = (turn + 1) / 2 * (turn % 2 == 0 ? 1f : -1f) * 25f;   // 0, -25, +25, -50, +50
                    float a = (degrees + step) * Mathf.Deg2Rad;
                    Vector3 wanted = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (Walkable(from, wanted, out spot)) return true;
                }
            }
            spot = from;
            return false;
        }
    }
}
