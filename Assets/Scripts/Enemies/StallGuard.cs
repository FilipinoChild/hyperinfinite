using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// Makes sure no enemy the waves bring can hold the game up. A wave only ends once everything it brought is dead,
    /// so a single enemy that can't move, be seen or be shot would stall the level for good. The wave spawner keeps one
    /// of these and hands it every enemy it sends. It watches each one for signs that it's lost:
    ///  - off the NavMesh, so it can't move at all, for 2 seconds;
    ///  - fallen out of the level, or far outside the play area;
    ///  - on a piece of NavMesh cut off from the spawn points, such as the top of a rock, for 4 seconds (not a
    ///    Tunneler: it digs its own way out);
    ///  - out of sight: nowhere you could shoot it from where you stand, and not getting any closer, for 15 seconds
    ///    (not a Tunneler underground, which is meant to be unseen, and comes up by itself).
    /// A lost enemy comes back up out of the ground at the spawn point nearest you (never right on top of you), in the
    /// usual puff of dust, and carries on. One that keeps getting stuck (off the NavMesh, fallen out or cut off three
    /// times in a minute) dies, so nothing can stall the game for good; one that's only out of sight is just brought
    /// back each time, so hiding never kills anything for you. Each rescue is logged, to show where an enemy got lost.
    ///
    /// It costs little: the quick checks run on every enemy each frame, and the line of sight and the path check on
    /// one enemy a frame, in turn.
    /// </summary>
    public class StallGuard
    {
        const float OffMeshLimit = 2f, CutOffLimit = 4f, HiddenLimit = 15f;
        const float FallBelow = 6f;        // meters under the play area's floor that count as fallen out
        const float FarOutside = 12f;      // meters past the play area's walls that count as gone
        const float Closing = 2f;          // meters closer to you that count as getting somewhere
        const int MaxRescues = 3;
        const float RescueWindow = 60f;

        class Watch
        {
            public GameObject enemy;
            public Transform body;
            public NavMeshAgent agent;
            public Health health;
            public TunnelerAI tunneler;
            public float offMesh, cutOff, hidden, closest, checkedAt, firstRescueAt;
            public int rescues;
        }

        readonly ScuttlerSpawner spawner;
        readonly List<Watch> watches = new List<Watch>(48);
        readonly Stack<Watch> spare = new Stack<Watch>(48);
        readonly NavMeshPath path = new NavMeshPath();
        Health playerLife;
        int next;

        public StallGuard(ScuttlerSpawner spawner)
        {
            this.spawner = spawner;
        }

        /// <summary>Starts watching an enemy that has just come in.</summary>
        public void Add(GameObject enemy)
        {
            if (!enemy) return;
            Watch w = spare.Count > 0 ? spare.Pop() : new Watch();
            w.enemy = enemy;
            w.body = enemy.transform;
            w.agent = enemy.GetComponent<NavMeshAgent>();
            w.health = enemy.GetComponent<Health>();
            w.tunneler = enemy.GetComponent<TunnelerAI>();
            w.offMesh = w.cutOff = w.hidden = 0f;
            w.closest = float.PositiveInfinity;
            w.checkedAt = Time.time;
            w.rescues = 0;
            w.firstRescueAt = -100f;
            watches.Add(w);
        }

        /// <summary>Runs the checks. <paramref name="player"/> is who they should be able to reach.</summary>
        public void Tick(float dt, Transform player)
        {
            for (int i = watches.Count - 1; i >= 0; i--)
            {
                if (watches[i].enemy) continue;
                watches[i].enemy = null;
                spare.Push(watches[i]);
                watches.RemoveAt(i);
            }
            if (watches.Count == 0 || !player || dt <= 0f) return;
            if (!playerLife) playerLife = player.GetComponent<Health>();
            if (playerLife && playerLife.IsDead) return;   // nothing counts while you're down

            PlayArea area = PlayArea.Current;
            float floor = area ? area.transform.position.y : spawner.FloorHeight;
            if (next >= watches.Count) next = 0;
            Watch deep = watches[next++];   // this frame's turn for the slower checks

            for (int i = 0; i < watches.Count; i++)
            {
                Watch w = watches[i];
                if (w.health && w.health.IsDead) continue;
                Vector3 at = w.body.position;
                bool onMesh = !w.agent || (w.agent.enabled && w.agent.isOnNavMesh);
                w.offMesh = onMesh ? 0f : w.offMesh + dt;
                bool gone = at.y < floor - FallBelow || (area && !area.Contains(at, FarOutside));
                if (w == deep) Look(w, player, onMesh);

                string stuck = gone ? "fell out of the level" : w.offMesh > OffMeshLimit ? "was off the NavMesh"
                             : w.cutOff > CutOffLimit ? "was cut off from the arena" : null;
                if (stuck != null) Rescue(w, player, stuck, true);
                else if (w.hidden > HiddenLimit) Rescue(w, player, "was out of sight", false);
            }
        }

        /// <summary>The slower checks: can it get back to the spawn points, and could you shoot it from where you are?</summary>
        void Look(Watch w, Transform player, bool onMesh)
        {
            float now = Time.time, elapsed = Mathf.Min(now - w.checkedAt, 2f);   // not the time you were down for
            w.checkedAt = now;
            Vector3 at = w.body.position;

            // Cut off: only part of a path back to the nearest spawn point. (No path at all means one end isn't on the
            // NavMesh just now, which the off-NavMesh check deals with: no verdict.)
            if (onMesh && !w.tunneler && spawner.NearestAnchor(at, out Vector3 anchor))
            {
                if (NavMesh.CalculatePath(w.agent ? w.agent.nextPosition : at, anchor, NavMesh.AllAreas, path))
                    w.cutOff = path.status == NavMeshPathStatus.PathComplete ? 0f : w.cutOff + elapsed;
            }
            else w.cutOff = 0f;

            // Out of sight: a Tunneler underground is meant to be
            if (w.tunneler && w.tunneler.IsUnderground)
            {
                w.hidden = 0f;
                w.closest = float.PositiveInfinity;
                return;
            }
            Vector3 eye = player.position + Vector3.up * 1.5f;
            Vector3 gap = at - player.position;
            gap.y = 0f;
            float distance = gap.magnitude;
            bool seen = Clear(eye, at + Vector3.up * 0.6f, w.body) || Clear(eye, at + Vector3.up * 1.6f, w.body);
            if (seen || distance < w.closest - Closing)
            {
                w.hidden = 0f;
                w.closest = distance;
            }
            else w.hidden += elapsed;
        }

        /// <summary>True if a shot from <paramref name="from"/> would reach <paramref name="to"/>: nothing solid but the enemy itself, or another, in the way.</summary>
        static bool Clear(Vector3 from, Vector3 to, Transform enemy)
        {
            if (!Physics.Linecast(from, to, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            Transform t = hit.collider.transform;
            return t.IsChildOf(enemy) || hit.collider.GetComponentInParent<IDamageable>() != null;
        }

        /// <summary>Brings a lost enemy back. <paramref name="stuck"/>: it couldn't move or get anywhere, rather than only being out of sight.</summary>
        void Rescue(Watch w, Transform player, string why, bool stuck)
        {
            float now = Time.time;
            if (now - w.firstRescueAt > RescueWindow)
            {
                w.firstRescueAt = now;
                w.rescues = 0;
            }
            if ((stuck && w.rescues >= MaxRescues) || !spawner.ComeBackSpot(player.position, out Vector3 spot))
            {
                // Brought back again and again and still lost, or nowhere to bring it: it dies, so the wave can end
                Debug.LogWarning("StallGuard: " + w.enemy.name + " " + why + " at " + w.body.position + " and couldn't be brought back, so it dies.", w.enemy);
                if (w.health) w.health.Kill();
                else Object.Destroy(w.enemy);
                return;
            }
            Debug.Log("StallGuard: " + w.enemy.name + " " + why + " at " + w.body.position + "; it comes back up at " + spot + ".", w.enemy);
            if (stuck) w.rescues++;
            if (w.agent && w.agent.enabled) w.agent.Warp(spot);
            else w.body.position = spot;
            w.offMesh = w.cutOff = w.hidden = 0f;
            w.closest = float.PositiveInfinity;
            spawner.ArriveAt(spot);
        }
    }
}
