using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class LifeSizeViewer : MonoBehaviour
{
    [Header("References (auto-filled if left empty)")]
    public ARRaycastManager raycastManager;
    public ARPlaneManager planeManager;
    public Camera arCamera;
    [Tooltip("Stops scanning cards while Life size is on, so only the life size pup is shown.")]
    public ARTrackedImageManager imageManager;
    public bool pauseCardScanning = true;

    [Header("Dog prefabs (the same 4 prefabs as in PetSpawner)")]
    public GameObject[] dogPrefabs;

    [Tooltip("Set to 180 if the dog shows you its back.")]
    public float extraYRotation = 0f;
    [Tooltip("Hide the floor outlines unless Life size is on.")]
    public bool showPlanesOnlyInLifeSize = true;
    public AudioClip appearSound;

    public bool IsActive { get; private set; }
    public string DogName { get; private set; }
    public bool HasDog => dog != null && dog.activeSelf;
    public event Action<string> onDogAppeared;

    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
    GameObject dog;
    bool placed;
    AudioSource sfx;
    bool pressStartedOnUI;
    Vector2 pressPos;
    int beganFrame;

    void Awake()
    {
        if (raycastManager == null) raycastManager = GetComponent<ARRaycastManager>();
        if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
        if (planeManager == null) planeManager = GetComponent<ARPlaneManager>();
        if (planeManager == null) planeManager = FindAnyObjectByType<ARPlaneManager>();
        if (arCamera == null) arCamera = Camera.main;
        if (imageManager == null) imageManager = GetComponent<ARTrackedImageManager>();
        if (imageManager == null) imageManager = FindAnyObjectByType<ARTrackedImageManager>();

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        if (raycastManager == null) Debug.LogWarning("[LifeSizeViewer] No ARRaycastManager found. Add one to XR Origin.");
        if (planeManager == null) Debug.LogWarning("[LifeSizeViewer] No ARPlaneManager found. Add one to XR Origin.");
    }

    public bool Begin(string dogName, float realHeightMeters)
    {
        End();
        GameObject prefab = FindPrefab(dogName);
        if (prefab == null)
        {
            Debug.LogWarning("[LifeSizeViewer] No prefab called '" + dogName + "' in Dog Prefabs.");
            return false;
        }

        dog = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        dog.name = dogName + " (life size)";
        dog.transform.localScale = prefab.transform.localScale;
        if (realHeightMeters > 0f && PetUtils.TryGetBounds(dog.transform, out Bounds b) && b.size.y > 0.001f)
            dog.transform.localScale *= realHeightMeters / b.size.y;
        dog.SetActive(false);                    
        PetUtils.ExtraDogs.Add(dog.transform);   

        DogName = dogName;
        IsActive = true;
        PauseCards(true);
        placed = false;
        beganFrame = Time.frameCount;
        if (planeManager != null) planeManager.enabled = true;
        return true;
    }

    public void End()
    {
        if (dog != null)
        {
            PetUtils.ExtraDogs.Remove(dog.transform);
            Destroy(dog);
        }
        dog = null;
        placed = false;
        IsActive = false;
        DogName = null;
        PauseCards(false);
    }

    bool cardsPaused;
    readonly List<GameObject> hiddenCards = new List<GameObject>();

    void PauseCards(bool pause)
    {
        if (!pauseCardScanning || imageManager == null || pause == cardsPaused) return;
        cardsPaused = pause;
        if (pause)
        {
            hiddenCards.Clear();
            foreach (var img in imageManager.trackables)
                if (img.gameObject.activeSelf) { img.gameObject.SetActive(false); hiddenCards.Add(img.gameObject); }
            imageManager.enabled = false;
        }
        else
        {
            imageManager.enabled = true;
            foreach (var g in hiddenCards) if (g != null) g.SetActive(true);
            hiddenCards.Clear();
        }
    }

    void OnDisable()
    {
        PauseCards(false);
    }

    void Update()
    {
        if (arCamera == null) arCamera = Camera.main;
        if (showPlanesOnlyInLifeSize) SetPlanesVisible(IsActive);

        bool havePointer = PetUtils.ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up);
        if (havePointer && down)
        {
            pressStartedOnUI = PetUtils.PointerOverUI();
            pressPos = pos;
        }

        if (!IsActive || dog == null || raycastManager == null || arCamera == null) return;

        if (!placed)
        {
            Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (raycastManager.Raycast(centre, hits, TrackableType.PlaneWithinPolygon))
            {
                PutDog(hits[0].pose.position);
                dog.SetActive(true);
                placed = true;
                if (appearSound != null) sfx.PlayOneShot(appearSound);
                onDogAppeared?.Invoke(DogName);
            }
            return;
        }

        if (!havePointer || !up) return;
        if (Time.frameCount <= beganFrame + 1) return;             
        if (pressStartedOnUI || PetUtils.PointerOverUI()) return;   
        if ((pos - pressPos).magnitude > 40f) return;               
        if (PetUtils.ScreenPointHitsDog(arCamera, pos, dog.transform)) return; 

        if (raycastManager.Raycast(pos, hits, TrackableType.PlaneWithinPolygon))
            PutDog(hits[0].pose.position);
    }

    void PutDog(Vector3 position)
    {
        Vector3 toCam = arCamera.transform.position - position;
        toCam.y = 0f;
        Quaternion rot = toCam.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toCam) : Quaternion.identity;
        dog.transform.SetPositionAndRotation(position, rot * Quaternion.Euler(0f, extraYRotation, 0f));
    }

    GameObject FindPrefab(string dogName)
    {
        if (string.IsNullOrEmpty(dogName) || dogPrefabs == null) return null;
        foreach (var p in dogPrefabs)
            if (p != null && p.name.StartsWith(dogName)) return p;
        return null;
    }

    void SetPlanesVisible(bool visible)
    {
        if (planeManager == null) return;
        foreach (var plane in planeManager.trackables)
            if (plane.gameObject.activeSelf != visible) plane.gameObject.SetActive(visible);
    }
}
