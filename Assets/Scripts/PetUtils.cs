using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.ARFoundation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// PetUtils
// Small helpers shared by AppFlow, PupButtons, LifeSizeViewer, DogPlaytime and PetInteractions.
// You don't add this to any GameObject. Just keep it in Assets/Scripts.
public static class PetUtils
{
    // Dogs that are NOT standing on a card (the Life size dog).
    public static readonly List<Transform> ExtraDogs = new List<Transform>();

    // Returns "Bao" for an object called "Bao", "Bao(Clone)", "Bao (copy)" or "Bao (home)".
    public static string DogNameOf(Transform t, string[] names)
    {
        if (t == null || names == null) return null;
        foreach (var n in names)
            if (!string.IsNullOrEmpty(n) && t.name.StartsWith(n)) return n;
        return null;
    }

    // Fills "result" with every visible dog: dogs on cards plus dogs on the floor.
    public static void FindDogs(ARTrackedImageManager imageManager, string[] names, List<Transform> result)
    {
        result.Clear();
        if (imageManager != null)
        {
            foreach (var image in imageManager.trackables)
            {
                foreach (Transform child in image.transform)
                {
                    if (child.gameObject.activeInHierarchy && DogNameOf(child, names) != null)
                        result.Add(child);
                }
            }
        }

        ExtraDogs.RemoveAll(d => d == null);
        foreach (var d in ExtraDogs)
            if (d.gameObject.activeInHierarchy && !result.Contains(d)) result.Add(d);
    }

    public static bool TryGetBounds(Transform dog, out Bounds bounds)
    {
        bounds = new Bounds();
        bool found = false;
        foreach (var r in dog.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            if (r is SpriteRenderer || r.GetComponent<TextMesh>() != null) continue; // skip hearts
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return found;
    }

    // True if a screen tap at screenPos lands on this dog.
    public static bool ScreenPointHitsDog(Camera cam, Vector2 screenPos, Transform dog)
    {
        if (cam == null || dog == null || !TryGetBounds(dog, out Bounds b)) return false;
        b.Expand(b.size.magnitude * 0.2f);
        return b.IntersectRay(cam.ScreenPointToRay(screenPos));
    }

    public static bool ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up)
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

    public static bool PointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
