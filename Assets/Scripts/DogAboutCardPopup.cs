using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class DogAboutCardPopup : MonoBehaviour
{
    [Header("Drag These 3 Things Only")]
    [SerializeField] private GameObject aboutButton;     // Your AboutButton object under scanner
    [SerializeField] private Image cardPopupImage;       // The UI Image that pops up with the card
    [SerializeField] private Transform petsParent;       // Your "Pets" parent object in the Hierarchy

    [Header("Drag Your 5 Card Sprites Here")]
    [SerializeField] private List<Sprite> cardSprites = new List<Sprite>();

    [Header("Top Progress & 4/4 Banner")]
    [SerializeField] private TMP_Text pupFriendsText;     // Your "Pup friends: 0/4" TMP_Text
    [SerializeField] private GameObject allPupsMetBanner; // Your "All pups met!" banner object
    [SerializeField] private int requiredPups = 4;
    [SerializeField] private bool syncFromDatabaseManager = true;

    private int currentMetCount = 0;

    private void Awake()
    {
        if (aboutButton != null)
        {
            Image img = aboutButton.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;

            AboutTapRelay relay = aboutButton.GetComponent<AboutTapRelay>();
            if (relay == null) relay = aboutButton.AddComponent<AboutTapRelay>();
            relay.OnTapped = ToggleCard;
        }

        if (cardPopupImage != null)
        {
            cardPopupImage.gameObject.SetActive(false);
        }

        if (allPupsMetBanner != null)
        {
            allPupsMetBanner.SetActive(false);
        }

        UpdateProgressUI(0);
    }

    private void OnEnable()
    {
        if (syncFromDatabaseManager)
        {
            DatabaseManager.OnMatchesLoaded += HandleMatchesLoaded;
        }
    }

    private void OnDisable()
    {
        if (syncFromDatabaseManager)
        {
            DatabaseManager.OnMatchesLoaded -= HandleMatchesLoaded;
        }
    }

    private void Update()
    {
        // If the card is open and you switch dogs, update the card automatically
        if (cardPopupImage != null && cardPopupImage.gameObject.activeSelf)
        {
            Sprite matched = FindCardForCurrentDog();
            if (matched != null && cardPopupImage.sprite != matched)
            {
                cardPopupImage.sprite = matched;
                cardPopupImage.preserveAspect = true;
            }
        }
    }

    private void HandleMatchesLoaded(List<PetRecord> pets)
    {
        int count = pets != null ? pets.Count : 0;
        UpdateProgressUI(count);
    }

    public void UpdateProgressUI(int metCount)
    {
        int target = Mathf.Max(1, requiredPups);
        currentMetCount = Mathf.Clamp(metCount, 0, target);

        if (pupFriendsText != null)
        {
            pupFriendsText.text = $"Pup friends: {currentMetCount}/{target}";
        }

        if (allPupsMetBanner != null)
        {
            allPupsMetBanner.SetActive(currentMetCount >= target);
        }
    }

    public void ToggleCard()
    {
        if (cardPopupImage == null) return;

        bool show = !cardPopupImage.gameObject.activeSelf;
        if (show)
        {
            Sprite matched = FindCardForCurrentDog();
            if (matched != null)
            {
                cardPopupImage.sprite = matched;
                cardPopupImage.preserveAspect = true;
            }
        }

        cardPopupImage.gameObject.SetActive(show);
    }

    private Sprite FindCardForCurrentDog()
    {
        // The pup closest to the middle of the screen (PetSpawner puts pups on the cards, not under "Pets").
        PupButtons pupButtons = FindAnyObjectByType<PupButtons>();
        Transform focus = pupButtons != null ? pupButtons.FocusDog() : null;
        if (focus != null)
        {
            string focusName = focus.name.Trim().ToLowerInvariant();
            foreach (Sprite s in cardSprites)
            {
                if (s == null) continue;
                string spriteName = s.name.Trim().ToLowerInvariant();
                if (focusName.Contains(spriteName) || spriteName.Contains(focusName)) return s;
            }
        }

        if (petsParent == null) return cardSprites.Count > 0 ? cardSprites[0] : null;

        for (int i = 0; i < petsParent.childCount; i++)
        {
            Transform dog = petsParent.GetChild(i);
            if (!dog.gameObject.activeInHierarchy) continue;

            string dogName = dog.name.Trim().ToLowerInvariant();
            foreach (Sprite s in cardSprites)
            {
                if (s == null) continue;
                string spriteName = s.name.Trim().ToLowerInvariant();
                if (dogName.Contains(spriteName) || spriteName.Contains(dogName))
                {
                    return s;
                }
            }
        }

        return cardSprites.Count > 0 ? cardSprites[0] : null;
    }
}

public class AboutTapRelay : MonoBehaviour, IPointerClickHandler
{
    public System.Action OnTapped;
    public void OnPointerClick(PointerEventData eventData) => OnTapped?.Invoke();
}