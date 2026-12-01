using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PetSpawner : MonoBehaviour
{
    public ARTrackedImageManager manager;
    public List<GameObject> pets; // prefabs named bao, rex...
    Dictionary<TrackableId, GameObject> spawned = new();

    void OnEnable()  => manager.trackablesChanged.AddListener(OnChanged);
    void OnDisable() => manager.trackablesChanged.RemoveListener(OnChanged);

    void OnChanged(ARTrackablesChangedEventArgs<ARTrackedImage> e)
    {
        foreach (var img in e.added)
        {
            string id = img.referenceImage.name.Split('_')[0]; // bao_2 -> bao
            var prefab = pets.Find(p => p.name == id);
            if (prefab == null) continue;
            spawned[img.trackableId] = Instantiate(prefab, img.transform);
        }
        foreach (var img in e.updated)
            if (spawned.TryGetValue(img.trackableId, out var pet))
                pet.SetActive(img.trackingState == UnityEngine.XR.ARSubsystems.TrackingState.Tracking);
    }
}