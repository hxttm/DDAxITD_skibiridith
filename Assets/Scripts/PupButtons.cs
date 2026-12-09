using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

// PupButtons
// Buttons on the scanning page. Put this on XR Origin and drag your buttons in. No OnClick events needed.
//
//   Always (except in Life size) -> ? is shown
//   At least 1 pup on screen   -> Wag, Sit and Bark are shown
//                                 (Wag / Sit / Bark make EVERY pup on screen do it, so it works with 2 pups)
//   Exactly 1 pup on screen    -> Life size is shown too (the About button is handled by DogAboutCardPopup)
//   No pup on screen           -> those buttons hide again
//   ?                          -> shows the tutorial pages again, then comes back to scanning
//   Life size / Back           -> that pup on the real floor at its real height, and back to scanning
public class PupButtons : MonoBehaviour
{
    public static PupButtons Instance { get; private set; }

    [Header("References (auto-filled if left empty)")]
    public PetInteractions pets;
    public ARTrackedImageManager imageManager;
    public LifeSizeViewer lifeSize;
    public Camera arCamera;

    [Header("Pups (same order as Real Heights)")]
    public string[] pupNames = { "Bao", "Lucky", "Pico", "Rex" };
    [Tooltip("Real height of each pup in metres, used by Life size.")]
    public float[] realHeights = { 0.30f, 0.45f, 0.20f, 0.60f };

    [Header("Wag / Sit / Bark: shown while at least 1 pup is on screen")]
    public Button wagButton;
    public Button sitButton;
    public Button barkButton;
    [Tooltip("The ? button (always shown, except in Life size). Shows the tutorial pages again.")]
    public Button helpButton;
    [Tooltip("How long the pup sits when you press Sit.")]
    public float sitSeconds = 3f;

    [Header("Shown only when exactly 1 pup is on screen")]
    public Button lifeSizeButton;

    [Header("Life size mode")]
    public Button lifeSizeBackButton;
    [Tooltip("Shown only in Life size mode (e.g. a bar with a hint text and the Back button).")]
    public GameObject lifeSizeBar;
    [Tooltip("Hidden in Life size mode (e.g. the Interactions row, the counter). Don't put the scanner Back button here (in Life size it takes you back to scanning).")]
    public GameObject[] hideInLifeSize;

    [Header("Tracking")]
    [Tooltip("A pup can flicker out of tracking for this long (seconds) before its buttons hide.")]
    public float graceSeconds = 0.4f;

    // Read by DogAboutCardPopup
    public bool HasDog { get; private set; }
    public Transform SingleDog { get; private set; }
    public string SingleDogName => SingleDog != null ? PetUtils.DogNameOf(SingleDog, pupNames) : null;
    public bool InLifeSize => lifeSize != null && lifeSize.IsActive;

    readonly List<Transform> visible = new List<Transform>();
    readonly List<Transform> lastVisible = new List<Transform>();
    float lastAny = -99f, lastSingle = -99f, lastMulti = -99f;
    Transform lastSingleDog;
    bool loggedFirstDog;
    bool wasLife;
    Vector2 backPress;

    bool LifeBackHit(Vector2 pos)
    {
        if (lifeSizeBackButton == null || !lifeSizeBackButton.gameObject.activeInHierarchy) return false;
        var rt = lifeSizeBackButton.transform as RectTransform;
        if (RectTransformUtility.RectangleContainsScreenPoint(rt, pos, null)) return true;
        // the arrow picture may be on the parent object
        var parent = rt.parent as RectTransform;
        return parent != null && parent.GetComponent<Button>() != null &&
               RectTransformUtility.RectangleContainsScreenPoint(parent, pos, null);
    }

