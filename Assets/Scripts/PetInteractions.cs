using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.ARFoundation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// PetInteractions
// Put this on the same GameObject as PetSpawner (XR Origin). PetSpawner is not changed.
//   Tap a dog          -> Angry   (AngryStart -> AngryCycle for a moment -> AngryEnd) + tap sound
//   Swipe on a dog     -> Wag     (WigglingTail for a moment)                        + swipe sound
//   Press and hold dog -> Sit     (SittingStart -> SittingCycle while held -> SittingEnd on release) + hold sound
// Afterwards the dog goes back to the Idle state (Breathing).
// Also works on the Life size dog (LifeSizeViewer) and can be triggered by UI buttons (PupButtons).
// Needs PetUtils.cs in the project.
//
// State names must match the boxes in the dog's Animator window exactly.
// Leave Start or End empty if an action doesn't have that part.
[RequireComponent(typeof(AudioSource))]
public class PetInteractions : MonoBehaviour
{
    [System.Serializable]
    public class GestureAnimation
    {
        [Tooltip("Played once first (optional).")]
        public string startState;
        [Tooltip("Main / looping part.")]
        public string loopState;
        [Tooltip("Played once at the end (optional).")]
        public string endState;
        [Tooltip("How long the loop part plays for (ignored for Hold: it plays while you hold).")]
        public float loopSeconds = 1.5f;
        [Tooltip("Play the loop part this many times instead. 0 = use Loop Seconds.")]
        public int loopCount = 0;
        public AudioClip sound;
        [Tooltip("Repeat the sound for as long as the action plays (e.g. keep barking while angry).")]
        public bool loopSound = false;
        [Tooltip("Cut the sound off when the action ends (sits back up / stops wagging / stops barking).")]
        public bool stopSoundWithAction = true;
        [Tooltip("Stop the sound after this many seconds anyway. 0 = no limit.")]
        public float maxSoundSeconds = 0f;
    }

    [Header("References (auto-filled if left empty)")]
    public ARTrackedImageManager imageManager;
    public Camera arCamera;

    [Header("Dog names (spawned objects must start with one of these)")]
    public string[] dogNames = { "Bao", "Lucky", "Pico", "Rex" };

    [Header("Animations (state names exactly as in the Animator window)")]
    public string idleState = "Breathing";

    public GestureAnimation tap = new GestureAnimation
    {
        startState = "AngryStart", loopState = "AngryCycle", endState = "AngryEnd", loopSeconds = 1.5f
    };

    public GestureAnimation swipe = new GestureAnimation
    {
        startState = "", loopState = "WigglingTail", endState = "", loopSeconds = 2f, loopCount = 4
    };

    public GestureAnimation hold = new GestureAnimation
    {
        startState = "SittingStart", loopState = "SittingCycle", endState = "SittingEnd", loopSeconds = 0f
    };

    [Tooltip("How long the blend between animations takes (seconds).")]
    public float blendTime = 0.15f;

    [Header("Sound")]
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Slightly changes the pitch each time so it sounds less robotic.")]
    public bool randomPitch = true;

    [Header("Gestures")]
    [Tooltip("Finger can move this many pixels and still count as a tap / hold.")]
    public float maxTapMove = 25f;
    [Tooltip("Press longer than this (seconds) without moving = hold. Shorter = tap.")]
    public float holdTime = 0.5f;
    [Tooltip("Drag at least this many pixels to count as a swipe.")]
    public float minSwipeDistance = 60f;
    [Tooltip("Ignore presses that start on a UI button (the see-through page behind the buttons does not count).")]
    public bool ignoreTapsOnUI = true;

    // ---------------------------------------------------------------------

    readonly List<Transform> dogs = new List<Transform>();
    readonly Dictionary<Animator, Coroutine> running = new Dictionary<Animator, Coroutine>();
    readonly HashSet<Animator> released = new HashSet<Animator>();
    readonly HashSet<string> warned = new HashSet<string>();
    AudioSource audioSource;

    // pointer state
    bool pressing, swiped, holding;
    Vector2 pressPos;
    float pressTime;
    Transform pressDog;

    void Reset()
    {
        imageManager = GetComponent<ARTrackedImageManager>();
        arCamera = Camera.main;
    }

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // plain 2D sound, always audible

