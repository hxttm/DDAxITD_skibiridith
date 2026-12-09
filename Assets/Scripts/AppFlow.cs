using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Firebase.Auth;

public class AppFlow : MonoBehaviour
{
    public static AppFlow Instance { get; private set; }

    [Header("1. Splash (SplashScreen hides it when it's done)")]
    public GameObject splashPanel;

    [Header("2-3. Sign up / Sign in")]
    public GameObject signUpPanel;
    public GameObject signInPanel;
    [Tooltip("The Sign Up button (its OnClick still calls AuthManager.SignUp).")]
    public Button signUpButton;
    [Tooltip("The Log In button (its OnClick still calls AuthManager.LogIn).")]
    public Button signInButton;
    [Tooltip("'Already have an account? Sign In' on the sign-up page.")]
    public Button goToSignInButton;
    [Tooltip("'Don't have an account? Sign Up' on the sign-in page.")]
    public Button goToSignUpButton;
    [Tooltip("Optional text on the sign-in page, shows 'Account created! Please sign in.'")]
    public TMP_Text signInMessage;

    [Header("4-7. Tutorials (in order, any number of pages)")]
    public GameObject[] tutorialPanels;
    [Tooltip("The Next button on each tutorial page (same order). The last one is 'Get Started'.")]
    public Button[] tutorialNextButtons;
    public Button tutorialSkipButton;

    [Header("7. Home")]
    public GameObject homePanel;
    public Button meetThePupsButton;
    public Button pupFriendsButton;

    [Header("8. Scanning page")]
    public GameObject scanPanel;
    public Button scanBackButton;
    [Tooltip("The object holding the 'Pup friends: 1/4' text (hidden at 4/4).")]
    public GameObject counterGroup;
    public TMP_Text counterText;
    public string counterFormat = "Pup friends: {0}/{1}";
    [Tooltip("'All pups met! Tap to adopt your favourite!' button (shown at 4/4).")]
    public Button allPupsMetButton;
    [Tooltip("Optional: your own 'All pups met!' panel. Shown instead of the counter at 4/4; tapping it opens Your Matches.")]
    public GameObject allPupsMetPanel;
    [Tooltip("At 4/4 the counter itself changes to this text and can be tapped to go to Your Matches.")]
    public string allMetCounterText = "All pups met! Tap to adopt your favourite!";

    [Header("9. Pups you've met (your YourMatches panel)")]
    public GameObject pupsMetPanel;
    public Button pupsMetBackButton;
    [Tooltip("Any other Back buttons on this page (e.g. the one on the 'no matches yet' screen).")]
    public Button[] morePupsMetBackButtons;
    public YourMatches pupsMetList;
    [Tooltip("Optional: name of an Adopt button inside each card slot. If a card has none, tapping the card adopts that pup.")]
    public string adoptButtonName = "AdoptButton";
    [Tooltip("Optional text: 'Play with all 4 pups to unlock adoption'. Hidden once you can adopt.")]
    public GameObject lockedHint;
    [Tooltip("Optional: the title text on Your Matches ('Puppies you have played with'). Changes at 4/4.")]
    public TMP_Text pupsMetTitle;
    public string pupsMetTitleAllMet = "Tap your favourite pup to adopt them!";
    string pupsMetTitleNormal;

    [Header("10. Congrats")]
    public GameObject congratsPanel;
    [Tooltip("Optional: shows 'You adopted Pico!'")]
    public TMP_Text adoptedText;
    [Tooltip("Optional: the collection instructions text.")]
    public TMP_Text instructionsText;
    [TextArea(5, 10)]
    public string instructions =
        "How to collect {dog}:\n" +
        "1. Check your email for your adoption confirmation.\n" +
        "2. Book a collection slot at Pawsibly Yours within 7 days.\n" +
        "3. Bring your IC and the confirmation email.\n" +
        "4. Bring a leash or carrier for {dog}'s ride home.";
    [Tooltip("Optional: an Image on the Congrats page that shows the adopted pup.")]
    public Image adoptedImage;
    [Tooltip("Pup pictures for the Congrats page. Each picture's name must contain the pup's name (e.g. 'Lucky').")]
    public Sprite[] adoptedSprites;
    [Tooltip("The Log out button on the Congrats page: signs out and goes back to the sign-in page.")]
    public Button backToStartButton;