    void Awake()
    {
        Instance = this;
        if (pets == null) pets = FindAnyObjectByType<PetInteractions>();
        if (imageManager == null) imageManager = FindAnyObjectByType<ARTrackedImageManager>();
        if (lifeSize == null) lifeSize = FindAnyObjectByType<LifeSizeViewer>();

        Hook(wagButton, () => { foreach (var d in TargetDogs()) pets?.PlaySwipe(d); });
        Hook(sitButton, () => { foreach (var d in TargetDogs()) pets?.PlaySit(d, sitSeconds); });
        Hook(barkButton, () => { foreach (var d in TargetDogs()) pets?.PlayTap(d); });
        Hook(helpButton, () => { if (AppFlow.Instance != null) AppFlow.Instance.ShowTutorialsAgain(); });
        Hook(lifeSizeButton, StartLifeSize);
        Hook(lifeSizeBackButton, EndLifeSize);

        if (pets == null) Debug.LogWarning("[PupButtons] No PetInteractions in the scene, so Wag / Sit / Bark can't play.");
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    static void Hook(Button b, UnityEngine.Events.UnityAction action)
    {
        if (b != null) b.onClick.AddListener(action);
    }

    void OnDisable()
    {
        if (lifeSize != null) lifeSize.End();
    }

    void Update()
    {
        if (arCamera == null) arCamera = Camera.main;

        bool life = InLifeSize;
        // leaving the scanning page also ends Life size
        if (life && AppFlow.Instance != null && !AppFlow.Instance.IsScanning) { lifeSize.End(); life = false; }

        if (lifeSizeBar != null && lifeSizeBar.activeSelf != life) lifeSizeBar.SetActive(life);
        if (hideInLifeSize != null)
            foreach (var g in hideInLifeSize)
            {
                // the counter / All pups met panel are handled by AppFlow
                if (g == null || (AppFlow.Instance != null && AppFlow.Instance.IsCounterObject(g))) continue;
                if (g.activeSelf == life) g.SetActive(!life);
            }
        if (life != wasLife)
        {
            wasLife = life;
            if (AppFlow.Instance != null) AppFlow.Instance.RefreshCounter();
        }

        // Backup for the Life size Back button: works even if text or a panel lies on top of it
        if (life && PetUtils.ReadPointer(out Vector2 ppos, out bool pdown, out _, out bool pup))
        {
            if (pdown) backPress = ppos;
            if (pup && (ppos - backPress).magnitude < 40f && LifeBackHit(ppos) && LifeEndedFrame != Time.frameCount)
            {
                EndLifeSize();
                life = false;
            }
        }

        RefreshDogs(life);

        bool any = !life && HasDog;
        Show(wagButton, any);
        Show(sitButton, any);
        Show(barkButton, any);
        Show(helpButton, !life);
        Show(lifeSizeButton, !life && SingleDog != null);

        if (any && !loggedFirstDog)
        {
            loggedFirstDog = true;
            Debug.Log("[PupButtons] Pup on screen, showing Wag / Sit / Bark" +
                      (wagButton == null ? " (Wag Button slot is empty!)" : ""));
        }
    }

    void RefreshDogs(bool life)
    {
        visible.Clear();
        if (!life) PetUtils.FindVisibleDogs(imageManager, pupNames, arCamera, visible);

        float now = Time.unscaledTime;
        if (visible.Count >= 1)
        {
            lastAny = now;
            lastVisible.Clear();
            lastVisible.AddRange(visible);
        }
        if (visible.Count == 1) { lastSingle = now; lastSingleDog = visible[0]; }
        if (visible.Count >= 2) lastMulti = now;

        if (life) { HasDog = false; SingleDog = null; return; }

        HasDog = now - lastAny <= graceSeconds;
        bool single = now - lastSingle <= graceSeconds && lastSingle >= lastMulti && lastSingleDog != null;
        SingleDog = single ? lastSingleDog : null;
    }

    static void Show(Button b, bool on)
    {
        if (b != null && b.gameObject.activeSelf != on) b.gameObject.SetActive(on);
    }

    // Every pup on screen (or the ones just seen, if tracking flickered for a moment).
    List<Transform> TargetDogs()
    {
        var list = new List<Transform>(visible.Count > 0 ? visible : lastVisible);
        list.RemoveAll(d => d == null);
        return list;
    }

    // Back to normal scanning (Life size Back button, or the scanner's Back button in Life size).
    public void EndLifeSize()
    {
        if (lifeSize != null && lifeSize.IsActive) LifeEndedFrame = Time.frameCount;
        Debug.Log("[PupButtons] Leaving Life size, back to scanning.");
        if (lifeSize != null) lifeSize.End();
    }

    // The frame Life size was ended by a Back button (so a 2nd Back listener on the same tap doesn't also go Home).
    public int LifeEndedFrame { get; private set; } = -1;

    void StartLifeSize()
    {
        Transform d = SingleDog;
        if (d == null || lifeSize == null) return;
        string pup = PetUtils.DogNameOf(d, pupNames);
        int i = System.Array.IndexOf(pupNames, pup);
        float h = (i >= 0 && realHeights != null && i < realHeights.Length) ? realHeights[i] : 0f;
        lifeSize.Begin(pup, h);
    }

    // The pup on screen closest to the middle (kept for older scripts).
    public Transform FocusDog()
    {
        if (SingleDog != null) return SingleDog;
        if (arCamera == null || visible.Count == 0) return null;
        Transform best = null;
        float bestDist = float.MaxValue;
        foreach (var dog in visible)
        {
            if (dog == null) continue;
            Vector3 p = PetUtils.TryGetBounds(dog, out Bounds b) ? b.center : dog.position;
            Vector3 vp = arCamera.WorldToViewportPoint(p);
            float dist = (new Vector2(vp.x, vp.y) - new Vector2(0.5f, 0.5f)).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; best = dog; }
        }
        return best;
    }
}
