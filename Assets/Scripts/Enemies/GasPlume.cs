using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// The cloud a Gasbag leaves behind when it bursts. A thick green plume of chunky gas hangs over the spot for a
    /// few seconds, and a player standing in it takes a little damage every half second, so after you pop one you
    /// want to stay out of its cloud, not charge through it. It thins out in its last moment so you can see it
    /// going, then it's gone.
    ///
    /// Nothing needs to be set up: GasbagAI calls GasPlume.Spawn when it bursts, which makes the cloud as its own
    /// object (so it stays after the Gasbag itself is gone).
    /// </summary>
    public class GasPlume : MonoBehaviour
    {
        const float PuffEvery = 0.3f;    // seconds between the puffs that keep the cloud thick
        const float GrowTime = 0.5f;     // seconds it takes to roll out to its full size
        const float TickEvery = 0.5f;    // seconds between damage ticks

        // The player, found once and shared by every plume
        static Transform player;
        static IDamageable playerHealth;

        float radius, height, lifetime, damagePerTick, age, puffTimer, tickTimer;
        Color gas, darkGas, pale;

        /// <summary>Starts a plume at the given spot on the ground.</summary>
        public static void Spawn(Vector3 ground, float radius, float height, float lifetime, float damagePerTick,
                                 Color gas, Color darkGas, Color pale)
        {
            var plume = new GameObject("Gas Plume").AddComponent<GasPlume>();
            plume.transform.position = ground;
            plume.radius = radius;
            plume.height = height;
            plume.lifetime = lifetime;
            plume.damagePerTick = damagePerTick;
            plume.gas = gas;
            plume.darkGas = darkGas;
            plume.pale = pale;
            plume.tickTimer = TickEvery * 0.5f;   // a moment's grace before the first tick
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= lifetime)
            {
                Destroy(gameObject);
                return;
            }
            float reach = radius * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(age / GrowTime));
            float left = lifetime - age;

            // Keep the cloud thick: big rolling chunks low down, a few pale ones on top, wisps rising off it
            puffTimer -= dt;
            if (puffTimer <= 0f)
            {
                puffTimer = PuffEvery;
                int count = left < 1f ? 6 : 14;   // thinner as it goes
                PixelFx.Cloud(transform.position + Vector3.up * 0.4f, reach, gas, darkGas, count, 1.6f, 0.42f, height / Mathf.Max(reach, 0.01f));
                PixelFx.Cloud(transform.position + Vector3.up * 1.2f, reach * 0.6f, pale, gas, count / 3, 1.2f, 0.3f, 0.6f);
                for (int i = 0; i < 2; i++)
                {
                    Vector2 spot = Random.insideUnitCircle * reach * 0.8f;
                    PixelFx.Mote(transform.position + new Vector3(spot.x, Random.Range(0.5f, height), spot.y),
                                 new Vector3(0f, Random.Range(0.8f, 1.6f), 0f), Random.value < 0.5f ? gas : darkGas, Random.Range(0.1f, 0.18f), 1f);
                }
            }

            // Hurt a player standing in it
            tickTimer -= dt;
            if (tickTimer > 0f) return;
            tickTimer = TickEvery;
            if (!FindPlayer()) return;
            Vector3 offset = player.position - transform.position;
            float up = offset.y;
            offset.y = 0f;
            if (offset.sqrMagnitude > reach * reach || up < -1.5f || up > height) return;
            playerHealth.TakeDamage(new DamageInfo
            {
                Amount = damagePerTick,
                Kind = DamageKind.Hazard,
                Point = player.position,
                Direction = offset.sqrMagnitude > 0.01f ? offset.normalized : Vector3.up,
                Distance = offset.magnitude,
                Hits = 1,
                Source = gameObject,
            });
            Sfx.Play(Sound.AcidSizzle, 0.7f, 1.3f);
        }

        static bool FindPlayer()
        {
            if (player && playerHealth != null && !(playerHealth is Object gone && !gone)) return true;
            var controls = FindAnyObjectByType<PlayerControls>();
            if (!controls) return false;
            player = controls.transform;
            playerHealth = controls.GetComponentInParent<IDamageable>() ?? controls.GetComponentInChildren<IDamageable>();
            return playerHealth != null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            player = null;
            playerHealth = null;
        }
    }
}
