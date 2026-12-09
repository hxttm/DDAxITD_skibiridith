using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// DogAboutCardPopup
// The About button and the pup's description card on the scanning page.
//   - The About button shows only when exactly 1 pup is on screen (and the card is closed).
//   - Press About -> the card of THAT pup pops up (and the About button hides).
//   - Tap the card -> it closes and the About button comes back.
//   - If the pup on screen changes (another card, a 2nd pup, or no pup), the old card closes
//     and the About button comes back for the new pup.
// Put this on XR Origin or AppFlow (NOT on the About button or the card itself).
// Needs PupButtons on XR Origin.
public class DogAboutCardPopup : MonoBehaviour
{
    [Header("Drag These 2 Things")]
    [SerializeField] private GameObject aboutButton;     // The small "About" button only
    [SerializeField] private Image cardPopupImage;       // The UI Image that shows the pup's card

    [Tooltip("Not used any more (pups are found through PupButtons). Safe to leave as it is.")]
    [SerializeField] private Transform petsParent;

    [Header("Card sprites: each sprite's name must contain the pup's name (e.g. 'Rex card')")]
    [SerializeField] private List<Sprite> cardSprites = new List<Sprite>();

    [SerializeField] private bool tapCardToClose = true;

    private string openFor;           // pup whose card is showing
    private int lastToggleFrame = -1;
    private CanvasGroup aboutGroup;
    private bool aboutShown = true;

    private void Awake()
    {
        if (aboutButton != null)
        {
            // Hide the About button with a CanvasGroup instead of turning it off,
            // so this keeps working even if the script was put on the button by mistake.
            aboutGroup = aboutButton.GetComponent<CanvasGroup>();
            if (aboutGroup == null) aboutGroup = aboutButton.AddComponent<CanvasGroup>();

            Button btn = aboutButton.GetComponent<Button>();
            if (btn != null) btn.onClick.AddListener(Open);
            else AddTap(aboutButton, Open);

            Image img = aboutButton.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
        }
        else Debug.LogWarning("[DogAboutCardPopup] About Button slot is empty.");

        if (cardPopupImage != null)
        {
            if (tapCardToClose)
            {
                cardPopupImage.raycastTarget = true;
                AddTap(cardPopupImage.gameObject, () => { if (lastToggleFrame != Time.frameCount) { lastToggleFrame = Time.frameCount; Close(); } });
            }
            cardPopupImage.gameObject.SetActive(false);
        }
        else Debug.LogWarning("[DogAboutCardPopup] Card Popup Image slot is empty.");

        Debug.Log("[DogAboutCardPopup] Ready on " + name + ". About = " + (aboutButton != null ? aboutButton.name : "NONE") +
                  ", card = " + (cardPopupImage != null ? cardPopupImage.name : "NONE") + ", " + cardSprites.Count + " card sprites.");

        if (cardPopupImage != null && aboutButton != null && cardPopupImage.transform.IsChildOf(aboutButton.transform))
            Debug.LogWarning("[DogAboutCardPopup] The card is inside the About button. Drag it out so it's a sibling of AboutButton, or it hides with the button.");
    }

    private static void AddTap(GameObject go, System.Action action)
    {
        AboutTapRelay relay = go.GetComponent<AboutTapRelay>();
        if (relay == null) relay = go.AddComponent<AboutTapRelay>();
        relay.OnTapped = action;
    }

