using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace HyperInfinite
{
    /// What happens when an enemy's Health runs out. It bursts into bits of its own sprite, in its own
    /// colors: chunks thrown out, heavier gobs thrown up that fall back, and a splash across the ground
    /// under it. The tougher it was, the more there is, and the big ones shake the view.
    ///
    /// A Boss doesn't just pop. It stops, reels and breaks up over a couple of seconds, bursts going off
    /// all over it while it flashes, and then goes in one big blast with a shockwave. Its Health is
    /// already at zero through all of that, so the music and the level know at once that it's beaten.
    ///
    /// Every enemy alive is on a short list here, so the level can clear the field when a boss falls
    /// (ClearField) without searching the scene.
    // Unity adds a Health component automatically if one is missing
    [RequireComponent(typeof(Health))]
    public class EnemyDeath : MonoBehaviour
    {
        const float BossDeathTime = 1.9f;       // seconds a boss takes to break up
        const float BossBurstEvery = 0.13f;     // seconds between the bursts along the way

        // The game's enemy colors that aren't in the Palette
        static readonly Color AcidGreen = new Color(0.36f, 0.90f, 0.10f), DarkAcid = new Color(0.16f, 0.45f, 0.05f);
        static readonly Color ShellOrange = new Color(1f, 0.42f, 0.10f), ShellGrey = new Color(0.62f, 0.58f, 0.56f);
        static readonly Color TunnelerViolet = new Color(0.69f, 0.19f, 1f), TunnelerDark = new Color(0.36f, 0.06f, 0.66f);

        static readonly List<EnemyDeath> alive = new List<EnemyDeath>(64);

        Health health;   // the Health on this same enemy
        bool dying;

        void Awake()
        {
            // Find the Health component on this object
            health = GetComponent<Health>();
        }

        void OnEnable()
        {
            // Start listening: when Health announces death, run Die
            health.onDied.AddListener(Die);
            alive.Add(this);
        }

        void OnDisable()
        {
            // Stop listening when this object is turned off or destroyed
            health.onDied.RemoveListener(Die);
            alive.Remove(this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            alive.Clear();   // with domain reload off, nothing from the last Play carries over
        }

        /// <summary>
        /// Kills every enemy still alive, bosses left out: the swarm falls apart when its boss does. They go a few
        /// at a time over <paramref name="seconds"/>, nearest to <paramref name="from"/> first, so it sweeps outward.
        /// </summary>
        public static void ClearField(MonoBehaviour runner, Vector3 from, float seconds = 0.8f)
        {
            if (runner && runner.isActiveAndEnabled) runner.StartCoroutine(Sweep(from, seconds));
        }

        static IEnumerator Sweep(Vector3 from, float seconds)
        {
            var doomed = new List<EnemyDeath>(alive.Count);
            for (int i = 0; i < alive.Count; i++)
                if (alive[i] && !alive[i].dying && !alive[i].GetComponent<Boss>()) doomed.Add(alive[i]);
            doomed.Sort((a, b) => (a.transform.position - from).sqrMagnitude.CompareTo((b.transform.position - from).sqrMagnitude));
            float gap = doomed.Count > 0 ? seconds / doomed.Count : 0f;
            for (int i = 0; i < doomed.Count; i++)
            {
                EnemyDeath enemy = doomed[i];
                if (enemy && !enemy.health.IsDead)
                    enemy.health.TakeDamage(new DamageInfo { Amount = enemy.health.Max * 100f, Kind = DamageKind.Generic, Point = enemy.transform.position });
                if (gap > 0f) yield return new WaitForSeconds(gap);
            }
        }

        void Die()
        {
            if (dying) return;
            dying = true;
            if (GetComponent<Boss>())
            {
                StartCoroutine(BossDeath());
                return;
            }

            Colors(out Color color, out Color accent);
            Vector3 middle = Middle();
            Vector3 ground = transform.position;

            // Burst into bits of its sprite: more of them, thrown further, the tougher the enemy was
            int pieces = Mathf.Clamp(Mathf.RoundToInt(health.Max / 5f), 10, 60);
            float big = Mathf.InverseLerp(40f, 300f, health.Max);   // 0 for the small ones, 1 for the biggest
            PixelFx.Burst(middle, color, accent, pieces, 4f + pieces * 0.08f, 0.55f, 0.16f);
            PixelFx.Geyser(ground, color, accent, 4 + pieces / 5, 5f + 3f * big, 0.7f, 0.2f + 0.14f * big, 0.6f);   // heavier gobs, up and back down
            PixelFx.Ring(ground, 1.1f + 1.6f * big, accent, 10 + pieces / 4, 0.28f, 0.16f + 0.08f * big);           // the splash under it
            PixelFx.Flash(middle, Palette.White, 0.9f + 0.6f * big);
            if (big > 0.3f) ScreenShake.AddAt(middle, 0.25f * big, 14f);

            // A squelching crunch, deeper the tougher it was
            if (GetComponent<SpitterGlob>()) Sfx.At(Sound.GlobPop, transform.position);   // an acid glob shot out of the air
            else Sfx.At(Sound.ScuttlerDeath, middle, 1f, Mathf.Clamp(100f / health.Max, 0.7f, 1.3f));
            // Remove this enemy from the scene
            Destroy(gameObject);
        }

        Vector3 Middle()
        {
            Collider body = GetComponentInChildren<Collider>();
            return body && body.enabled ? body.bounds.center : transform.position + Vector3.up * 0.8f;
        }

        /// <summary>The two colors its bits come in: taken from what kind of enemy it is.</summary>
        void Colors(out Color color, out Color accent)
        {
            if (GetComponent<SpitterAI>() || GetComponent<SpitterGlob>()) { color = AcidGreen; accent = DarkAcid; }
            else if (GetComponent<BigbackAI>()) { color = ShellOrange; accent = ShellGrey; }
            else if (GetComponent<TunnelerAI>()) { color = TunnelerViolet; accent = TunnelerDark; }
            else { color = Palette.Red; accent = Palette.Navy; }
        }

        /// <summary>A boss stops, reels and breaks up, then goes in one blast.</summary>
        IEnumerator BossDeath()
        {
            // It does nothing more: no walking, no attacks, nothing left to hit
            foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
                if (behaviour != this && !(behaviour is Health) && !(behaviour is Boss)) behaviour.enabled = false;
            if (TryGetComponent(out NavMeshAgent agent) && agent.isOnNavMesh) agent.isStopped = true;
            Vector3 middle = Middle();
            float size = 2f;
            foreach (Collider part in GetComponentsInChildren<Collider>())
            {
                size = Mathf.Max(size, part.bounds.extents.magnitude);
                part.enabled = false;
            }
            foreach (Transform child in transform)   // warning rings and the like
                if (!child.GetComponentInChildren<FaceCamera>()) child.gameObject.SetActive(false);
            var sprite = GetComponentInChildren<FaceCamera>();
            bool warden = GetComponent<CoreWardenAI>();   // her death cry has its own collapse, timed to the end

            Sfx.At(warden ? Sound.WardenDeath : Sound.HiveDeath, middle);
            ScreenShake.Add(0.6f);
            PixelFx.Ring(transform.position, size * 2.5f, Palette.White, 36, 0.3f, 0.3f);

            // Bursts go off all over it, quicker and bigger toward the end, while it flashes and sags
            float elapsed = 0f, nextBurst = 0f;
            int beat = 0;
            while (elapsed < BossDeathTime)
            {
                float t = elapsed / BossDeathTime;
                if (elapsed >= nextBurst)
                {
                    nextBurst = elapsed + Mathf.Lerp(BossBurstEvery * 1.6f, BossBurstEvery * 0.6f, t);
                    Vector3 at = middle + Vector3.Scale(Random.insideUnitSphere, new Vector3(size * 0.7f, size * 0.5f, size * 0.7f));
                    PixelFx.Burst(at, beat % 2 == 0 ? Palette.Red : Palette.Amber, Palette.Navy, 14, 6f, 0.45f, 0.2f);
                    PixelFx.Flash(at, Palette.White, 0.9f + t);
                    Sfx.At(Sound.ScuttlerDeath, at, 0.8f, Mathf.Lerp(0.7f, 1.1f, t));
                    ScreenShake.Add(0.12f + 0.1f * t);
                    if (sprite) sprite.Flash();
                    beat++;
                }
                if (sprite)
                {
                    sprite.Squash = -0.35f * t + 0.06f * Mathf.Sin(elapsed * 40f);   // sagging, and shuddering as it goes
                    sprite.Tint = Mathf.Repeat(elapsed * 9f, 1f) < 0.5f ? new Color(1f, 0.35f, 0.3f) : Color.white;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            // The end: everything at once
            PixelFx.Burst(middle, Palette.Red, Palette.Navy, 70, 13f, 0.8f, 0.3f);
            PixelFx.Burst(middle, Palette.Amber, Palette.White, 40, 9f, 0.6f, 0.22f);
            PixelFx.Geyser(transform.position, Palette.Red, Palette.DarkRed, 36, 12f, 1f, 0.34f, 0.7f);
            PixelFx.Ring(transform.position, size * 4.5f, Palette.Red, 48, 0.5f, 0.34f);
            PixelFx.Ring(transform.position, size * 3f, Palette.White, 36, 0.35f, 0.26f);
            PixelFx.Flash(middle, Palette.White, size * 2.2f, 0.1f);
            if (!warden) Sfx.At(Sound.HiveSlam, middle);
            ScreenShake.Add(1f);
            Destroy(gameObject);
        }
    }
}
