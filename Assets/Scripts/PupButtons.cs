using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

// PupButtons
// Icon buttons on the scanning page that work on the pup you're looking at
// (the one closest to the middle of the screen):
//   Wag / Sit / Bark  -> play that pup's animation (counts as playing, so it becomes a pup friend)
//   Life size         -> shows that pup on the real floor at its real height (plane detection)
//   Back (life size)  -> back to normal scanning
// Put this on XR Origin and drag your buttons in. No OnClick events needed.
public class PupButtons : MonoBehaviour
{
    [Header("References (auto-filled if left empty)")]
    public PetInteractions pets;
    public ARTrackedImageManager imageManager;
    public LifeSizeViewer lifeSize;
    public Camera arCamera;

    [Header("Pups (same order as Real Heights)")]
    public string[] pupNames = { "Bao", "Lucky", "Pico", "Rex" };
    [Tooltip("Real height of each pup in metres, used by Life size.")]
    public float[] realHeights = { 0.30f, 0.45f, 0.20f, 0.60f };

    [Header("Icon buttons")]
    public Button wagButton;
    public Button sitButton;
    public Button barkButton;
    [Tooltip("How long the pup sits when you press Sit.")]
    public float sitSeconds = 3f;

    [Header("Life size")]
    public Button lifeSizeButton;
    public Button lifeSizeBackButton;
    [Tooltip("Shown only in Life size mode (e.g. a bar with a hint text and the Back button).")]
    public GameObject lifeSizeBar;
    [Tooltip("Hidden in Life size mode (e.g. the icon button row, the counter, the About button).")]
    public GameObject[] hideInLifeSize;

    readonly List<Transform> dogs = new List<Transform>();

    void Awake()
    {
        if (pets == null) pets = FindAnyObjectByType<PetInteractions>();
        if (imageManager == null) imageManager = FindAnyObjectByType<ARTrackedImageManager>();
        if (lifeSize == null) lifeSize = FindAnyObjectByType<LifeSizeViewer>();

        if (wagButton != null) wagButton.onClick.AddListener(() => { var d = FocusDog(); if (d != null && pets != null) pets.PlaySwipe(d); });
        if (sitButton != null) sitButton.onClick.AddListener(() => { var d = FocusDog(); if (d != null && pets != null) pets.PlaySit(d, sitSeconds); });
        if (barkButton != null) barkButton.onClick.AddListener(() => { var d = FocusDog(); if (d != null && pets != null) pets.PlayTap(d); });
        if (lifeSizeButton != null) lifeSizeButton.onClick.AddListener(StartLifeSize);
        if (lifeSizeBackButton != null) lifeSizeBackButton.onClick.AddListener(() => { if (lifeSize != null) lifeSize.End(); });
    }

    void OnDisable()
    {
        if (lifeSize != null) lifeSize.End();
    }

    void Update()
    {
        if (arCamera == null) arCamera = Camera.main;

        bool life = lifeSize != null && lifeSize.IsActive;
        // leaving the scanning page also ends Life size
        if (life && AppFlow.Instance != null && !AppFlow.Instance.IsScanning) { lifeSize.End(); life = false; }

        if (lifeSizeBar != null) lifeSizeBar.SetActive(life);
        if (lifeSizeButton != null) lifeSizeButton.gameObject.SetActive(!life);
        if (hideInLifeSize != null)
            foreach (var g in hideInLifeSize) if (g != null) g.SetActive(!life);

        bool hasDog = !life && FocusDog() != null;
        if (wagButton != null) wagButton.interactable = hasDog;
        if (sitButton != null) sitButton.interactable = hasDog;
        if (barkButton != null) barkButton.interactable = hasDog;
        if (lifeSizeButton != null) lifeSizeButton.interactable = hasDog;
    }

    void StartLifeSize()
    {
        Transform d = FocusDog();
        if (d == null || lifeSize == null) return;
        string pup = PetUtils.DogNameOf(d, pupNames);
        int i = System.Array.IndexOf(pupNames, pup);
        float h = (i >= 0 && realHeights != null && i < realHeights.Length) ? realHeights[i] : 0f;
        lifeSize.Begin(pup, h);
    }

    // The visible pup closest to the middle of the screen.
    public Transform FocusDog()
    {
        if (arCamera == null) return null;
        PetUtils.FindDogs(imageManager, pupNames, dogs);
        Transform best = null;
        float bestDist = float.MaxValue;
        foreach (var dog in dogs)
        {
            if (lifeSize != null && lifeSize.IsActive) break;
            Vector3 p = PetUtils.TryGetBounds(dog, out Bounds b) ? b.center : dog.position;
            Vector3 vp = arCamera.WorldToViewportPoint(p);
            if (vp.z <= 0f || vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.1f) continue;
            float dist = (new Vector2(vp.x, vp.y) - new Vector2(0.5f, 0.5f)).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; best = dog; }
        }
        return best;
    }
}
