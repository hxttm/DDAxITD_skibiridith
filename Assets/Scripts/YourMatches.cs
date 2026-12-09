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
    [SerializeField] private Transform cardsParent;
    [Tooltip("Optional child object name for the dog portrait Image. Leave blank to auto-detect.")]
    [SerializeField] private string portraitChildName = "";
    [SerializeField] private Sprite defaultDogSprite;
    [SerializeField] private List<DogMatchArt> dogArtList = new List<DogMatchArt>();
    [Tooltip("Last line on every card before confirmation (leave empty for none).")]
    [SerializeField] private string extraLine = "Tap to select your pup";

    private List<PetRecord> currentPetList = new List<PetRecord>();
    private List<PetRecord> allScannedPets = new List<PetRecord>();
    private List<Vector2> slotPositions;

    private static readonly string[] PupNames = { "Bao", "Lucky", "Pico", "Rex" };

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

    public void Rerender()
    {
        RenderMatches(allScannedPets);
    }

    public void RenderMatches(List<PetRecord> pets)
    {
        allScannedPets = pets ?? new List<PetRecord>();

        int friendCount = AppFlow.Instance != null
            ? AppFlow.Instance.FriendCount
            : (dbManager != null ? dbManager.PupFriendCount : allScannedPets.Count);

        string confirmedPet = dbManager != null ? dbManager.SelectedPetName : null;
        bool showOnlyConfirmedPet = friendCount >= maxMatches && !string.IsNullOrWhiteSpace(confirmedPet);

        currentPetList = new List<PetRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (showOnlyConfirmedPet)
        {
            string cleanSelected = FormatProperName(confirmedPet);
            currentPetList.Add(new PetRecord(cleanSelected.ToLowerInvariant(), "", cleanSelected));
        }
        else
        {
            foreach (var pet in allScannedPets)
            {
                if (pet == null) continue;
                string rawName = string.IsNullOrWhiteSpace(pet.nickname) ? pet.petId : pet.nickname;
                bool friend = AppFlow.Instance == null
                    || AppFlow.Instance.IsFriend(pet.nickname) || AppFlow.Instance.IsFriend(pet.petId);

                if (friend && !string.IsNullOrWhiteSpace(rawName))
                {
                    string cleanName = FormatProperName(rawName);
                    if (seen.Add(cleanName))
                    {
                        currentPetList.Add(new PetRecord(cleanName.ToLowerInvariant(), "", cleanName, pet.status));
                    }
                }
            }

            if (currentPetList.Count == 0 && AppFlow.Instance != null && AppFlow.Instance.FriendOrder.Count > 0)
            {
                foreach (var f in AppFlow.Instance.FriendOrder)
                {
                    string cleanName = FormatProperName(f);
                    if (seen.Add(cleanName))
                    {
                        bool interacted = AppFlow.Instance.IsInteractedFully(cleanName);
                        currentPetList.Add(new PetRecord(
                            cleanName.ToLowerInvariant(),
                            "",
                            cleanName,
                            interacted ? "Interacted Fully" : "Not Interacted Fully"
                        ));
                    }
                }
            }
        }

        int effectiveMax = Mathf.Max(1, maxMatches);
        int displayCount = Mathf.Clamp(friendCount, 0, effectiveMax);
        bool hasAnyMatches = currentPetList.Count > 0;

        if (matchCountText != null)
        {
            matchCountText.text = FormatMatchCount(displayCount, effectiveMax);
        }

        if (emptyMatchesPanel != null) emptyMatchesPanel.SetActive(!hasAnyMatches);
        if (populatedMatchesPanel != null) populatedMatchesPanel.SetActive(hasAnyMatches);

        if (cardsParent == null) return;

        if (CardsNamedByPup())
        {
            if (slotPositions == null)
            {
                slotPositions = new List<Vector2>();
                for (int i = 0; i < cardsParent.childCount; i++)
                    if (cardsParent.GetChild(i) is RectTransform r) slotPositions.Add(r.anchoredPosition);
                slotPositions.Sort((a, b) => b.y.CompareTo(a.y));
            }

            var order = new List<string>();
            if (showOnlyConfirmedPet)
            {
                string p = PupOf(confirmedPet) ?? FormatProperName(confirmedPet);
                order.Add(p);
            }
            else
            {
                if (AppFlow.Instance != null)
                    foreach (var f in AppFlow.Instance.FriendOrder) if (!order.Contains(f)) order.Add(f);
                foreach (var pet in currentPetList)
                {
                    string p = PupOf(pet.nickname) ?? PupOf(pet.petId);
                    if (p != null && !order.Contains(p)) order.Add(p);
                }
                order.RemoveAll(p => !currentPetList.Exists(pet => SamePup(p, pet.nickname) || SamePup(p, pet.petId)));
            }

            var cards = new List<Transform>();
            for (int i = 0; i < cardsParent.childCount; i++) cards.Add(cardsParent.GetChild(i));
            foreach (var card in cards)
            {
                string cardPup = PupOf(card.name);
                int k = order.IndexOf(cardPup);
                card.gameObject.SetActive(k >= 0);
                if (k < 0) continue;

                card.SetSiblingIndex(Mathf.Min(k, cardsParent.childCount - 1));
                if (card is RectTransform rt && k < slotPositions.Count) rt.anchoredPosition = slotPositions[k];

                if (showOnlyConfirmedPet && cardPup != null)
                {
                    TMP_Text cardText = card.GetComponentInChildren<TMP_Text>(true);
                    if (cardText != null) cardText.text = $"<b>{cardPup}</b>";
                }
            }
            return;
        }

        int slotCount = cardsParent.childCount;
        for (int i = 0; i < slotCount; i++)
        {
            Transform cardSlot = cardsParent.GetChild(i);
            if (cardSlot == null) continue;

            if (i < currentPetList.Count)
            {
                PetRecord pet = currentPetList[i];
                cardSlot.gameObject.SetActive(true);

                string displayName = string.IsNullOrWhiteSpace(pet.nickname) ? pet.petId : FormatProperName(pet.nickname);

                TMP_Text infoText = cardSlot.GetComponentInChildren<TMP_Text>(true);
                if (infoText != null)
                {
                    if (showOnlyConfirmedPet)
                    {
                        infoText.text = $"<b>{displayName}</b>";
                    }
                    else
                    {
                        bool interacted = AppFlow.Instance != null && AppFlow.Instance.IsInteractedFully(displayName);
                        string interactionLabel = interacted ? "Interacted Fully: Yes" : "Interacted Fully: No";
                        infoText.text =
                            $"<b>{displayName}</b>\n" +
                            $"{interactionLabel}" +
                            (string.IsNullOrWhiteSpace(extraLine) ? "" : "\n" + extraLine);
                    }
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

    private bool CardsNamedByPup()
    {
        if (cardsParent == null || cardsParent.childCount == 0) return false;
        for (int i = 0; i < cardsParent.childCount; i++)
            if (PupOf(cardsParent.GetChild(i).name) == null) return false;
        return true;
    }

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

    private static string FormatProperName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        return char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
    }

    private string FormatMatchCount(int current, int total)
    {
        string format = string.IsNullOrWhiteSpace(matchCountFormat)
            ? "Pups you've met: {0}/{1}"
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