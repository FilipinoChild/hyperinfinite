using UnityEngine;
using UnityEngine.SceneManagement;

namespace HyperInfinite
{
    /// <summary>
    /// The sound of the place you're in, under the music: a bed that loops seamlessly, and every few seconds a sound
    /// from somewhere around you.
    ///  - The Silk Barrens (a level whose LevelFlow plays the arena's music): wind gusting over the rocks and
    ///    whistling through the arches, a low rumble, the crystals' faint hum. Around you: gusts, silk creaking in
    ///    the wind, far-off chittering, pebbles trickling down the rocks.
    ///  - The Hive Core (the hive's music): the cavern breathing, the core's crushed hum, resin bubbling. Around you
    ///    and above: drips, the hive groaning, something skittering in the walls, bubbles bursting.
    /// It plays only in a level (a scene with a LevelFlow): it fades in as the level comes up, out as it's left, drops
    /// while you're down, and stops while paused. It has a volume of its own, AMBIENCE in the options. The bed streams
    /// from disk; the sounds around you are ordinary sound effects of the least importance, so they never take a voice
    /// from the fight. GameAudio makes it.
    /// </summary>
    public class Ambience : MonoBehaviour
    {
        const float BedGain = 0.65f;       // the bed against the sound effects: about 10 dB under the music
        const float FadeIn = 3f, FadeOut = 1f, DownLevel = 0.4f;

        /// <summary>One place's sounds: its bed, and the sounds around you, how often and where.</summary>
        class Place
        {
            public string bed;
            public Sound[] around;
            public float minGap, maxGap;   // seconds between the sounds around you
            public float near, far;        // how far from you they are, in meters
            public float low, high;        // how far above you
        }

        static readonly Place Barrens = new Place
        {
            bed = "amb_barrens",
            around = new[] { Sound.AmbGust, Sound.AmbSilk, Sound.AmbChitter, Sound.AmbPebbles },
            minGap = 2.5f, maxGap = 6f, near = 10f, far = 24f, low = 0.5f, high = 5f,
        };

        static readonly Place Hive = new Place
        {
            bed = "amb_hive",
            around = new[] { Sound.AmbDrip, Sound.AmbDrip, Sound.AmbGroan, Sound.AmbSkitter, Sound.AmbBubble },   // drips twice as often
            minGap = 1.8f, maxGap = 4.5f, near = 6f, far = 20f, low = 2f, high = 10f,
        };

        AudioSource bed;
        Place playing;      // the place whose bed is loaded
        float fade, duck = 1f, nextAround = -1f, nextSearch;
        int lastAround = -1;

        LevelFlow level;
        Health playerHealth;
        AudioListener listener;

        void Awake()
        {
            bed = gameObject.AddComponent<AudioSource>();
            bed.playOnAwake = false;
            bed.loop = true;
            bed.spatialBlend = 0f;
            bed.dopplerLevel = 0f;
            bed.priority = 100;   // if every voice is ever taken, the fight's sounds come first
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            level = null; playerHealth = null; listener = null;
            nextSearch = 0f;
            nextAround = -1f;
        }

        /// <summary>Finds what the ambience listens to. Repeated each second for anything not found.</summary>
        void Search()
        {
            nextSearch = Time.unscaledTime + 1f;
            if (!level) level = FindAnyObjectByType<LevelFlow>();
            if (!listener) listener = FindAnyObjectByType<AudioListener>();
            if (!playerHealth)
            {
                var controls = FindAnyObjectByType<PlayerControls>();
                if (controls) playerHealth = controls.GetComponent<Health>();
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;   // fades still run on the victory screen, where time stops
            if ((!level || !listener || !playerHealth) && Time.unscaledTime >= nextSearch) Search();

            Place wanted = level && !LevelFlow.Leaving ? (level.Music == LevelMusic.Hive ? Hive : Barrens) : null;
            if (wanted != playing)
            {
                fade = Mathf.MoveTowards(fade, 0f, dt / FadeOut);   // the old bed goes before the new one comes
                if (fade <= 0f) Load(wanted);
            }
            else if (playing != null) fade = Mathf.MoveTowards(fade, 1f, dt / FadeIn);

            bool down = playerHealth && playerHealth.IsDead;
            duck = Mathf.MoveTowards(duck, down ? DownLevel : 1f, dt * 1.5f);
            if (playing == null) return;
            bed.volume = GameAudio.AmbienceVolume * BedGain * fade * duck;

            if (wanted == playing && fade > 0.5f) Around(playing);
        }

        /// <summary>Puts a place's bed on, or takes it off and lets the streamed clip go.</summary>
        void Load(Place place)
        {
            playing = place;
            lastAround = -1;
            nextAround = -1f;
            bed.Stop();
            bed.clip = place != null ? Resources.Load<AudioClip>("Audio/Ambience/" + place.bed) : null;
            if (!bed.clip) return;   // none, or missing: silence rather than an error
            bed.volume = 0f;
            bed.time = Random.Range(0f, bed.clip.length * 0.9f);   // not the same opening every time
            bed.Play();
        }

        /// <summary>Every few seconds of play, a sound from somewhere around you, never the same one twice running.</summary>
        void Around(Place place)
        {
            if (!listener) return;
            float now = Time.time;   // game time, so nothing plays while paused or on the controls screen
            if (nextAround < 0f) nextAround = now + Random.Range(place.minGap, place.maxGap);
            if (now < nextAround) return;
            nextAround = now + Random.Range(place.minGap, place.maxGap);

            int count = place.around.Length;
            int pick = Random.Range(0, count);
            if (pick == lastAround) pick = (pick + 1 + Random.Range(0, count - 1)) % count;
            lastAround = pick;

            float angle = Random.value * Mathf.PI * 2f, distance = Random.Range(place.near, place.far);
            Vector3 at = listener.transform.position
                       + new Vector3(Mathf.Cos(angle) * distance, Random.Range(place.low, place.high), Mathf.Sin(angle) * distance);
            Sfx.At(place.around[pick], at, Random.Range(0.6f, 1f) * duck, Random.Range(0.9f, 1.1f));
        }
    }
}
