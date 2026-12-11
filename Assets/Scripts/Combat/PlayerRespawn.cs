using UnityEngine;
using UnityEngine.Events;

namespace HyperInfinite
{
    /// <summary>
    /// Going down and getting back up. When the player's health runs out the controls switch off, and
    /// after a short beat (so a click meant for the fight can't skip the death screen) they can respawn.
    ///
    /// Respawning puts you back on your feet right where you fell, at full health, with a cold gun and a
    /// ready dash. Nothing else resets: the waves, the boss and the eggs carry on. So that getting up in
    /// the middle of a pack isn't a death sentence, the thrusters fire a burst as you rise: it throws
    /// back everything nearby that can be shoved, pops any hatchlings in reach, and leaves you a few
    /// seconds of protection to get clear. The HUD shows the shield while it lasts.
    ///
    /// It also catches falls out of the level, putting you back on the last solid ground you stood on, and
    /// perching: staying where no enemy can reach you (PlayArea says where that is) puts you back too.
    ///
    /// Put it on the Player, next to Health. PlayerHud draws the death screen and calls Respawn.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public class PlayerRespawn : MonoBehaviour
    {
        [Header("Respawning")]
        [Tooltip("Seconds after going down before you can respawn.")]
        [SerializeField, Min(0f)] float respawnDelay = 1f;
        [Tooltip("Seconds of immunity after respawning, to get clear of whatever took you down.")]
        [SerializeField, Min(0f)] float protection = 3f;

        [Header("Thruster burst")]
        [Tooltip("How far the burst reaches as you get up, in meters.")]
        [SerializeField, Min(0f)] float burstRadius = 7f;
        [Tooltip("How hard it throws enemies back, in meters per second, right beside you. Less further out.")]
        [SerializeField, Min(0f)] float burstPush = 14f;

        [Header("Falling out of the level")]
        [Tooltip("Falling below this height puts you back on the last solid ground you stood on. So does getting outside the scene's PlayArea, if it has one.")]
        [SerializeField] float killHeight = -20f;

        [Header("Events (hook sounds up here)")]
        public UnityEvent onDown = new UnityEvent();
        public UnityEvent onRespawn = new UnityEvent();

        static readonly Collider[] nearby = new Collider[64];

        Health health;
        PlayerMotor motor;
        PlayerControls controls;
        EnergyBlastShotgun shotgun;
        CharacterController body;
        Vector3 safePosition;
        float safeYaw, safeTimer, lastY;
        float standingFor, upFor;   // since you last stood within reach: seconds standing out of it, and over it in all
        float downAt, protectedUntil = -1f;

        /// <summary>True from going down until respawning.</summary>
        public bool IsDown => health.IsDead;
        /// <summary>Seconds since going down; 0 when you're not.</summary>
        public float DownFor => IsDown ? Time.unscaledTime - downAt : 0f;
        /// <summary>Seconds until Respawn will work; 0 when it does, or when you're not down.</summary>
        public float ReadyIn => IsDown ? Mathf.Max(0f, downAt + respawnDelay - Time.unscaledTime) : 0f;
        public bool CanRespawn => IsDown && ReadyIn <= 0f;
        /// <summary>Advice based on the last hit that downed John; frozen before the attacker disappears.</summary>
        public string LastDeathTip { get; private set; } = "Keep moving, use your dash, and watch for attack warnings.";
        /// <summary>1 the moment you respawn, falling to 0 as the protection runs out.</summary>
        public float Protection01 => protection > 0f ? Mathf.Clamp01((protectedUntil - Time.time) / protection) : 0f;

        void Awake()
        {
            health = GetComponent<Health>();
            motor = GetComponent<PlayerMotor>();
            body = GetComponent<CharacterController>();
            controls = GetComponent<PlayerControls>();
            shotgun = GetComponentInChildren<EnergyBlastShotgun>();
            safePosition = transform.position;
            safeYaw = transform.eulerAngles.y;
        }

        void OnEnable()
        {
            health.onDied.AddListener(GoDown);
        }

        void OnDisable()
        {
            health.onDied.RemoveListener(GoDown);
            if (controls) controls.Unblock(this);
        }

        void Update()
        {
            PlayArea area = PlayArea.Current;
            Vector3 feet = transform.position;
            bool inside = !area || area.Contains(feet);
            if (feet.y < killHeight || !inside)
            {
                BackToSolidGround();
                return;
            }
            bool outOfReach = area && area.OutOfReach(feet);
            if (Perched(area, feet, outOfReach))
            {
                // Out of every enemy's reach for too long: back down to where you last stood, in one move.
                PixelFx.Burst(feet + Vector3.up * 0.2f, Palette.Steel, Palette.Dim, 10, 3f, 0.35f, 0.08f);
                BackToSolidGround();
                PixelFx.Ring(safePosition + Vector3.up * 0.05f, 1.2f, Palette.Cyan, 16, 0.3f, 0.14f);
                return;
            }
            // Remember where you last stood, a few times a second; only ever inside the arena, and within reach.
            if (!motor || !motor.IsGrounded || health.IsDead || outOfReach) return;
            safeTimer -= Time.deltaTime;
            if (safeTimer > 0f) return;
            safeTimer = 0.25f;
            safePosition = transform.position;
            safeYaw = transform.eulerAngles.y;
        }

        /// <summary>
        /// Back on your feet where you fell, at full health, with the thruster burst and a spell of
        /// protection. Returns false if you're not down, or went down too recently.
        /// </summary>
        public bool Respawn()
        {
            if (!CanRespawn) return false;
            health.Revive(protection);
            protectedUntil = Time.time + protection;
            if (motor) motor.Teleport(transform.position, transform.eulerAngles.y);   // same spot, but standing still with a ready dash
            if (shotgun) shotgun.CoolCompletely();
            Burst();
            if (controls) controls.Unblock(this);
            onRespawn.Invoke();
            return true;
        }

        void GoDown()
        {
            LastDeathTip = DeathTips.From(health.LastDamage);
            downAt = Time.unscaledTime;
            if (controls) controls.Block(this);   // the dead don't walk or shoot, and the cursor is free for the death screen
            onDown.Invoke();
        }

        /// <summary>The thrusters fire as you rise: two rings across the ground, and everything in reach is thrown back.</summary>
        void Burst()
        {
            Vector3 center = transform.position;
            PixelFx.Ring(center, burstRadius, Palette.Cyan, 36, 0.35f, 0.26f);
            PixelFx.Ring(center, burstRadius * 0.6f, Palette.PaleCyan, 20, 0.3f, 0.18f);
            PixelFx.Burst(center + Vector3.up * 0.9f, Palette.Cyan, Palette.White, 18, 7f, 0.5f, 0.12f);
            if (burstRadius <= 0f) return;

            // Hatchlings are too small to survive it.
            float reach = burstRadius * burstRadius;
            for (int i = TinyScuttler.Active.Count - 1; i >= 0; i--)
            {
                TinyScuttler tiny = TinyScuttler.Active[i];
                if (!tiny || (tiny.transform.position - center).sqrMagnitude > reach) continue;
                tiny.TakeDamage(new DamageInfo
                {
                    Amount = 1f, Kind = DamageKind.Burst, Point = tiny.transform.position, Direction = Vector3.up,
                    Hits = 1, Source = gameObject,
                });
            }

            // Anything else that can be shoved is thrown back, hardest right beside you.
            int count = Physics.OverlapSphereNonAlloc(center, burstRadius, nearby, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider other = nearby[i];
                nearby[i] = null;   // don't hold on to it
                if (other.transform.IsChildOf(transform)) continue;
                var pushable = other.GetComponentInParent<IPushable>();
                if (pushable == null) continue;
                Vector3 away = other.transform.position - center;
                away.y = 0f;
                float distance = away.magnitude;
                away = distance > 0.01f ? away / distance : transform.forward;
                pushable.Push(away * (burstPush * (1f - 0.5f * Mathf.Clamp01(distance / burstRadius))));
            }
        }

        /// <summary>
        /// True once you've been out of every enemy's reach for too long since you last stood within it. Two clocks run
        /// while what's under you is out of reach (where you stand, or where you'd come down if you're in the air):
        /// one for standing there, or not moving up or down at all, which catches being wedged on a spire tip or in a
        /// crack between steep faces, where the controller holds you without calling it ground; and one for all of it,
        /// hops and air dashes included. Neither starts over when you jump: only standing where an enemy can reach
        /// you does. In the air over ground an enemy can reach, they wait.
        /// </summary>
        bool Perched(PlayArea area, Vector3 feet, bool outOfReach)
        {
            float dt = Time.deltaTime;
            bool still = Mathf.Abs(feet.y - lastY) < 0.3f * dt;   // under 0.3 m/s up or down, whatever the frame rate
            lastY = feet.y;
            if (!area || !motor || health.IsDead || (motor.IsGrounded && !outOfReach))
            {
                standingFor = upFor = 0f;
                return false;
            }
            // Standing, or held still (wedged), it's the spot you're on; otherwise where you'd come down.
            bool resting = motor.IsGrounded || still;
            bool over = resting ? outOfReach : LandsOutOfReach(area, feet);
            if (!over) return false;
            upFor += dt;
            if (resting) standingFor += dt;
            if (standingFor < area.PerchGrace && upFor < area.PerchLimit) return false;
            standingFor = upFor = 0f;
            return true;
        }

        static readonly RaycastHit[] below = new RaycastHit[8];

        /// <summary>In the air: true if the ground you'd come down on is out of reach. Nothing under you counts as within it.</summary>
        bool LandsOutOfReach(PlayArea area, Vector3 feet)
        {
            float radius = body ? body.radius * 0.9f : 0.35f;
            Vector3 from = feet + Vector3.up * (radius + 0.1f);
            int count = Physics.SphereCastNonAlloc(from, radius, Vector3.down, below, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Vector3 point = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = below[i];
                below[i] = default;   // don't hold on to it
                if (hit.distance <= 0f || hit.distance >= nearest || hit.collider.transform.IsChildOf(transform)) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return !float.IsPositiveInfinity(nearest) && area.OutOfReach(point);
        }

        void BackToSolidGround()
        {
            standingFor = upFor = 0f;
            if (motor) motor.Teleport(safePosition + Vector3.up * 0.1f, safeYaw);
            else transform.position = safePosition;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.19f, 0.78f, 1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, burstRadius);   // the respawn burst's reach
        }
    }
}
