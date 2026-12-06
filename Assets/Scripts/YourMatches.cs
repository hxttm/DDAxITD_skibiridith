using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class DogMatchArt
{
    public string matchKey;
    public Sprite dogSprite;
}

public class YourMatches : MonoBehaviour
{
    [Header("Link to DatabaseManager")]
    [SerializeField] private DatabaseManager dbManager;

    [Header("State Panels")]
    [SerializeField] private GameObject emptyMatchesPanel;
    [SerializeField] private GameObject populatedMatchesPanel;

    [Header("Existing Image Slots")]
    [SerializeField] private Transform cardsParent; // Parent containing existing Image objects
    [SerializeField] private Sprite defaultDogSprite;
    [SerializeField] private List<DogMatchArt> dogArtList = new List<DogMatchArt>();

    private List<PetRecord> currentPetList = new List<PetRecord>();

    private void Awake()
    {
        if (dbManager == null)
        {
            dbManager = DatabaseManager.Instance != null
                ? DatabaseManager.Instance
                : FindAnyObjectByType<DatabaseManager>();
        }
    }

    private void OnEnable()
    {
        DatabaseManager.OnMatchesLoaded += RenderMatches;
        RenderMatches(currentPetList);
        RequestLatestMatches();
    }

    private void OnDisable()
    {
        DatabaseManager.OnMatchesLoaded -= RenderMatches;
    }

    public void RequestLatestMatches()
    {
        if (dbManager == null)
        {
            dbManager = DatabaseManager.Instance != null
                ? DatabaseManager.Instance
                : FindAnyObjectByType<DatabaseManager>();
        }

        if (dbManager != null)
        {
            dbManager.RefreshCurrentUserMatches();
        }
    }

    public void RenderMatches(List<PetRecord> pets)
    {
        currentPetList = pets ?? new List<PetRecord>();
        bool hasAnyMatches = currentPetList.Count > 0;

        if (emptyMatchesPanel != null) emptyMatchesPanel.SetActive(!hasAnyMatches);
        if (populatedMatchesPanel != null) populatedMatchesPanel.SetActive(hasAnyMatches);

        if (cardsParent == null) return;

        Image[] slotImages = cardsParent.GetComponentsInChildren<Image>(true);

        for (int i = 0; i < slotImages.Length; i++)
        {
            Image slot = slotImages[i];
            if (slot == null || slot.transform == cardsParent) continue;

            if (i < currentPetList.Count)
            {
                slot.gameObject.SetActive(true);
                slot.sprite = FindSpriteForPet(currentPetList[i]);
                slot.preserveAspect = true;
            }
            else
            {
                slot.gameObject.SetActive(false);
            }
        }
    }

    private Sprite FindSpriteForPet(PetRecord pet)
    {
        if (pet == null) return defaultDogSprite;

        string id = (pet.petId ?? "").Trim().ToLowerInvariant();
        string breed = (pet.breed ?? "").Trim().ToLowerInvariant();
        string nickname = (pet.nickname ?? "").Trim().ToLowerInvariant();

        foreach (DogMatchArt item in dogArtList)
        {
            string key = (item.matchKey ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(key) || item.dogSprite == null) continue;

            if (key == id || key == breed || key == nickname ||
                (!string.IsNullOrEmpty(breed) && breed.Contains(key)) ||
                (!string.IsNullOrEmpty(id) && id.Contains(key)) ||
                (!string.IsNullOrEmpty(nickname) && nickname.Contains(key)))
            {
                return item.dogSprite;
            }
        }

        return defaultDogSprite;
    }
}