        if (imageManager == null) imageManager = GetComponent<ARTrackedImageManager>();
        if (imageManager == null) imageManager = FindAnyObjectByType<ARTrackedImageManager>();
    }

    void Update()
    {
        if (arCamera == null) arCamera = Camera.main;
        RefreshDogList();
        HandlePointer();
    }

    // ------------------------------------------------------------ finding dogs

    void RefreshDogList()
    {
        dogs.Clear();
        if (imageManager == null) return;

        foreach (var image in imageManager.trackables)
        {
            foreach (Transform child in image.transform)
            {
                if (child.gameObject.activeInHierarchy && IsDog(child))
                    dogs.Add(child);
            }
        }

        // the Life size dog (LifeSizeViewer)
        PetUtils.ExtraDogs.RemoveAll(d => d == null);
        foreach (var d in PetUtils.ExtraDogs)
            if (d.gameObject.activeInHierarchy && !dogs.Contains(d)) dogs.Add(d);
    }

    bool IsDog(Transform t)
    {
        if (dogNames == null || dogNames.Length == 0)
            return t.GetComponentInChildren<Renderer>() != null;

        foreach (var n in dogNames)
            if (!string.IsNullOrEmpty(n) && t.name.StartsWith(n)) return true;
        return false;
    }

    bool TryGetBounds(Transform dog, out Bounds bounds)
    {
        bounds = new Bounds();
        bool found = false;
        foreach (var r in dog.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            if (r is SpriteRenderer || r.GetComponent<TextMesh>() != null) continue; // skip heart
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return found;
    }

    Transform DogUnderScreenPoint(Vector2 screenPos)
    {
        if (arCamera == null) return null;
        Ray ray = arCamera.ScreenPointToRay(screenPos);

        Transform best = null;
        float bestDist = float.MaxValue;
        foreach (var dog in dogs)
        {
            if (!TryGetBounds(dog, out Bounds b)) continue;
            b.Expand(b.size.magnitude * 0.2f); // a bit bigger so it's easy to hit
            if (b.IntersectRay(ray, out float dist) && dist < bestDist)
            {
                bestDist = dist;
                best = dog;
            }
        }
        return best;
    }

    // ------------------------------------------------------------ input

    bool ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up)
    {
#if ENABLE_INPUT_SYSTEM
        var p = Pointer.current;
        if (p == null) { pos = default; down = held = up = false; return false; }
        pos = p.position.ReadValue();
        down = p.press.wasPressedThisFrame;
        held = p.press.isPressed;
        up = p.press.wasReleasedThisFrame;
        return true;
#else
        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            pos = t.position;
            down = t.phase == TouchPhase.Began;
            up = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            held = !up;
            return true;
        }
        pos = Input.mousePosition;
        down = Input.GetMouseButtonDown(0);
        held = Input.GetMouseButton(0);
        up = Input.GetMouseButtonUp(0);
        return true;
