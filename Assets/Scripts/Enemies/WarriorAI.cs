using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// <summary>
    /// Core Warden boss-exclusive hunter. It signals a leap-slash, then pounces in one locked direction.
    /// Unlike Bigback, its Health takes damage from every angle: no armor gate or weak spot.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public sealed class WarriorAI : MonoBehaviour
    {
        [Header("Hunting")]
        [SerializeField, Min(0.05f)] float repathInterval = 0.22f;
        [SerializeField, Min(0.5f)] float pounceRange = 6f;
        [SerializeField, Min(0.1f)] float minimumPounceRange = 1f;
        [SerializeField, Min(0f)] float turnSpeed = 340f;

        [Header("Leap slash")]
        [SerializeField, Min(0.1f)] float warningSeconds = 0.55f;
        [SerializeField, Min(0.1f)] float pounceSeconds = 0.55f;
        [SerializeField, Min(1f)] float pounceSpeed = 9.2f;
        [SerializeField, Min(0.1f)] float slashRange = 1.1f;
        [SerializeField, Min(0f)] float slashDamage = 11f;
        [SerializeField, Min(0.1f)] float recoverySeconds = 0.8f;
        [SerializeField, Min(0.1f)] float cooldownSeconds = 2.7f;
        [SerializeField, Min(0f)] float jumpHeight = 0.8f;

        [Header("Directional sprite (8 columns / 4 rows)")]
        [SerializeField] Transform body;
        [SerializeField] Renderer visual;

        enum MoveState { Hunt, Warn, Leap, Recover }
        MoveState state;
        NavMeshAgent agent;
        Health health, playerHealth;
        Transform player, cameraTransform;
        Material material;
        Vector3 bodyRest, bodyScale, lastPosition, leapDirection;
        float repath, cooldown, phaseTime, elapsedLeap, stride;
        int shownView = -1, shownFrame = -1;
        bool hitThisLeap;

        static Vector3 Flat(Vector3 value) { value.y = 0f; return value; }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            agent.updateRotation = false;
            if (body) { bodyRest = body.localPosition; bodyScale = body.localScale; }
            lastPosition = transform.position;
            if (visual)
            {
                material = visual.material;
                material.SetTextureScale("_BaseMap", new Vector2(1f / 8f, 1f / 4f));
                material.SetTextureScale("_MainTex", new Vector2(1f / 8f, 1f / 4f));
            }
        }

        void Start()
        {
            PlayerControls controls = FindAnyObjectByType<PlayerControls>();
            if (!controls)
            {
                Debug.LogWarning("WarriorAI cannot find PlayerControls.", this);
                enabled = false;
                return;
            }
            player = controls.transform;
            playerHealth = controls.GetComponentInChildren<Health>();
        }

        void Update()
        {
            if (health.IsDead || !player || !agent.isOnNavMesh || (playerHealth && playerHealth.IsDead))
            {
                if (agent.isOnNavMesh) agent.isStopped = true;
                return;
            }
            float dt = Time.deltaTime;
            cooldown = Mathf.Max(0f, cooldown - dt);
            switch (state)
            {
                case MoveState.Warn:
                    phaseTime -= dt;
                    if (phaseTime <= 0f) BeginLeap();
                    return;
                case MoveState.Leap:
                    StepLeap(dt);
                    return;
                case MoveState.Recover:
                    phaseTime -= dt;
                    if (phaseTime <= 0f)
                    {
                        state = MoveState.Hunt;
                        repath = 0f;
                        agent.isStopped = false;
                    }
                    return;
            }

            Vector3 to = Flat(player.position - transform.position);
            float distance = to.magnitude;
            if (distance > 0.02f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(to.normalized), turnSpeed * dt);

            // Give the player an audible and visible warning before a committed, dodgeable pounce.
            if (cooldown <= 0f && distance >= minimumPounceRange && distance <= pounceRange
                && Mathf.Abs(player.position.y - transform.position.y) < 2f && HasSight())
            {
                state = MoveState.Warn;
                phaseTime = warningSeconds;
                StopPath();
                Sfx.At(Sound.ScuttlerWindup, transform.position);
                PixelFx.Fan(transform.position + Vector3.up * 0.2f, to.normalized,
                    Mathf.Min(distance, 5f), 8f, Palette.Red, 14, warningSeconds, 0.12f);
                return;
            }

            agent.isStopped = false;
            repath -= dt;
            if (repath <= 0f)
            {
                repath = repathInterval;
                if (NavMesh.SamplePosition(player.position, out NavMeshHit target, 2f, agent.areaMask))
                    agent.SetDestination(target.position);
            }
        }

        bool HasSight()
        {
            Vector3 origin = transform.position + Vector3.up * 0.85f;
            Vector3 to = player.position + Vector3.up * 0.85f - origin;
            return to.sqrMagnitude < 0.01f ||
                !Raycasts.Nearest(origin, to.normalized, to.magnitude, transform, out RaycastHit hit) ||
                hit.collider.transform.IsChildOf(player);
        }

        void StopPath()
        {
            if (!agent.isOnNavMesh) return;
            agent.isStopped = true;
            if (agent.hasPath || agent.pathPending) agent.ResetPath();
        }

        void BeginLeap()
        {
            Vector3 aim = Flat(player.position - transform.position);
            if (aim.sqrMagnitude < 0.01f) aim = transform.forward;
            leapDirection = aim.normalized;
            transform.rotation = Quaternion.LookRotation(leapDirection);
            state = MoveState.Leap;
            phaseTime = pounceSeconds;
            elapsedLeap = 0f;
            hitThisLeap = false;
            // Move in a fixed direction. The player can escape by dashing sideways.
            agent.isStopped = false;
            Sfx.At(Sound.ScuttlerBite, transform.position);
        }

        void StepLeap(float dt)
        {
            elapsedLeap += dt;
            phaseTime -= dt;
            if (phaseTime <= 0f) { EndLeap(); return; }
            float step = pounceSpeed * dt;
            Vector3 start = agent.nextPosition;
            Vector3 desired = start + leapDirection * step;

            // A Warrior cannot pounce through walls, cliffs or off the walkable arena.
            if (agent.Raycast(desired, out NavMeshHit wall))
            {
                EndLeap();
                return;
            }
            Vector3 lower = start + Vector3.up * 0.5f;
            Vector3 upper = start + Vector3.up * 1.35f;
            RaycastHit[] hits = Physics.CapsuleCastAll(lower, upper, 0.42f,
                leapDirection, step + 0.05f, ~0, QueryTriggerInteraction.Ignore);
            float travel = step;
            bool blocked = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (!collider || collider.transform.IsChildOf(transform)) continue;
                if (IsPlayer(collider))
                {
                    DamagePlayer();
                    EndLeap();
                    return;
                }
                // Ignore the ground and other enemies. Stop on solid scenery.
                if (hits[i].normal.y > 0.65f || collider.GetComponentInParent<IDamageable>() != null)
                    continue;
                travel = Mathf.Min(travel, Mathf.Max(0f, hits[i].distance - 0.04f));
                blocked = true;
            }
            if (travel > 0f) agent.Move(leapDirection * travel);
            if (!hitThisLeap && Flat(player.position - transform.position).magnitude <= slashRange
                && Mathf.Abs(player.position.y - transform.position.y) <= 1.6f)
                DamagePlayer();
            if (blocked) EndLeap();
        }

        bool IsPlayer(Collider collider)
        {
            return player && (collider.transform.IsChildOf(player) ||
                (playerHealth && collider.GetComponentInParent<Health>() == playerHealth));
        }

        void DamagePlayer()
        {
            if (hitThisLeap || !playerHealth || playerHealth.IsDead) return;
            hitThisLeap = true;
            playerHealth.TakeDamage(new DamageInfo {
                Amount = slashDamage, Kind = DamageKind.Melee,
                Point = player.position + Vector3.up * 0.8f,
                Direction = leapDirection, Distance = Vector3.Distance(transform.position, player.position),
                Hits = 1, Source = gameObject
            });
            PixelFx.Sparks(player.position + Vector3.up * 0.9f, -leapDirection,
                Palette.Red, 8, 4f, 0.2f);
        }

        void EndLeap()
        {
            StopPath();
            state = MoveState.Recover;
            phaseTime = recoverySeconds;
            cooldown = cooldownSeconds;
        }

        void LateUpdate()
        {
            Vector3 moved = Flat(transform.position - lastPosition);
            lastPosition = transform.position;
            stride += moved.magnitude * 3f;
            if (!body || !material) return;
            if (!cameraTransform)
            {
                Camera cam = Camera.main ? Camera.main : FindAnyObjectByType<Camera>();
                if (!cam) return;
                cameraTransform = cam.transform;
            }
            Vector3 towardCamera = Flat(cameraTransform.position - transform.position);
            if (towardCamera.sqrMagnitude < 0.0001f) return;
            int view = (Mathf.RoundToInt(Vector3.SignedAngle(transform.forward, towardCamera, Vector3.up) / 45f) + 8) % 8;
            int frame = state == MoveState.Warn ? 0 :
                state == MoveState.Leap ? 2 :
                moved.sqrMagnitude > 0.000001f ? Mathf.FloorToInt(stride) % 4 : Mathf.FloorToInt(Time.time * 2f) % 2;
            if (view != shownView || frame != shownFrame)
            {
                Vector2 offset = new Vector2(view / 8f, (3 - frame) / 4f);
                material.SetTextureOffset("_BaseMap", offset);
                material.SetTextureOffset("_MainTex", offset);
                shownView = view;
                shownFrame = frame;
            }
            body.rotation = Quaternion.LookRotation(-towardCamera, Vector3.up);
            float jump = state == MoveState.Leap ? Mathf.Sin(Mathf.Clamp01(elapsedLeap / pounceSeconds) * Mathf.PI) * jumpHeight : 0f;
            float crouch = state == MoveState.Warn ? 0.18f : state == MoveState.Recover ? 0.1f : 0f;
            body.localPosition = bodyRest + Vector3.up * (jump - crouch);
            body.localScale = new Vector3(bodyScale.x * (1f + crouch), bodyScale.y * (1f - crouch), bodyScale.z);
            Color tint = state == MoveState.Warn && Mathf.FloorToInt(Time.time * 12f) % 2 == 0
                ? new Color(1f, 0.46f, 0.40f) : Color.white;
            material.SetColor("_BaseColor", tint);
        }

        void OnDestroy() { if (material) Destroy(material); }
    }
}