    [Header("Pups (must match the prefab / card names)")]
    public string[] pupNames = { "Bao", "Lucky", "Pico", "Rex" };

    [Header("Popup (optional): a small panel with a TMP text")]
    public GameObject popup;
    public TMP_Text popupText;
    public float popupSeconds = 2f;

    [Header("Sounds (optional)")]
    public AudioClip friendSound;
    public AudioClip allMetSound;
    public AudioClip adoptSound;

    [Header("Testing")]
    [Tooltip("Tick to start on Home (skips splash, login and tutorials). Untick for the video.")]
    public bool skipToHome = false;

    enum Page { Splash, SignUp, SignIn, Tutorial, Home, Scan, PupsMet, Congrats }
    Page page;
    int tutIndex;
    Page afterTutorial = Page.Home;
    readonly Dictionary<Transform, Vector3> normalScale = new Dictionary<Transform, Vector3>();
    Page pupsMetBackTo = Page.Home;

    readonly Dictionary<string, bool> friendStatus = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> friendOrder = new List<string>();
    public IReadOnlyList<string> FriendOrder => friendOrder;

    readonly HashSet<Button> wiredAdoptButtons = new HashSet<Button>();
    readonly HashSet<Transform> wiredCards = new HashSet<Transform>();
    string adopted;
    bool clearingFriends;
    AudioSource sfx;
    Coroutine popupRoutine;
    Vector2 backPressPos;
    int lastNextFrame = -1;

    public int FriendCount => friendStatus.Count;
    public bool HasConfirmedPet => !string.IsNullOrWhiteSpace(adopted);
    public bool AllPupsMet => friendStatus.Count >= pupNames.Length;
    public bool IsScanning => page == Page.Scan;

