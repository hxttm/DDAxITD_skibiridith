using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public static class PetUtils
{
    public static readonly List<Transform> ExtraDogs = new List<Transform>();

    public static string DogNameOf(Transform t, string[] names)
    {
        if (t == null || names == null) return null;
        foreach (var n in names)
            if (!string.IsNullOrEmpty(n) && t.name.StartsWith(n)) return n;
        return null;
    }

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
        if (!ReadPointer(out Vector2 pos, out _, out _, out _)) return false;
        return PointerOverButton(pos);
    }

    static readonly List<RaycastResult> uiHits = new List<RaycastResult>();

    public static bool PointerOverButton(Vector2 screenPos)
    {
        var es = EventSystem.current;
        if (es == null) return false;
        var data = new PointerEventData(es) { position = screenPos };
        uiHits.Clear();
        es.RaycastAll(data, uiHits);
        foreach (var hit in uiHits)
        {
            if (hit.gameObject == null) continue;
            if (hit.gameObject.GetComponentInParent<Selectable>() != null) return true;
            if (hit.gameObject.GetComponentInParent<IPointerClickHandler>() != null) return true;
        }
        return false;
    }

    public static void FindVisibleDogs(ARTrackedImageManager imageManager, string[] names, Camera cam, List<Transform> result)
    {
        result.Clear();
        if (imageManager == null) return;
        foreach (var image in imageManager.trackables)
        {
            foreach (Transform child in image.transform)
            {
                if (!child.gameObject.activeInHierarchy || DogNameOf(child, names) == null) continue;
                if (cam != null && !OnScreen(cam, child)) continue;
                result.Add(child);
            }
        }
    }

    public static bool OnScreen(Camera cam, Transform dog)
    {
        Vector3 p = TryGetBounds(dog, out Bounds b) ? b.center : dog.position;
        Vector3 vp = cam.WorldToViewportPoint(p);
        return vp.z > 0f && vp.x > -0.05f && vp.x < 1.05f && vp.y > -0.05f && vp.y < 1.05f;
    }
}
