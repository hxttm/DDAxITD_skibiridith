using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PetSpawner : MonoBehaviour
{
    public ARTrackedImageManager manager;
    public List<GameObject> pets;

    [Header("Aware of each other")]
    public float awareDistance = 1.2f;
    public float markHeight = 0.5f;   // only used if a dog has no model
    public float wiggleSpeed = 12f;
    public float wiggleAngle = 15f;
    public float turnBackSpeed = 5f;

    [Header("Heart")]
    public Sprite heartIcon;          // optional picture; empty = pink ♥ text
    public float heartPictureSize = 0.15f;
    public float beatSpeed = 6f;
    public float beatSize = 0.25f;
    public float heartGap = 0.05f;    // space between head and heart

    Dictionary<TrackableId, GameObject> spawned = new Dictionary<TrackableId, GameObject>();
    Dictionary<GameObject, GameObject> marks = new Dictionary<GameObject, GameObject>();
    Dictionary<GameObject, Quaternion> rest = new Dictionary<GameObject, Quaternion>();
    Dictionary<GameObject, Vector3> markBase = new Dictionary<GameObject, Vector3>();
    HashSet<string> recordedIds = new HashSet<string>();

    void OnEnable()
    {
        Debug.Log("SPAWNER READY, library: " + manager.referenceLibrary);
        manager.trackablesChanged.AddListener(OnChanged);
    }

    void OnDisable() { manager.trackablesChanged.RemoveListener(OnChanged); }

    void OnChanged(ARTrackablesChangedEventArgs<ARTrackedImage> e)
    {
        foreach (var img in e.added)   TrySpawn(img);
        foreach (var img in e.updated) TrySpawn(img);
    }

    void TrySpawn(ARTrackedImage img)
    {
        if (spawned.TryGetValue(img.trackableId, out var pet))
        {
            pet.SetActive(img.trackingState == TrackingState.Tracking);
            if (img.trackingState == TrackingState.Tracking)
            {
                string existingName = img.referenceImage.name;
                if (!string.IsNullOrEmpty(existingName))
                {
                    TryRecordSeenPuppy(existingName.Split('_')[0], pet.name);
                }
            }
            return;
        }
        string name = img.referenceImage.name;
        if (string.IsNullOrEmpty(name)) return; // wait for the name

        Debug.Log("FOUND: " + name);
        string id = name.Split('_')[0];
        var prefab = pets.Find(p => p.name == id);
        if (prefab == null) { Debug.Log("NO PREFAB NAMED " + id); return; }

        var newPet = Instantiate(prefab, img.transform);
        newPet.transform.localPosition = prefab.transform.localPosition;
        newPet.transform.localRotation = prefab.transform.localRotation;
        newPet.transform.localScale    = prefab.transform.localScale;
        spawned[img.trackableId] = newPet;

        TryRecordSeenPuppy(id, prefab.name);
    }

    void TryRecordSeenPuppy(string rawId, string fallbackNickname)
    {
        string cleanId = (rawId ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(cleanId) || recordedIds.Contains(cleanId)) return;

        recordedIds.Add(cleanId);
        DatabaseManager.Instance?.RecordSeenPuppy(
            trackedKey: cleanId,
            nickname: fallbackNickname
        );
    }

    void LateUpdate()
    {
        var list = new List<GameObject>(spawned.Values);
        var near = new HashSet<GameObject>();

        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                var a = list[i]; var b = list[j];
                if (!a.activeSelf || !b.activeSelf) continue;
                if (Vector3.Distance(a.transform.position, b.transform.position) > awareDistance) continue;
                near.Add(a); near.Add(b);
                Face(a, b.transform.position);
                Face(b, a.transform.position);
            }

        foreach (var pet in list)
        {
            if (!pet.activeSelf) continue;   // card not in view
            var mark = GetMark(pet);
            bool isNear = near.Contains(pet);
            mark.SetActive(isNear);

            if (isNear)
            {
                float beat = 1f + Mathf.Abs(Mathf.Sin(Time.time * beatSpeed)) * beatSize;
                mark.transform.localScale = markBase[pet] * beat;
            }
            if (Camera.main != null) mark.transform.rotation = Camera.main.transform.rotation;

            if (!isNear)
            {
                Transform body = Body(pet);
                body.localRotation = Quaternion.Slerp(body.localRotation, rest[pet], turnBackSpeed * Time.deltaTime);
            }
        }
    }

    Transform Body(GameObject pet)
    {
        if (!rest.ContainsKey(pet)) rest[pet] = pet.transform.localRotation; // your 0,180,0
        return pet.transform;
    }

    void Face(GameObject pet, Vector3 target)
    {
        Transform body = Body(pet);
        Vector3 up = pet.transform.parent != null ? pet.transform.parent.up : Vector3.up;
        Vector3 dir = Vector3.ProjectOnPlane(target - body.position, up);
        if (dir.sqrMagnitude < 0.0001f) return;
        float wiggle = Mathf.Sin(Time.time * wiggleSpeed) * wiggleAngle;
        body.rotation = Quaternion.LookRotation(dir, up) * Quaternion.Euler(0, wiggle, 0);
    }

    GameObject GetMark(GameObject pet)
    {
        if (marks.TryGetValue(pet, out var m)) return m;

        // find the top of this dog's model
        var rends = pet.GetComponentsInChildren<Renderer>();

        m = new GameObject("Heart");
        m.transform.SetParent(pet.transform, false);

        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            m.transform.position = new Vector3(b.center.x, b.max.y + heartGap, b.center.z);
        }
        else m.transform.localPosition = Vector3.up * markHeight;

        if (heartIcon != null)
        {
            var sr = m.AddComponent<SpriteRenderer>();
            sr.sprite = heartIcon;
            m.transform.localScale = Vector3.one * heartPictureSize;
        }
        else
        {
            var t = m.AddComponent<TextMesh>();
            t.text = "♥";
            t.fontSize = 64;
            t.characterSize = 0.02f;
            t.anchor = TextAnchor.MiddleCenter;
            t.color = new Color(1f, 0.4f, 0.7f);
        }

        markBase[pet] = m.transform.localScale;
        marks[pet] = m;
        return m;
    }
}