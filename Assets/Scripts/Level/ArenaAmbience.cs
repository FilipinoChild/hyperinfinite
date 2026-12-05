using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// Life in the air of a level: specks of silk and spore drifting slowly past the player, in the level's
    /// own colors. They're
    /// PixelFx squares in the game's palette, so they match every other effect, and they shrink away in
    /// steps as they age. Only a couple of dozen exist at a time, always near the camera, so the cost
    /// is next to nothing however big the level is.
    ///
    /// Put it on any object in the scene. It needs nothing else.
    /// </summary>
    public class ArenaAmbience : MonoBehaviour
    {
        [Tooltip("How many specks appear each second. Each lives a few seconds, so about four times this many are in the air.")]
        [SerializeField, Range(0f, 30f)] float specksPerSecond = 6f;
        [Tooltip("Specks appear within this distance of the camera, in meters.")]
        [SerializeField, Min(2f)] float range = 16f;
        [Tooltip("The highest a speck appears above the camera's feet, in meters.")]
        [SerializeField, Min(0.5f)] float ceiling = 5f;
        [Tooltip("Which way the air is moving, in meters per second.")]
        [SerializeField] Vector3 drift = new Vector3(0.4f, 0.22f, 0.12f);
        [Tooltip("What most of the specks look like: pale silk in the arena.")]
        [SerializeField] Color speck = new Color(0.667f, 0.647f, 0.643f);
        [Tooltip("The odd one out, one speck in four: pink spores from the eggs in the arena.")]
        [SerializeField] Color oddSpeck = new Color(0.788f, 0.388f, 0.478f);
        [Tooltip("The biggest a speck gets, in meters. Glowing spores want to be a little bigger than dust.")]
        [SerializeField, Range(0.03f, 0.2f)] float speckSize = 0.06f;

        Transform view;
        float owed;

        void Update()
        {
            if (!view)
            {
                Camera main = Camera.main;
                if (!main) return;
                view = main.transform;
            }
            owed += specksPerSecond * Time.deltaTime;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 spot = Random.insideUnitCircle * range;
                Vector3 eye = view.position;
                var position = new Vector3(eye.x + spot.x, eye.y - 1.4f + Random.value * ceiling, eye.z + spot.y);
                Vector3 velocity = drift + Random.insideUnitSphere * 0.2f;
                // Mostly one kind, with the odd other: pale silk and pink egg spores in the arena.
                Color color = Random.value < 0.75f ? speck : oddSpeck;
                PixelFx.Mote(position, velocity, color, Random.Range(speckSize * 0.58f, speckSize), Random.Range(3f, 5f));
            }
        }
    }
}