#endif
    }

    void HandlePointer()
    {
        // Only on the scanning page (not through Home, Your Matches, tutorials...)
        if (AppFlow.Instance != null && !AppFlow.Instance.IsScanning)
        {
            if (holding && pressDog != null)
            {
                Animator a = pressDog.GetComponentInChildren<Animator>();
                if (a != null) released.Add(a);   // let a sitting pup stand up again
            }
            pressing = false; holding = false; pressDog = null;
            return;
        }
        if (!ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up)) return;

        if (down)
        {
            // Only presses on BUTTONS are ignored. (Before, the see-through scanning page itself
            // counted as "UI", so every tap, swipe and hold on a dog was thrown away.)
            if (ignoreTapsOnUI && PetUtils.PointerOverButton(pos))
                return;

            pressing = true;
            swiped = false;
            holding = false;
            pressPos = pos;
            pressTime = Time.time;
            pressDog = DogUnderScreenPoint(pos);
        }

        if (!pressing) return;

        float moved = (pos - pressPos).magnitude;

        // SWIPE: finger dragged far enough (starting on a dog, or across one)
        if (held && !swiped && !holding && moved >= minSwipeDistance)
        {
            Transform dog = pressDog != null ? pressDog : DogUnderScreenPoint(pos);
            if (dog != null)
            {
                swiped = true;
                StartGesture(dog, swipe, false);
            }
        }

        // HOLD: finger stays still on a dog long enough
        if (held && !swiped && !holding && pressDog != null
            && moved <= maxTapMove && Time.time - pressTime >= holdTime)
        {
            holding = true;
            StartGesture(pressDog, hold, true);
        }

        if (up)
        {
            if (holding)
            {
                // let go -> stand up again
                if (pressDog != null)
                {
                    Animator a = pressDog.GetComponentInChildren<Animator>();
                    if (a != null) released.Add(a);
                }
            }
            else if (!swiped && moved <= maxTapMove)
            {
                // TAP: quick press and release
                Transform dog = DogUnderScreenPoint(pos);
                if (dog == null) dog = pressDog;
                if (dog != null) StartGesture(dog, tap, false);
            }

            pressing = false;
            holding = false;
            pressDog = null;
        }
    }

    // ------------------------------------------------------------ animation + sound

    // Fired whenever the PLAYER plays with a dog (gesture or button). AppFlow uses it for "Pup friends".
    public static event System.Action<Transform> DogInteracted;

    void StartGesture(Transform dog, GestureAnimation g, bool untilReleased, bool byPlayer = true)
    {
        if (byPlayer) DogInteracted?.Invoke(dog);

        Animator anim = dog.GetComponentInChildren<Animator>();
        if (anim == null || anim.runtimeAnimatorController == null)
        {
            PlaySound(g.sound);
            WarnOnce(dog.name + "noanim", dog.name + " has no Animator Controller, so only the sound played.");
            return;
        }

        // stop whatever this dog was doing
        if (running.TryGetValue(anim, out Coroutine c) && c != null) StopCoroutine(c);
        released.Remove(anim);

        StartActionSound(anim, g);
        running[anim] = StartCoroutine(PlayGesture(anim, dog.name, g, untilReleased));
    }

    // ------------------------------------------------------------ called by buttons and other scripts
    // (PupButtons and DogPlaytime use these)

    // byPlayer = false when the game does it by itself (e.g. two dogs playing), so it doesn't count as a pup friend.
    public void PlayTap(Transform dog, bool byPlayer = true)   { if (dog != null) StartGesture(dog, tap, false, byPlayer); }
    public void PlaySwipe(Transform dog, bool byPlayer = true) { if (dog != null) StartGesture(dog, swipe, false, byPlayer); }

    public void PlaySit(Transform dog, float seconds, bool byPlayer = true)
    {
        if (dog == null) return;
        StartGesture(dog, hold, true, byPlayer);
        StartCoroutine(ReleaseAfter(dog, seconds));
    }

    IEnumerator ReleaseAfter(Transform dog, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (dog == null) yield break;
        Animator a = dog.GetComponentInChildren<Animator>();
        if (a != null && running.ContainsKey(a)) released.Add(a);
    }

    // The dog's card went out of view (PetSpawner hides the dog): stop animating it, no warnings.
    static bool Live(Animator a) => a != null && a.isActiveAndEnabled;

    IEnumerator PlayGesture(Animator anim, string dogName, GestureAnimation g, bool untilReleased)
    {
        // 1. Start part (played once)
        int start = StateHash(anim, dogName, g.startState);
        if (start != 0) yield return PlayOnce(anim, start);

        // 2. Loop part (for some seconds, or while the finger is held down)
        int loop = StateHash(anim, dogName, g.loopState);
        if (loop != 0 && Live(anim))
        {
            if (!IsIn(anim, loop)) anim.CrossFadeInFixedTime(loop, blendTime, 0);
            yield return null; // let the Animator start the blend

            float t = Time.deltaTime;
            int restarts = 0;
            bool everEntered = false;
            while (Live(anim))
            {
                AnimatorStateInfo cur = anim.GetCurrentAnimatorStateInfo(0);
                bool transitioning = anim.IsInTransition(0);
                int next = transitioning ? anim.GetNextAnimatorStateInfo(0).shortNameHash : 0;

                bool enteringLoop = transitioning && next == loop;                   // blending into it
                bool inLoop = !transitioning && cur.shortNameHash == loop;
                bool leavingLoop = transitioning && cur.shortNameHash == loop && next != loop; // an Animator arrow is taking it away

                float progress = cur.shortNameHash == loop
                    ? (cur.loop ? cur.normalizedTime : Mathf.Min(cur.normalizedTime, 1f))
                    : 0f;
                float timesPlayed = restarts + progress;

                // finished?
                if (untilReleased) { if (released.Contains(anim)) break; }
                else if (g.loopCount > 0) { if (timesPlayed >= g.loopCount - 0.05f || t >= 30f) break; }
                else if (t >= g.loopSeconds) break;

                // keep it going: restart when the clip ends, or when an Animator
                // arrow (exit time) tries to send the dog to another state
                bool clipEnded = inLoop && !cur.loop && cur.normalizedTime >= 1f;
                bool lost = !enteringLoop && cur.shortNameHash != loop;
                if (clipEnded || leavingLoop || lost)
                {
                    anim.Play(loop, 0, 0f);
                    if (clipEnded || leavingLoop || everEntered) restarts++;
                }
                if (cur.shortNameHash == loop) everEntered = true;

                t += Time.deltaTime;
                yield return null;
            }
        }
        else if (untilReleased)
        {
            while (Live(anim) && !released.Contains(anim)) yield return null;
        }

        // 3. End part (played once)
        int end = StateHash(anim, dogName, g.endState);
        if (end != 0 && Live(anim)) yield return PlayOnce(anim, end);

        if (g.stopSoundWithAction) StopActionSound(anim);

        // 4. Back to idle
        int idle = StateHash(anim, dogName, idleState);
        if (idle != 0 && Live(anim)) anim.CrossFadeInFixedTime(idle, blendTime, 0);

        if (anim != null)
        {
            released.Remove(anim);
            running.Remove(anim);
        }
    }

    // Blend into a state and wait until it has played through once.
    IEnumerator PlayOnce(Animator anim, int hash)
    {
        if (anim == null) yield break;
        if (Live(anim) && !IsIn(anim, hash)) anim.CrossFadeInFixedTime(hash, blendTime, 0);

        // wait until the animator is really in the state (max 1 s)
        float waited = 0f;
        while (Live(anim) && anim.GetCurrentAnimatorStateInfo(0).shortNameHash != hash && waited < 1f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        // wait until it finishes (or the Animator moves on by itself)
        while (Live(anim))
        {
            AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
            if (info.shortNameHash != hash || info.normalizedTime >= 0.95f) break;
            yield return null;
        }
    }

    bool IsIn(Animator anim, int hash)
    {
        if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash == hash) return true;
        return anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).shortNameHash == hash;
    }

    // Returns 0 if the name is empty or the state doesn't exist (and warns once).
    int StateHash(Animator anim, string dogName, string stateName)
    {
        if (anim == null || string.IsNullOrEmpty(stateName)) return 0;
        int hash = Animator.StringToHash(stateName);
        if (anim.HasState(0, hash)) return hash;

        WarnOnce(dogName + stateName,
            "No state called '" + stateName + "' in " + dogName + "'s Animator (Base Layer). " +
            "Clips in its controller: " + ClipNames(anim));
        return 0;
    }

    // Each pup gets its own sound player, so its sound can stop when its action stops.
    readonly Dictionary<Animator, AudioSource> actionSounds = new Dictionary<Animator, AudioSource>();
    readonly Dictionary<Animator, Coroutine> soundTimers = new Dictionary<Animator, Coroutine>();

    void StartActionSound(Animator anim, GestureAnimation g)
    {
        StopActionSound(anim);
        if (g.sound == null || anim == null) return;
        if (!actionSounds.TryGetValue(anim, out AudioSource src) || src == null)
        {
            src = anim.gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            actionSounds[anim] = src;
        }
        src.clip = g.sound;
        src.loop = g.loopSound;
        src.volume = volume;
        src.pitch = randomPitch ? Random.Range(0.92f, 1.08f) : 1f;
        src.Play();
        if (g.maxSoundSeconds > 0f) soundTimers[anim] = StartCoroutine(StopSoundAfter(anim, g.maxSoundSeconds));
    }

    IEnumerator StopSoundAfter(Animator anim, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        soundTimers.Remove(anim);
        StopActionSound(anim);
    }

    void StopActionSound(Animator anim)
    {
        if (anim == null) return;
        if (soundTimers.TryGetValue(anim, out Coroutine c) && c != null) { StopCoroutine(c); soundTimers.Remove(anim); }
        if (actionSounds.TryGetValue(anim, out AudioSource src) && src != null) src.Stop();
    }

    void PlaySound(AudioClip clip)
    {
        if (clip == null || audioSource == null) return;
        audioSource.pitch = randomPitch ? Random.Range(0.92f, 1.08f) : 1f;
        audioSource.PlayOneShot(clip, volume);
    }

    string ClipNames(Animator anim)
    {
        var names = new List<string>();
        foreach (var c in anim.runtimeAnimatorController.animationClips)
            if (c != null && !names.Contains(c.name)) names.Add(c.name);
        return string.Join(", ", names);
    }

    void WarnOnce(string key, string message)
    {
        if (warned.Add(key)) Debug.LogWarning("[PetInteractions] " + message);
    }
}
