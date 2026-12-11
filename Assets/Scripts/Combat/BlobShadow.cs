using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// The player's shadow: a round, chunky pixel-art blob on the ground under them, like the shadows in retro
    /// shooters, in place of the capsule-shaped shadow the player's body used to cast.
    ///
    /// Every frame it looks straight down from the player for the ground and lies flat on it there, tilted to match
    /// a slope. The higher the player is above the ground, the smaller and fainter it gets, so while jumping it
    /// shows exactly where you'll land. Its size changes in steps, like frames of animation, to suit the pixel art.
    ///
    /// Put it on the player's Shadow Body: it switches off the capsule there (so the capsule casts no shadow any
    /// more) and draws the blob instead. The blob's picture is made in code, so there's no texture to set up.
    /// </summary>
    public class BlobShadow : MonoBehaviour
    {
        [Tooltip("How wide the shadow is when the player stands on the ground, in meters.")]
        [SerializeField, Min(0.1f)] float size = 1f;
        [Tooltip("How dark it is on the ground: 0 is invisible, 1 is solid black.")]
        [SerializeField, Range(0f, 1f)] float darkness = 0.45f;
        [Tooltip("Above this many meters over the ground, it's at its smallest and faintest.")]
        [SerializeField, Min(0.5f)] float fadeHeight = 8f;

        const int Pixels = 16;   // the blob's picture is this many pixels across

        Transform owner;          // the player
        Transform blob;
        SpriteRenderer drawn;
        float shownScale = -1f, shownAlpha = -1f;

        void Awake()
        {
            owner = transform.parent ? transform.parent : transform;
            // The capsule stays (for anything that uses it), but no longer draws or casts its shadow
            if (TryGetComponent(out MeshRenderer capsule)) capsule.enabled = false;

            var picture = new GameObject("Blob Shadow");
            blob = picture.transform;
            blob.SetParent(owner, false);
            drawn = picture.AddComponent<SpriteRenderer>();
            drawn.sprite = MakeBlob();
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            drawn.receiveShadows = false;
            drawn.color = new Color(0f, 0f, 0f, darkness);
        }

        /// <summary>A soft-edged circle in chunky pixels: solid in the middle, a ring of lighter pixels around the edge.</summary>
        static Sprite MakeBlob()
        {
            var texture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false)
            {
                name = "Blob Shadow",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[Pixels * Pixels];
            float middle = (Pixels - 1) * 0.5f;
            for (int y = 0; y < Pixels; y++)
            {
                for (int x = 0; x < Pixels; x++)
                {
                    float distance = new Vector2(x - middle, y - middle).magnitude / (Pixels * 0.5f);
                    byte alpha = distance < 0.62f ? (byte)255 : distance < 0.82f ? (byte)170 : distance < 0.98f ? (byte)80 : (byte)0;
                    pixels[y * Pixels + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, Pixels, Pixels), new Vector2(0.5f, 0.5f), Pixels);
        }

        void LateUpdate()
        {
            Vector3 from = owner.position + Vector3.up * 0.5f;
            if (!Raycasts.Nearest(from, Vector3.down, fadeHeight + 1f, owner, out RaycastHit ground, false))
            {
                drawn.enabled = false;   // nothing under the player (falling off the world)
                return;
            }
            drawn.enabled = true;

            // Flat on the ground just above it (so it never flickers into the floor), tilted to the slope
            blob.SetPositionAndRotation(ground.point + ground.normal * 0.03f,
                                        Quaternion.LookRotation(-ground.normal) * Quaternion.identity);

            // Smaller and fainter the higher the player is, in steps
            float height = Mathf.Clamp01((ground.distance - 0.5f) / fadeHeight);
            float scale = Mathf.Round(size * Mathf.Lerp(1f, 0.45f, height) * 8f) / 8f;
            float alpha = Mathf.Round(darkness * Mathf.Lerp(1f, 0.25f, height) * 10f) / 10f;
            if (scale != shownScale)
            {
                shownScale = scale;
                blob.localScale = Vector3.one * scale;
            }
            if (alpha != shownAlpha)
            {
                shownAlpha = alpha;
                drawn.color = new Color(0f, 0f, 0f, alpha);
            }
        }
    }
}
