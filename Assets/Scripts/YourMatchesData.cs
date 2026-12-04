using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class YourMatchesData : MonoBehaviour
{
    [Serializable]
    public struct DogSpriteEntry
    {
        public string key;     // Matches petId or breed (e.g., "corgi", "shiba", "pomeranian", "singapore_special")
        public Sprite sprite;
    }

    [Header("Database Reference")]
    public DatabaseManager databaseManager;

    [Header("Your Matches Cards")]
    public GameObject noMatchesCard;          // Drag NoMatchesYET here
    public GameObject yayMatchesCard;         // Drag YayMatches here

    [Header("Dog Image Grid")]
    public Transform matchesContainer;       // Parent with LayoutGroup inside YayMatches
    public GameObject matchImagePrefab;      // Prefab/UI object with an Image component
    public Sprite fallbackDogSprite;         // Default dog image if no specific match key fits
    public List<DogSpriteEntry> dogSprites = new List<DogSpriteEntry>();

    private List<PetRecord> latestMatches = new List<PetRecord>();
    private readonly List<GameObject> spawnedCards = new List<GameObject>();

    void Awake()
    {
        if (databaseManager == null)
        {
            databaseManager = FindAnyObjectByType<DatabaseManager>();
        }

        DatabaseManager.OnMatchesLoaded += HandleMatchesLoaded;
    }

    void OnEnable()
    {
        HandleMatchesLoaded(latestMatches);
        RefreshMatches();
    }

    void OnDestroy()
    {
        DatabaseManager.OnMatchesLoaded -= HandleMatchesLoaded;
    }

    public void RefreshMatches()
    {
        if (databaseManager == null) return;

        // Replace "LoadUserMatches" if your DatabaseManager uses a different method name
        databaseManager.SendMessage("LoadUserMatches", SendMessageOptions.DontRequireReceiver);
    }

    private void HandleMatchesLoaded(List<PetRecord> matches)
    {
        latestMatches = matches ?? new List<PetRecord>();
        bool hasMatches = latestMatches.Count > 0;

        if (noMatchesCard != null) noMatchesCard.SetActive(!hasMatches);
        if (yayMatchesCard != null) yayMatchesCard.SetActive(hasMatches);

        ClearSpawnedCards();

        if (!hasMatches) return;

        if (matchesContainer == null || matchImagePrefab == null)
        {
            Debug.LogWarning("YourMatchesData: Assign Matches Container and Match Image Prefab.");
            return;
        }

        foreach (PetRecord pet in latestMatches)
        {
            GameObject card = Instantiate(matchImagePrefab, matchesContainer);
            card.SetActive(true);
            spawnedCards.Add(card);

            Image img = card.GetComponentInChildren<Image>();
            if (img != null)
            {
                img.sprite = ResolveSprite(pet);
                img.preserveAspect = true;
            }
        }
    }

    private Sprite ResolveSprite(PetRecord pet)
    {
        if (pet != null)
        {
            string idKey = (pet.petId ?? "").Trim().ToLowerInvariant();
            string breedKey = (pet.breed ?? "").Trim().ToLowerInvariant();

            foreach (DogSpriteEntry entry in dogSprites)
            {
                string entryKey = (entry.key ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(entryKey) || entry.sprite == null) continue;

                if (entryKey == idKey || entryKey == breedKey ||
                    (!string.IsNullOrEmpty(breedKey) && breedKey.Contains(entryKey)) ||
                    (!string.IsNullOrEmpty(idKey) && idKey.Contains(entryKey)))
                {
                    return entry.sprite;
                }
            }
        }

        return fallbackDogSprite;
    }

    private void ClearSpawnedCards()
    {
        foreach (GameObject card in spawnedCards)
        {
            if (card != null) Destroy(card);
        }
        spawnedCards.Clear();
    }
}