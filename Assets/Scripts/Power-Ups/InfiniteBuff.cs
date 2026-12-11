using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// POWER-UP: INFINITE. Picking up an INFINITE core supercharges the Energy Blast shotgun for 10 seconds:
    ///  - rapid fire: the lever cycles 50% faster;
    ///  - it can't redline: heat still builds, but stops just short of 100, so a heavy bash keeps its full
    ///    explosion and HYPER's lunges work exactly as before.
    /// It ends at once if the player goes down.
    ///
    /// HYPER INFINITE: with HYPER on at the same time, the two combine into a power of their own. On top of everything
    /// both do, the player is INVULNERABLE for as long as both last: nothing hurts them. It starts with a gold and
    /// cyan burst, the HUD shouts HYPER INFINITE! and then keeps INVULNERABLE up, and the screen's edges step between
    /// gold and cyan. When either power runs out it ends, with a second of grace so nothing lands the instant it does.
    ///
    /// It starts with a gold burst and ring at the player's feet. The HUD's INFINITE panel (InfiniteHud) shows the
    /// time left; the gun's bolts, muzzle flash and emitter cells turn gold while it's on (EnergyBlastShotgun and
    /// ShotgunSprite read NoRedline).
    ///
    /// InfiniteCore adds this to the player the first time it's picked up, then calls Give.
    /// </summary>
    public class InfiniteBuff : MonoBehaviour
    {
        /// <summary>True while INFINITE is on. Static, so any script can check it without a reference to the player.</summary>
        public static bool IsActive { get; private set; }
        /// <summary>The player's INFINITE, once it has been picked up at least once. The HUD reads it.</summary>
        public static InfiniteBuff Current { get; private set; }

        // How much faster the shotgun fires while INFINITE is on. 1.5 = 50% faster.
        const float RapidFire = 1.5f;
        // The start and end sounds are HYPER's, a little higher, so the two can be told apart by ear.
        const float Pitch = 1.25f;

        EnergyBlastShotgun shotgun;
        HyperPower hyper;
        Health health;
        float endsAt = -100f, startedAt = -100f, fullTime = 10f;

        /// <summary>Seconds left.</summary>
        public float Remaining => IsActive ? Mathf.Max(0f, endsAt - Time.time) : 0f;
        /// <summary>Share of the time left, for the HUD's bar: full when it starts or is topped up.</summary>
        public float Remaining01 => fullTime > 0f ? Remaining / fullTime : 0f;
        /// <summary>When it last started.</summary>
        public float StartedAt => startedAt;
        /// <summary>When HYPER and INFINITE last came on together, for the HUD's HYPER INFINITE banner.</summary>
        public float ComboAt { get; private set; } = -100f;
        /// <summary>True while HYPER INFINITE is on: both powers at once, and the player can't be hurt.</summary>
        public static bool ComboActive { get; private set; }

        // Seconds of protection left over when HYPER INFINITE ends, so nothing lands the instant it does
        const float ComboGrace = 1f;

        /// <summary>Gives INFINITE to the player, adding this component the first time.</summary>
        public static void Give(GameObject player, float duration)
        {
            InfiniteBuff buff = player.GetComponent<InfiniteBuff>();
            if (!buff) buff = player.AddComponent<InfiniteBuff>();
            buff.Activate(duration);
        }

        void Awake()
        {
            Current = this;
            shotgun = GetComponentInChildren<EnergyBlastShotgun>();
            hyper = GetComponent<HyperPower>();
            health = GetComponent<Health>();
            if (hyper) hyper.onHyperStart.AddListener(OnHyperStart);   // HYPER grabbed while INFINITE is on
            if (health) health.onDied.AddListener(End);                 // ends if the player goes down, like HYPER
        }

        void OnDestroy()
        {
            if (hyper) hyper.onHyperStart.RemoveListener(OnHyperStart);
            if (health) health.onDied.RemoveListener(End);
            if (Current == this) Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsActive = false;
            ComboActive = false;
            Current = null;
        }

        /// <summary>Turns INFINITE on for its full time, or tops it back up if it's already on.</summary>
        void Activate(float duration)
        {
            if (health && health.IsDead) return;
            float now = Time.time;
            bool wasActive = IsActive;
            endsAt = Mathf.Max(endsAt, now + duration);
            fullTime = endsAt - now;   // the bar is full again after a pickup
            IsActive = true;
            if (!wasActive)
            {
                startedAt = now;
                Vector3 feet = transform.position;
                PixelFx.Ring(feet, 3f, Palette.Yellow, 30, 0.35f, 0.22f);
                PixelFx.Ring(feet, 1.8f, Palette.White, 20, 0.25f, 0.18f);
                PixelFx.Burst(feet + Vector3.up, Palette.Yellow, Palette.Amber, 24, 5f, 0.45f, 0.14f);
                Sfx.Play(Sound.HyperStart, 1f, Pitch);
            }
            if (shotgun)
            {
                shotgun.NoRedline = true;                       // heat builds but stops short of redline
                shotgun.FireRateMultiplier = RapidFire;         // fires faster
                if (shotgun.IsRedlined) shotgun.SpendHeat(1f);  // unlock a redlined gun, but keep its heat for a heavy bash
            }
            if (hyper && hyper.IsActive) ComboAt = now;
        }

        /// <summary>HYPER was just picked up. With INFINITE already on, that's HYPER INFINITE.</summary>
        void OnHyperStart()
        {
            if (IsActive) ComboAt = Time.time;
        }

        void Update()
        {
            if (IsActive && Time.time >= endsAt) End();

            // HYPER INFINITE: both on at once makes the player untouchable
            bool combo = IsActive && hyper && hyper.IsActive && !(health && health.IsDead);
            if (combo && !ComboActive) StartCombo();
            else if (!combo && ComboActive) EndCombo();
            if (combo && health) health.Protect(0.2f);   // renewed every frame, so it never runs out while both last
        }

        void StartCombo()
        {
            ComboActive = true;
            Vector3 feet = transform.position;
            PixelFx.Ring(feet, 4f, Palette.Yellow, 36, 0.4f, 0.26f);
            PixelFx.Ring(feet, 2.6f, Palette.Cyan, 28, 0.35f, 0.22f);
            PixelFx.Burst(feet + Vector3.up, Palette.Yellow, Palette.Cyan, 36, 7f, 0.5f, 0.16f);
            ScreenShake.Add(0.3f);
            Sfx.Play(Sound.HyperExtend, 1f, 1.1f);
        }

        void EndCombo()
        {
            ComboActive = false;
            if (health && !health.IsDead) health.Protect(ComboGrace);
        }

        /// <summary>Turns INFINITE off at once.</summary>
        void End()
        {
            if (!IsActive) return;
            IsActive = false;
            endsAt = Time.time;
            if (ComboActive) EndCombo();
            if (shotgun)
            {
                shotgun.NoRedline = false;
                shotgun.FireRateMultiplier = 1f;
            }
            Sfx.Play(Sound.HyperEnd, 1f, Pitch);
        }

        // If the player is removed or the level changes mid-power-up, switch it off cleanly
        void OnDisable()
        {
            if (IsActive) End();
        }
    }
}
