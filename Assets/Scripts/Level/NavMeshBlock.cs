using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// Keeps enemies out of a solid hazard that isn't part of the level's NavMesh, such as an egg cluster or a spore
    /// vent. Those are dropped into a scene on their own, not under the object the NavMesh is built from, so until now
    /// enemies walked straight through them, and a pack could come up inside one, half hidden in the eggs where shots
    /// hit the eggs instead.
    ///
    /// This cuts a hole the size of the hazard's collider out of the NavMesh (a carving NavMeshObstacle on a child of
    /// its own, so a mound that swells and shrinks doesn't keep re-cutting it), so enemies walk round it and nothing
    /// is placed inside it. The hole follows the collider: while the collider is switched off, as an egg cluster's is
    /// once it has erupted, the ground is open again. Hazards add it themselves with <see cref="Add"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class NavMeshBlock : MonoBehaviour
    {
        Collider solid;
        NavMeshObstacle obstacle;

        /// <summary>
        /// Makes <paramref name="solid"/> a hole in the NavMesh, sized as it is now. A trigger, or a missing collider,
        /// is left alone.
        /// </summary>
        public static void Add(Collider solid)
        {
            if (!solid || solid.isTrigger) return;
            Transform owner = solid.transform.parent ? solid.transform.parent : solid.transform;
            var go = new GameObject("NavMesh Block");
            go.transform.SetParent(owner, false);
            var block = go.AddComponent<NavMeshBlock>();
            block.Fit(solid);
        }

        void Fit(Collider collider)
        {
            solid = collider;
            Transform t = collider.transform;
            Vector3 s = t.lossyScale;
            float across = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)), up = Mathf.Abs(s.y);
            Vector3 center;
            obstacle = gameObject.AddComponent<NavMeshObstacle>();
            switch (collider)
            {
                case CapsuleCollider capsule when capsule.direction == 1:   // standing up
                    center = t.TransformPoint(capsule.center);
                    obstacle.shape = NavMeshObstacleShape.Capsule;
                    obstacle.radius = capsule.radius * across;
                    obstacle.height = Mathf.Max(capsule.height * up, obstacle.radius * 2f);
                    break;
                case SphereCollider sphere:
                    center = t.TransformPoint(sphere.center);
                    obstacle.shape = NavMeshObstacleShape.Capsule;
                    obstacle.radius = sphere.radius * Mathf.Max(across, up);
                    obstacle.height = obstacle.radius * 2f;
                    break;
                default:   // anything else: a box round it
                    Bounds b = collider.bounds;
                    center = b.center;
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.size = b.size;
                    break;
            }
            // Upright, at the collider's middle, in meters whatever the hazard's scale
            transform.position = center;
            transform.rotation = Quaternion.identity;
            Vector3 parent = transform.parent ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(1f / NonZero(parent.x), 1f / NonZero(parent.y), 1f / NonZero(parent.z));
            obstacle.center = Vector3.zero;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;   // it never moves, so it cuts the hole once
            obstacle.enabled = Solid;
        }

        static float NonZero(float v) => Mathf.Abs(v) < 0.0001f ? 1f : v;

        bool Solid => solid && solid.enabled && solid.gameObject.activeInHierarchy;

        void LateUpdate()
        {
            bool on = Solid;
            if (obstacle.enabled != on) obstacle.enabled = on;
        }
    }
}