    public bool IsFriend(string pupName)
    {
        if (string.IsNullOrWhiteSpace(pupName)) return false;
        string n = pupName.Trim();
        foreach (var f in friendStatus.Keys)
            if (n.StartsWith(f, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public bool IsInteractedFully(string pupName)
    {
        if (string.IsNullOrWhiteSpace(pupName)) return false;
        string n = pupName.Trim();
        foreach (var kv in friendStatus)
            if (n.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return false;
    }

    void Awake()
    {
        Instance = this;
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        AuthManager.OnSignedUp += OnSignedUp;
        AuthManager.OnLoggedIn += OnLoggedIn;
        PetInteractions.DogInteracted += OnDogInteracted;
        DatabaseManager.OnPupFriendsLoaded += OnPupFriendsLoaded;
        DatabaseManager.OnSelectedPetLoaded += OnSelectedPetLoaded;

        Hook(goToSignInButton, () => ShowPage(Page.SignIn));
        Hook(goToSignUpButton, () => ShowPage(Page.SignUp));

        if (tutorialNextButtons != null)
        {
            var hooked = new HashSet<Button>();
            foreach (var b in tutorialNextButtons) if (b != null && hooked.Add(b)) Hook(b, NextTutorial);
        }
        Hook(tutorialSkipButton, () => ShowPage(afterTutorial));

        Hook(meetThePupsButton, () => ShowPage(Page.Scan));
        Hook(pupFriendsButton, () => OpenPupsMet(Page.Home));
        Hook(scanBackButton, ScanBack);
        Hook(allPupsMetButton, () => OpenPupsMet(Page.Scan));
        Hook(pupsMetBackButton, () => ShowPage(Page.Home));
        if (morePupsMetBackButtons != null)
            foreach (var b in morePupsMetBackButtons) if (b != pupsMetBackButton) Hook(b, () => ShowPage(Page.Home));
        Hook(backToStartButton, BackToStart);

        Remember(counterGroup != null ? counterGroup.transform : null);
        Remember(allPupsMetButton != null ? allPupsMetButton.transform : null);
        Remember(popup != null ? popup.transform : null);
        Remember(allPupsMetPanel != null ? allPupsMetPanel.transform : null);

        if (allPupsMetPanel != null)
        {
            var g = allPupsMetPanel.GetComponent<Graphic>();
            if (g == null) g = allPupsMetPanel.GetComponentInChildren<Graphic>(true);
            if (g != null) g.raycastTarget = true;
            var r = allPupsMetPanel.GetComponent<AboutTapRelay>();
            if (r == null) r = allPupsMetPanel.AddComponent<AboutTapRelay>();
            r.OnTapped = () => { if (AllPupsMet && page == Page.Scan) OpenPupsMet(Page.Scan); };
        }

        if (pupsMetTitle != null) pupsMetTitleNormal = pupsMetTitle.text;

        if (counterGroup != null)
        {
            var relay = counterGroup.GetComponent<AboutTapRelay>();
            if (relay == null) relay = counterGroup.AddComponent<AboutTapRelay>();
            relay.OnTapped = () => { if (AllPupsMet && page == Page.Scan) OpenPupsMet(Page.Scan); };

            foreach (var g in counterGroup.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }

        if (scanPanel != null)
        {
            var bg = scanPanel.GetComponent<Graphic>();
            if (bg != null) bg.raycastTarget = false;
        }
    }

    void ScanBack()
    {
        var pb = PupButtons.Instance;
        if (pb != null && pb.InLifeSize) pb.EndLifeSize();
        else if (pb != null && pb.LifeEndedFrame == Time.frameCount) { }
        else ShowPage(Page.Home);
    }

    void Remember(Transform t)
    {
        if (t != null && !normalScale.ContainsKey(t)) normalScale[t] = t.localScale;
    }

    void Start()
    {
        if (skipToHome) ShowPage(Page.Home);
        else if (splashPanel != null) ShowPage(Page.Splash);
        else ShowPage(Page.SignUp);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        AuthManager.OnSignedUp -= OnSignedUp;
        AuthManager.OnLoggedIn -= OnLoggedIn;
        PetInteractions.DogInteracted -= OnDogInteracted;
        DatabaseManager.OnPupFriendsLoaded -= OnPupFriendsLoaded;
        DatabaseManager.OnSelectedPetLoaded -= OnSelectedPetLoaded;
    }

    static void Hook(Button b, UnityEngine.Events.UnityAction action)
    {
        if (b != null) b.onClick.AddListener(action);
    }

    void ShowPage(Page p)
    {
        page = p;
        GameObject target = PanelFor(p);

        if (target != null) target.SetActive(true);
        foreach (var panel in AllPanels())
            if (panel != null && panel != target) panel.SetActive(false);

        if (tutorialSkipButton != null)
        {
            bool tut = p == Page.Tutorial;
            tutorialSkipButton.gameObject.SetActive(tut);
            if (tut) tutorialSkipButton.transform.SetAsLastSibling();
        }

        if (p == Page.Splash && signUpPanel != null)
        {
            signUpPanel.SetActive(true);
            if (splashPanel != null && splashPanel.transform.parent == signUpPanel.transform.parent)
                splashPanel.transform.SetAsLastSibling();
        }

        if (p != Page.Scan && popup != null) popup.SetActive(false);
        if (p == Page.Home || p == Page.Scan || p == Page.PupsMet) LoadFriendsFromFirebase();
        if (p == Page.Scan) UpdateCounter();
        if (p == Page.PupsMet)
        {
            if (pupsMetList != null) pupsMetList.Rerender();
            RefreshAdoptButtons();
        }
    }

    GameObject PanelFor(Page p)
    {
        switch (p)
        {
            case Page.Splash: return splashPanel;
            case Page.SignUp: return signUpPanel;
            case Page.SignIn: return signInPanel;
            case Page.Tutorial: return TutorialPanel(tutIndex);
            case Page.Home: return homePanel;
            case Page.Scan: return scanPanel;
            case Page.PupsMet: return pupsMetPanel;
            case Page.Congrats: return congratsPanel;
        }
        return null;
    }

    void LateUpdate()
    {
        if (page == Page.Splash) return;
        GameObject target = PanelFor(page);
        if (target == null) return;
        if (!target.activeSelf) target.SetActive(true);
        foreach (var panel in AllPanels())
            if (panel != null && panel != target && panel.activeSelf) panel.SetActive(false);
    }

    IEnumerable<GameObject> AllPanels()
    {
        yield return splashPanel;
        yield return signUpPanel;
        yield return signInPanel;
        if (tutorialPanels != null) foreach (var t in tutorialPanels) yield return t;
        yield return homePanel;
        yield return scanPanel;
        yield return pupsMetPanel;
        yield return congratsPanel;
    }

    GameObject TutorialPanel(int i)
    {
        if (tutorialPanels == null || i < 0 || i >= tutorialPanels.Length) return null;
        return tutorialPanels[i];
    }

    void Update()
    {
        if (page == Page.Splash && (splashPanel == null || !splashPanel.activeSelf))
            ShowPage(Page.SignUp);

        if (page == Page.PupsMet) RefreshAdoptButtons();

        if (page == Page.PupsMet && PetUtils.ReadPointer(out Vector2 pos, out bool down, out _, out bool up))
        {
            if (down) backPressPos = pos;
            if (up && (pos - backPressPos).magnitude < 40f && (TappedOn(pupsMetBackButton, pos) || TappedOnAny(morePupsMetBackButtons, pos)))
            {
                ShowPage(Page.Home);
            }
        }
    }

    static bool TappedOn(Button b, Vector2 pos)
    {
        if (b == null || !b.gameObject.activeInHierarchy) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(b.transform as RectTransform, pos, null);
    }

    static bool TappedOnAny(Button[] list, Vector2 pos)
    {
        if (list == null) return false;
        foreach (var b in list) if (TappedOn(b, pos)) return true;
        return false;
    }

    bool OnAuthPage => page == Page.SignUp || page == Page.SignIn;

    void OnSignedUp(FirebaseUser user)
    {
        if (!OnAuthPage) return;
        ShowPage(Page.SignIn);
        if (signInMessage != null) signInMessage.text = "Account created! Please sign in.";
    }

    void OnLoggedIn(FirebaseUser user)
    {
        if (!OnAuthPage) return;
        friendStatus.Clear();
        friendOrder.Clear();
        adopted = null;
        LoadFriendsFromFirebase();
        StartTutorials(Page.Home);
    }

    void StartTutorials(Page whenDone)
    {
        afterTutorial = whenDone;
        tutIndex = 0;
        bool have = tutorialPanels != null && tutorialPanels.Length > 0 && tutorialPanels[0] != null;
        ShowPage(have ? Page.Tutorial : whenDone);
    }

    public void ShowTutorialsAgain()
    {
        StartTutorials(page == Page.Scan ? Page.Scan : Page.Home);
    }

    void NextTutorial()
    {
        if (page != Page.Tutorial || lastNextFrame == Time.frameCount) return;
        lastNextFrame = Time.frameCount;
        if (tutorialPanels == null || tutIndex >= tutorialPanels.Length - 1) ShowPage(afterTutorial);
        else { tutIndex++; ShowPage(Page.Tutorial); }
    }

    public void MarkPupSeenOnly(string rawPupName)
    {
        if (page != Page.Scan || HasConfirmedPet) return;
        string pup = ResolveCanonicalPupName(rawPupName);
        if (string.IsNullOrEmpty(pup)) return;

        clearingFriends = false;
        if (!friendStatus.ContainsKey(pup))
        {
            friendStatus[pup] = false;
            friendOrder.Add(pup);
            if (DatabaseManager.Instance != null)
                DatabaseManager.Instance.RecordPupFriend(pup, false);
            UpdateCounter();
        }
    }

    void OnDogInteracted(Transform dog)
    {
        if (page != Page.Scan || HasConfirmedPet) return;
        string pup = PetUtils.DogNameOf(dog, pupNames);
        if (string.IsNullOrEmpty(pup)) return;

        bool isNew = !friendStatus.ContainsKey(pup);
        friendStatus[pup] = true;
        if (!friendOrder.Contains(pup)) friendOrder.Add(pup);
        clearingFriends = false;

        if (DatabaseManager.Instance != null)
            DatabaseManager.Instance.RecordPupFriend(pup, true);

        UpdateCounter();
        if (AllPupsMet)
        {
            Play(allMetSound != null ? allMetSound : friendSound);
            ShowPopup(pup + " is your pup friend! All pups met!");
        }
        else if (isNew)
        {
            Play(friendSound);
            ShowPopup(pup + " is now your pup friend! " + friendStatus.Count + "/" + pupNames.Length);
        }
    }

    string ResolveCanonicalPupName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string trimmed = raw.Trim();
        foreach (var pup in pupNames)
            if (string.Equals(pup, trimmed, StringComparison.OrdinalIgnoreCase)) return pup;
        return char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1);
    }

    void LoadFriendsFromFirebase()
    {
        if (DatabaseManager.Instance != null) DatabaseManager.Instance.LoadPupFriends();
    }

    void OnPupFriendsLoaded(Dictionary<string, bool> friendsMap)
    {
        if (friendsMap == null) return;
        if (clearingFriends)
        {
            if (friendsMap.Count == 0) clearingFriends = false;
            return;
        }

        bool wasAll = AllPupsMet;
        foreach (var kv in friendsMap)
        {
            string matchedPup = ResolveCanonicalPupName(kv.Key);
            if (string.IsNullOrEmpty(matchedPup)) continue;

            if (!friendStatus.ContainsKey(matchedPup))
                friendOrder.Add(matchedPup);

            friendStatus[matchedPup] = kv.Value;
        }

        if (page == Page.Scan && (friendStatus.Count > 0 || wasAll != AllPupsMet)) UpdateCounter();
        if (page == Page.PupsMet)
        {
            if (pupsMetList != null) pupsMetList.Rerender();
            RefreshAdoptButtons();
        }
    }

    void OnSelectedPetLoaded(string selectedPup)
    {
        if (!string.IsNullOrWhiteSpace(selectedPup) && AllPupsMet)
            adopted = ResolveCanonicalPupName(selectedPup);
        else
            adopted = null;
    }

    void UpdateCounter() { UpdateCounter(true); }
    public void RefreshCounter() { UpdateCounter(false); }

    public bool IsCounterObject(GameObject g)
    {
        return g != null && (g == counterGroup || g == allPupsMetPanel ||
                             (allPupsMetButton != null && g == allPupsMetButton.gameObject));
    }

    void UpdateCounter(bool bounce)
    {
        bool all = AllPupsMet;
        bool life = PupButtons.Instance != null && PupButtons.Instance.InLifeSize;
        bool ownPanel = allPupsMetPanel != null || allPupsMetButton != null;

        GameObject show = (all && ownPanel)
            ? (allPupsMetPanel != null ? allPupsMetPanel : allPupsMetButton.gameObject)
            : counterGroup;

        if (counterGroup != null) counterGroup.SetActive(!life && show == counterGroup);
        if (allPupsMetPanel != null) allPupsMetPanel.SetActive(!life && show == allPupsMetPanel);
        if (allPupsMetButton != null) allPupsMetButton.gameObject.SetActive(!life && show == allPupsMetButton.gameObject);

        if (counterText != null)
            counterText.text = (all && !ownPanel) ? allMetCounterText : string.Format(counterFormat, friendStatus.Count, pupNames.Length);

        if (counterGroup != null)
        {
            bool tappable = all && !ownPanel;
            var bg = counterGroup.GetComponent<Graphic>();
            if (bg != null) bg.raycastTarget = tappable;
            else if (counterText != null) counterText.raycastTarget = tappable;
        }

        if (bounce && show != null && !life) StartCoroutine(Punch(show.transform));
    }

    void OpenPupsMet(Page backTo)
    {
        pupsMetBackTo = backTo;
        ShowPage(Page.PupsMet);
    }

    void RefreshAdoptButtons()
    {
        if (pupsMetList == null || pupsMetList.cardsParentTransform == null) return;

        bool canAdopt = AllPupsMet && !HasConfirmedPet;
        if (lockedHint != null) lockedHint.SetActive(!canAdopt);
        if (pupsMetTitle != null && pupsMetTitleNormal != null)
        {
            string want = HasConfirmedPet
                ? "Your confirmed pet: " + adopted
                : (canAdopt ? pupsMetTitleAllMet : pupsMetTitleNormal);
            if (pupsMetTitle.text != want) pupsMetTitle.text = want;
        }

        Transform cards = pupsMetList.cardsParentTransform;
        for (int i = 0; i < cards.childCount; i++)
        {
            Transform card = cards.GetChild(i);
            Button adopt = FindButton(card, adoptButtonName);
            if (adopt == null)
            {
                if (wiredCards.Add(card))
                {
                    int cardSlot = i;
                    var img = card.GetComponentInChildren<Image>(true);
                    if (img != null) img.raycastTarget = true;
                    var relay = card.gameObject.GetComponent<AboutTapRelay>();
                    if (relay == null) relay = card.gameObject.AddComponent<AboutTapRelay>();
                    string cardPup = YourMatches.PupOf(card.name);
                    relay.OnTapped = () =>
                    {
                        if (!AllPupsMet || HasConfirmedPet) return;
                        if (cardPup != null) Adopt(cardPup); else AdoptSlot(cardSlot);
                    };
                }
                continue;
            }
            adopt.gameObject.SetActive(canAdopt);
            if (wiredAdoptButtons.Add(adopt))
            {
                int slot = i;
                string cardPup = YourMatches.PupOf(card.name);
                adopt.onClick.AddListener(() =>
                {
                    if (!AllPupsMet || HasConfirmedPet) return;
                    if (cardPup != null) Adopt(cardPup); else AdoptSlot(slot);
                });
            }
        }
    }

    static Button FindButton(Transform card, string childName)
    {
        foreach (var b in card.GetComponentsInChildren<Button>(true))
            if (b.name == childName) return b;
        return null;
    }

    void AdoptSlot(int slot)
    {
        var pets = pupsMetList != null ? pupsMetList.CurrentPets : null;
        if (pets == null || slot >= pets.Count) return;
        var pet = pets[slot];
        string pup = string.IsNullOrWhiteSpace(pet.nickname) ? pet.petId : pet.nickname;
        Adopt(pup);
    }

    public void Adopt(string pup)
    {
        if (string.IsNullOrEmpty(pup) || !AllPupsMet || HasConfirmedPet) return;
        string canonicalName = ResolveCanonicalPupName(pup);
        adopted = canonicalName;

        if (DatabaseManager.Instance != null)
            DatabaseManager.Instance.RecordAdoption(canonicalName);

        Play(adoptSound);

        if (adoptedText != null) adoptedText.text = "You adopted " + canonicalName + "!";
        if (instructionsText != null) instructionsText.text = instructions.Replace("{dog}", canonicalName);
        if (adoptedImage != null)
        {
            Sprite pic = FindSprite(adoptedSprites, canonicalName);
            if (pic != null) { adoptedImage.sprite = pic; adoptedImage.preserveAspect = true; }
            else Debug.LogWarning("[AppFlow] No picture with '" + canonicalName + "' in its name in Adopted Sprites.");
        }
        ShowPage(Page.Congrats);
    }

    static Sprite FindSprite(Sprite[] list, string pup)
    {
        if (list == null || string.IsNullOrEmpty(pup)) return null;
        string p = pup.Trim().ToLowerInvariant();
        foreach (var sp in list)
            if (sp != null && sp.name.ToLowerInvariant().Contains(p)) return sp;
        return null;
    }

    public void BackToStart()
    {
        friendStatus.Clear();
        friendOrder.Clear();
        adopted = null;
        clearingFriends = false;

        var auth = FindAnyObjectByType<AuthManager>();
        if (auth != null) auth.SignOut();
        else FirebaseAuth.DefaultInstance.SignOut();

        ShowPage(signInPanel != null ? Page.SignIn : Page.SignUp);
        if (signInMessage != null) signInMessage.text = "Logged out.\nSign in or sign up to adopt again";
    }

    public void ShowPopup(string message)
    {
        if (popup == null || popupText == null || page != Page.Scan) return;
        if (popupRoutine != null) StopCoroutine(popupRoutine);
        popupRoutine = StartCoroutine(PopupRoutine(message));
    }

    IEnumerator PopupRoutine(string message)
    {
        popupText.text = message;
        popup.SetActive(true);
        StartCoroutine(Punch(popup.transform));
        yield return new WaitForSeconds(popupSeconds);
        popup.SetActive(false);
        popupRoutine = null;
    }

    void Play(AudioClip clip)
    {
        if (clip != null) sfx.PlayOneShot(clip);
    }

    IEnumerator Punch(Transform t)
    {
        if (t == null) yield break;
        Remember(t);
        Vector3 normal = normalScale[t];
        const float time = 0.25f;
        for (float x = 0f; x < time; x += Time.unscaledDeltaTime)
        {
            if (t == null) yield break;
            float s = 1f + 0.1f * Mathf.Sin(x / time * Mathf.PI);
            t.localScale = new Vector3(normal.x * s, normal.y * s, normal.z);
            yield return null;
        }
        if (t != null) t.localScale = normal;
    }
}