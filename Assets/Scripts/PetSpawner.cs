using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PetSpawner : MonoBehaviour
{
    public ARTrackedImageManager manager;
    public List<GameObject> pets;
    Dictionary<TrackableId, GameObject> spawned = new Dictionary<TrackableId, GameObject>();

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
            return;
        }
        string name = img.referenceImage.name;
        if (string.IsNullOrEmpty(name)) return; // wait for the name

        Debug.Log("FOUND: " + name);
        string id = name.Split('_')[0];
        var prefab = pets.Find(p => p.name == id);
        if (prefab == null) { Debug.Log("NO PREFAB NAMED " + id); return; }
        spawned[img.trackableId] = Instantiate(prefab, img.transform);
    }
}