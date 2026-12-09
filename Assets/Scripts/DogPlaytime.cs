using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

// DogPlaytime  (AR objects interact with one another)
// Put this on XR Origin.
// When two dogs get close (move their cards together),
// they turn to face each other, both wag their tails, a sound plays and a popup says
// "Bao and Rex are playing together!".
// Tip: leave "Log Distances" on at first. The Console prints how far apart the dogs are,
// so you can pick a good Play Distance for your printed cards.
public class DogPlaytime : MonoBehaviour
{
    [Header("References (auto-filled if left empty)")]
    public ARTrackedImageManager imageManager;
    public PetInteractions pets;

    public string[] dogNames = { "Bao", "Lucky", "Pico", "Rex" };

    [Tooltip("Two dogs closer than this (metres) start playing.")]
    public float playDistance = 0.3f;
    [Tooltip("Seconds before the same two dogs can play again.")]
    public float cooldown = 8f;
    public bool turnToFaceEachOther = true;
    [Tooltip("Set to 180 if the dogs turn their backs to each other.")]
    public float modelYawOffset = 0f;
    public AudioClip playSound;
    [Tooltip("Optional: a hearts / sparkle particle prefab shown between the dogs.")]
    public GameObject playEffectPrefab;
    public bool logDistances = true;

    readonly List<Transform> dogs = new List<Transform>();
    readonly Dictionary<(Transform, Transform), float> lastPlayed = new Dictionary<(Transform, Transform), float>();
    float nextLog;
    AudioSource sfx;

    void Awake()
    {
        if (imageManager == null) imageManager = GetComponent<ARTrackedImageManager>();
        if (imageManager == null) imageManager = FindAnyObjectByType<ARTrackedImageManager>();
        if (pets == null) pets = FindAnyObjectByType<PetInteractions>();

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
    }

    void Update()
    {
        // pups only play (and make sounds) while you're on the scanning page
        if (AppFlow.Instance != null && !AppFlow.Instance.IsScanning) return;
        PetUtils.FindDogs(imageManager, dogNames, dogs);

        bool log = logDistances && dogs.Count > 1 && Time.time >= nextLog;
        if (log) nextLog = Time.time + 2f;

        for (int i = 0; i < dogs.Count; i++)
        {
            for (int j = i + 1; j < dogs.Count; j++)
            {
                Transform a = dogs[i], b = dogs[j];
                Vector3 d = b.position - a.position;
                d.y = 0f;
                float dist = d.magnitude;

                if (log) Debug.Log("[DogPlaytime] " + a.name + " <-> " + b.name + ": " + dist.ToString("0.00") +
                                   " m (they play when under " + playDistance.ToString("0.00") + " m)");
                if (dist > playDistance) continue;

                var key = a.GetHashCode() < b.GetHashCode() ? (a, b) : (b, a);
                if (lastPlayed.TryGetValue(key, out float t) && Time.time - t < cooldown) continue;
                lastPlayed[key] = Time.time;
                StartCoroutine(Play(a, b));
            }
        }
    }

    IEnumerator Play(Transform a, Transform b)
    {
        if (playSound != null) sfx.PlayOneShot(playSound);

        string an = PetUtils.DogNameOf(a, dogNames);
        string bn = PetUtils.DogNameOf(b, dogNames);
        if (AppFlow.Instance != null)
            AppFlow.Instance.ShowPopup(an == bn ? "Two " + an + "s are playing together!" : an + " and " + bn + " are playing together!");

        if (playEffectPrefab != null)
        {
            Vector3 mid = (a.position + b.position) * 0.5f + Vector3.up * 0.1f;
            Destroy(Instantiate(playEffectPrefab, mid, Quaternion.identity), 3f);
        }

        if (turnToFaceEachOther)
        {
            Quaternion ra0 = a.rotation, rb0 = b.rotation;
            Quaternion ra1 = Facing(a, b), rb1 = Facing(b, a);
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                if (a == null || b == null) yield break;
                a.rotation = Quaternion.Slerp(ra0, ra1, t / 0.4f);
                b.rotation = Quaternion.Slerp(rb0, rb1, t / 0.4f);
                yield return null;
            }
        }

        if (pets != null)
        {
            if (a != null) pets.PlaySwipe(a, false);   // false = not the player, so no free pup friends
            if (b != null) pets.PlaySwipe(b, false);
        }
    }

    Quaternion Facing(Transform from, Transform to)
    {
        Vector3 d = to.position - from.position;
        d.y = 0f;
        if (d.sqrMagnitude < 0.000001f) return from.rotation;
        return Quaternion.LookRotation(d) * Quaternion.Euler(0f, modelYawOffset, 0f);
    }
}