    private void Update()
    {
        PupButtons pups = PupButtons.Instance;
        string current = (pups != null && !pups.InLifeSize) ? pups.SingleDogName : null;
        bool scanning = AppFlow.Instance == null || AppFlow.Instance.IsScanning;
        if (!scanning) current = null;

        bool cardOpen = cardPopupImage != null && cardPopupImage.gameObject.activeSelf;

        // the pup changed (or left, or a 2nd pup came) -> close the old card
        if (cardOpen && current != openFor) { Close(); cardOpen = false; }

        SetAboutVisible(current != null && !cardOpen);

        // Backup tap check: works even if something invisible lies on top of the About button / card.
        if (PetUtils.ReadPointer(out Vector2 pos, out bool down, out _, out bool up))
        {
            if (down) pressStart = pos;
            if (up && (pos - pressStart).magnitude < 40f)
            {
                if (aboutShown && aboutButton != null && Hit(aboutButton.transform as RectTransform, pos)) Open();
                else if (cardOpen && tapCardToClose && Hit(cardPopupImage.rectTransform, pos)) { if (lastToggleFrame != Time.frameCount) { lastToggleFrame = Time.frameCount; Close(); } }
            }
        }
    }

    private Vector2 pressStart;
    private bool warnedHidden;

    // Keep the card open while it's meant to be open, even if an old OnClick
    // (e.g. AdopteeCardController's toggle) switches it off again.
    private void LateUpdate()
    {
        if (openFor == null || cardPopupImage == null) return;
        if (!cardPopupImage.gameObject.activeSelf) cardPopupImage.gameObject.SetActive(true);
        if (!cardPopupImage.gameObject.activeInHierarchy && !warnedHidden)
        {
            warnedHidden = true;
            Transform p = cardPopupImage.transform.parent;
            while (p != null && p.gameObject.activeSelf) p = p.parent;
            Debug.LogWarning("[DogAboutCardPopup] The card is on, but it's inside '" + (p != null ? p.name : "?") +
                             "', which is switched off. Drag 'card pop up' out of it (e.g. straight under scanner).");
        }
    }

    private static bool Hit(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null) return false;
        Canvas c = rt.GetComponentInParent<Canvas>();
        Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? c.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam);
    }

    private void SetAboutVisible(bool on)
    {
        if (aboutGroup == null || aboutShown == on) return;
        aboutShown = on;
        aboutGroup.alpha = on ? 1f : 0f;
        aboutGroup.interactable = on;
        aboutGroup.blocksRaycasts = on;
    }

    public void Open()
    {
        if (cardPopupImage == null || lastToggleFrame == Time.frameCount) return;
        lastToggleFrame = Time.frameCount;

        PupButtons pups = PupButtons.Instance;
        string pup = pups != null ? pups.SingleDogName : null;
        Debug.Log("[DogAboutCardPopup] About pressed. Pup on screen: " + (pup ?? "none (or more than 1)"));
        if (pup == null) return;

        Sprite card = FindCard(pup);
        if (card == null)
        {
            Debug.LogWarning("[DogAboutCardPopup] No card sprite with '" + pup + "' in its name. Check Card Sprites.");
            return;
        }

        cardPopupImage.sprite = card;
        cardPopupImage.preserveAspect = true;
        cardPopupImage.gameObject.SetActive(true);
        openFor = pup;
        Debug.Log("[DogAboutCardPopup] Showing " + card.name + " in '" + cardPopupImage.name + "'.");
    }

    public void Close()
    {
        if (cardPopupImage != null) cardPopupImage.gameObject.SetActive(false);
        openFor = null;
    }

    // Kept so an old OnClick (DogAboutCardPopup > ToggleCard) still works.
    public void ToggleCard()
    {
        if (lastToggleFrame == Time.frameCount) return;
        if (cardPopupImage != null && cardPopupImage.gameObject.activeSelf) { lastToggleFrame = Time.frameCount; Close(); }
        else Open();
    }

    private Sprite FindCard(string pup)
    {
        string p = pup.ToLowerInvariant();
        foreach (Sprite s in cardSprites)
            if (s != null && s.name.ToLowerInvariant().Contains(p)) return s;
        return null;
    }
}

public class AboutTapRelay : MonoBehaviour, IPointerClickHandler
{
    public System.Action OnTapped;
    public void OnPointerClick(PointerEventData eventData) => OnTapped?.Invoke();
}
