using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// One of the egg sacs the Core Warden carries around her. While any sac is whole, she's shielded: her own
    /// body shrugs off every hit. Each sac has a little health of its own; burst them all and her shield drops.
    /// A burst sac lets out a Scuttler.
    ///
    /// The Core Warden grows these herself (CoreWardenAI.GrowSacs); nothing needs to be set up by hand.
    /// </summary>
    public class BroodSac : MonoBehaviour, IDamageable
    {
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        // A bright turquoise glow, so the sacs stand out against her purple body and the hive
        static readonly Color Calm = new Color(0.05f, 0.35f, 0.32f), Bright = new Color(0.5f, 2.6f, 2.3f);
        static readonly Color Shell = new Color(0.35f, 1f, 0.9f);
        public static readonly Color Turquoise = new Color(0.25f, 0.95f, 0.85f);

        CoreWardenAI queen;
        Renderer shell;
        MaterialPropertyBlock block;
        Vector3 fullScale;
        float health, grown, grow, flashUntil, phase;
        int shownStep = -1;

        /// <summary>True once it has finished growing and until it bursts.</summary>
        public bool Whole => grown >= 1f && health > 0f;

        public void Begin(CoreWardenAI owner, float maxHealth, float growTime, float size)
        {
            queen = owner;
            health = maxHealth;
            grow = Mathf.Max(0.01f, growTime);
            fullScale = Vector3.one * size;
            shell = GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
            phase = Random.value * 6f;
            transform.localScale = Vector3.zero;
            // A small turquoise light, so each sac lights up her body around it
            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(transform, false);
            glow.transform.localPosition = Vector3.up * 0.5f;
            glow.type = LightType.Point;
            glow.color = Turquoise;
            glow.range = 3.5f;
            glow.intensity = 3f;
            glow.shadows = LightShadows.None;
        }

        void Update()
        {
            if (grown < 1f)
            {
                grown = Mathf.Min(1f, grown + Time.deltaTime / grow);
                // Swells up in a few steps, like frames of animation
                float stepped = Mathf.Ceil(grown * 5f) / 5f;
                transform.localScale = fullScale * stepped;
                if (grown >= 1f) PixelFx.Burst(transform.position, Turquoise, Palette.White, 6, 2f, 0.25f, 0.1f);
            }
            else
            {
                // A slow throb, quicker as it's hurt
                float throb = 1f + 0.06f * Mathf.Sin((Time.time + phase) * 5f);
                transform.localScale = fullScale * (Mathf.Round(throb * 20f) / 20f);
            }

            // Glows hot pink for a moment when hit
            int step = Time.time < flashUntil ? 2 : grown >= 1f ? 1 : 0;
            if (step != shownStep && shell)
            {
                shownStep = step;
                block.SetColor(EmissionColor, step == 2 ? Bright * 1.6f : step == 1 ? Bright * 0.6f : Calm);
                block.SetColor(BaseColor, step == 2 ? Color.white : Shell);
                shell.SetPropertyBlock(block);
            }
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (!Whole || damage.Amount <= 0f) return;
            health -= damage.Amount;
            flashUntil = Time.time + 0.08f;
            PixelFx.Sparks(transform.position, -damage.Direction, Turquoise, 6, 4f, 0.25f);
            if (health > 0f)
            {
                Sfx.At(Sound.GlobSplat, transform.position, 0.8f, 1.3f);
                return;
            }
            // Burst
            Vector3 at = transform.position;
            PixelFx.Flash(at, Palette.White, 1.1f, 0.07f);
            PixelFx.Burst(at, Turquoise, new Color(0.05f, 0.4f, 0.38f), 22, 7f, 0.45f, 0.16f);
            PixelFx.Ring(at, 1.4f, Turquoise, 16, 0.25f, 0.16f);
            Sfx.At(Sound.EggErupt, at, 0.9f, 1.3f);
            if (queen) queen.SacBurst(this);
            Destroy(gameObject);
        }
    }
}
