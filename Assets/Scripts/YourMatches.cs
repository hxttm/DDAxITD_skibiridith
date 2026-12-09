using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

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

    [Header("Match Counter UI")]
    [SerializeField] private TMP_Text matchCountText;
    [SerializeField] private string matchCountFormat = "Pups you've met: {0}/{1}";
    [SerializeField] private int maxMatches = 4;

    [Header("Existing Card Slots")]
    [SerializeField] private Transform cardsParent; // Parent containing existing card objects (each with TMP_Text + Image)
    [Tooltip("Optional child object name for the dog portrait Image. Leave blank to auto-detect.")]
    [SerializeField] private string portraitChildName = "";
    [SerializeField] private Sprite defaultDogSprite;
    [SerializeField] private List<DogMatchArt> dogArtList = new List<DogMatchArt>();
    [Tooltip("Last line on every card (leave empty for none).")]
    [SerializeField] private string extraLine = "Please collect at Pawsibly Yours within a week";

    private List<PetRecord> currentPetList = new List<PetRecord>();

    // Used by AppFlow to put Adopt buttons on the cards.
    public Transform cardsParentTransform => cardsParent;
    public IReadOnlyList<PetRecord> CurrentPets => currentPetList;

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

    private List<PetRecord> allScannedPets = new List<PetRecord>();

    // Shows the list again (AppFlow calls this when your pup friends change).
    public void Rerender()
    {
        RenderMatches(allScannedPets);
    }

    public void RenderMatches(List<PetRecord> pets)
    {
        allScannedPets = pets ?? new List<PetRecord>();

        // Only the pups you've PLAYED with (your pup friends), not every pup the camera scanned.
        // (In the XR Simulation room all 4 cards get scanned at once, so they all showed up.)
        currentPetList = new List<PetRecord>();
        var seen = new HashSet<string>();
        foreach (var pet in allScannedPets)
        {
            if (pet == null) continue;
            string name = string.IsNullOrWhiteSpace(pet.nickname) ? pet.petId : pet.nickname;
            bool friend = AppFlow.Instance == null
                || AppFlow.Instance.IsFriend(pet.nickname) || AppFlow.Instance.IsFriend(pet.petId);
            if (friend && seen.Add((name ?? "").Trim().ToLowerInvariant())) currentPetList.Add(pet);
        }
        int matchCount = currentPetList.Count;
        int effectiveMax = Mathf.Max(1, maxMatches);
        bool hasAnyMatches = matchCount > 0;

        if (matchCountText != null)
        {
            matchCountText.text = FormatMatchCount(matchCount, effectiveMax);
        }

        if (emptyMatchesPanel != null) emptyMatchesPanel.SetActive(!hasAnyMatches);
        if (populatedMatchesPanel != null) populatedMatchesPanel.SetActive(hasAnyMatches);

        if (cardsParent == null) return;

        // Cards named after the pups (Bao, Lucky, Rex, Pico): show the card of each pup friend,
        // and leave the card's own design (text + picture) as it is.
        if (CardsNamedByPup())
        {
            // remember the card spots, top to bottom (only once)
            if (slotPositions == null)
            {
                slotPositions = new List<Vector2>();
                for (int i = 0; i < cardsParent.childCount; i++)
                    if (cardsParent.GetChild(i) is RectTransform r) slotPositions.Add(r.anchoredPosition);
                slotPositions.Sort((a, b) => b.y.CompareTo(a.y));
            }

            // which pups to show, in the order you played with them
            var order = new List<string>();
            if (AppFlow.Instance != null)
                foreach (var f in AppFlow.Instance.FriendOrder) if (!order.Contains(f)) order.Add(f);
            foreach (var pet in currentPetList)
            {
                string p = PupOf(pet.nickname) ?? PupOf(pet.petId);
                if (p != null && !order.Contains(p)) order.Add(p);
            }
            order.RemoveAll(p => !currentPetList.Exists(pet => SamePup(p, pet.nickname) || SamePup(p, pet.petId)));

            var cards = new List<Transform>();
            for (int i = 0; i < cardsParent.childCount; i++) cards.Add(cardsParent.GetChild(i));
            foreach (var card in cards)
            {
                int k = order.IndexOf(PupOf(card.name));
                card.gameObject.SetActive(k >= 0);
                if (k < 0) continue;
                card.SetSiblingIndex(Mathf.Min(k, cardsParent.childCount - 1));
                if (card is RectTransform rt && k < slotPositions.Count) rt.anchoredPosition = slotPositions[k];
            }
            return;
        }

        int slotCount = cardsParent.childCount;
        for (int i = 0; i < slotCount; i++)
        {
            Transform cardSlot = cardsParent.GetChild(i);
            if (cardSlot == null) continue;

            if (i < matchCount)
            {
                PetRecord pet = currentPetList[i];
                cardSlot.gameObject.SetActive(true);

                TMP_Text infoText = cardSlot.GetComponentInChildren<TMP_Text>(true);
                if (infoText != null)
                {
                    string displayName = string.IsNullOrWhiteSpace(pet.nickname) ? pet.petId : pet.nickname;
                    string displayBreed = string.IsNullOrWhiteSpace(pet.breed) ? "Unknown" : pet.breed;
                    string displayStatus = string.IsNullOrWhiteSpace(pet.status) ? "Fully Vaccinated" : pet.status;
                    string displayBirthday = string.IsNullOrWhiteSpace(pet.birthday) ? "N/A" : pet.birthday;
                    string displayTemperament = string.IsNullOrWhiteSpace(pet.temperament) ? "Friendly" : pet.temperament;

                    infoText.text =
                        $"<b>Name: {displayName}</b>\n" +
                        $"Breed: {displayBreed}\n" +
                        $"Status: {displayStatus}\n" +
                        $"Birthday: {displayBirthday}\n" +
                        $"Temperament: {displayTemperament}" +
                        (string.IsNullOrWhiteSpace(extraLine) ? "" : "\n" + extraLine);
                }

                Image portraitImage = FindPortraitImage(cardSlot, infoText);
                if (portraitImage != null)
                {
                    portraitImage.sprite = FindSpriteForPet(pet);
                    portraitImage.preserveAspect = true;
                }
            }
            else
            {
                cardSlot.gameObject.SetActive(false);
            }
        }
    }

    private List<Vector2> slotPositions;

    private static readonly string[] PupNames = { "Bao", "Lucky", "Pico", "Rex" };

    private bool CardsNamedByPup()
    {
        if (cardsParent == null || cardsParent.childCount == 0) return false;
        for (int i = 0; i < cardsParent.childCount; i++)
            if (PupOf(cardsParent.GetChild(i).name) == null) return false;
        return true;
    }

    // "Lucky", "Lucky card", "lucky" -> "Lucky"
    public static string PupOf(string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return null;
        foreach (var n in PupNames)
            if (objectName.Trim().StartsWith(n, StringComparison.OrdinalIgnoreCase)) return n;
        return null;
    }

    private static bool SamePup(string cardName, string petName)
    {
        string a = PupOf(cardName), b = PupOf(petName);
        return a != null && a == b;
    }

    private string FormatMatchCount(int current, int total)
    {
        string format = string.IsNullOrWhiteSpace(matchCountFormat)
            ? "Number of matches: {0}/{1}"
            : matchCountFormat;

        try
        {
            return string.Format(format, current, total);
        }
        catch (FormatException)
        {
            return $"{format} ({current}/{total})";
        }
    }

    private Image FindPortraitImage(Transform cardSlot, TMP_Text infoText)
    {
        if (!string.IsNullOrWhiteSpace(portraitChildName))
        {
            Transform[] children = cardSlot.GetComponentsInChildren<Transform>(true);
            foreach (Transform child in children)
            {
                if (child == null || child == cardSlot) continue;
                if (string.Equals(child.name, portraitChildName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    Image namedImage = child.GetComponent<Image>();
                    if (namedImage != null) return namedImage;
                }
            }
        }

        Image[] images = cardSlot.GetComponentsInChildren<Image>(true);
        foreach (Image img in images)
        {
            if (img == null || img.transform == cardSlot) continue;
            if (infoText != null && img.transform == infoText.transform) continue;
            return img;
        }
        return null;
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