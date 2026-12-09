using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Firebase.Auth;

// AppFlow
// Links all your existing screens (panels) into one flow:
//   Splash -> Sign Up -> Sign In -> Tutorial 1 -> 2 -> 3 -> 4 (as many as you add) -> Home
//   The ? button on the scanning page shows the tutorials again, then goes back to scanning.
//   Home: Meet the pups -> Scanning page     Pup friends -> Pups you've met
//   Scanning page: "Pup friends: 1/4" live counter (goes up when you play with a new pup)
//                  4/4 -> "All pups met! Tap to adopt your favourite!" -> Pups you've met
//   Pups you've met: Adopt a pup -> Congrats page + collection instructions -> Back to Start (Home)
//
// The Pup friends counter is saved in Firebase (users/{uid}/pupFriends) through DatabaseManager,
// and loaded back from Firebase after sign-in and whenever you open Home, Scanning or Pups you've met.
//
// Put this on an empty GameObject called "AppFlow" and drag your panels and buttons into the slots.
// Buttons are linked by this script, so you DON'T add OnClick events for them
// (except Sign Up / Log In, which stay linked to AuthManager as before).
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

    // ------------------------------------------------------------------ state

    enum Page { Splash, SignUp, SignIn, Tutorial, Home, Scan, PupsMet, Congrats }
    Page page;
    int tutIndex;
    Page afterTutorial = Page.Home;   // Home after logging in, Scanning after pressing ?
    readonly Dictionary<Transform, Vector3> normalScale = new Dictionary<Transform, Vector3>();
    Page pupsMetBackTo = Page.Home;
    readonly HashSet<string> friends = new HashSet<string>();
    readonly List<string> friendOrder = new List<string>();   // pup friends in the order you played with them
    public IReadOnlyList<string> FriendOrder => friendOrder;
    readonly HashSet<Button> wiredAdoptButtons = new HashSet<Button>();
    readonly HashSet<Transform> wiredCards = new HashSet<Transform>();
    string adopted;
    bool clearingFriends;   // waiting for Firebase to finish emptying the list after Back to Start
    AudioSource sfx;
    Coroutine popupRoutine;

    public int FriendCount => friends.Count;

    // True if you've played with this pup ("Bao", "bao", "Bao(Clone)"...).
    public bool IsFriend(string pupName)
    {
        if (string.IsNullOrWhiteSpace(pupName)) return false;
        string n = pupName.Trim();
        foreach (var f in friends)
            if (n.StartsWith(f, System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    public bool AllPupsMet => friends.Count >= pupNames.Length;
    public bool IsScanning => page == Page.Scan;

    // ------------------------------------------------------------------ setup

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

        Hook(goToSignInButton, () => ShowPage(Page.SignIn));
        Hook(goToSignUpButton, () => ShowPage(Page.SignUp));

        if (tutorialNextButtons != null)
        {
            // hook each button once, even if the same Next button is used on several pages
            var hooked = new HashSet<Button>();
            foreach (var b in tutorialNextButtons) if (b != null && hooked.Add(b)) Hook(b, NextTutorial);
        }
        Hook(tutorialSkipButton, () => ShowPage(afterTutorial));

        Hook(meetThePupsButton, () => ShowPage(Page.Scan));
        Hook(pupFriendsButton, () => OpenPupsMet(Page.Home));
        Hook(scanBackButton, ScanBack);
        Hook(allPupsMetButton, () => OpenPupsMet(Page.Scan));
        Hook(pupsMetBackButton, () => ShowPage(Page.Home));   // Back on Pups you've met always goes to Home
        if (morePupsMetBackButtons != null)
            foreach (var b in morePupsMetBackButtons) if (b != pupsMetBackButton) Hook(b, () => ShowPage(Page.Home));
        Hook(backToStartButton, BackToStart);

        // Remember each bouncing object's real size, so the bounce can't blow it up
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

        // At 4/4, tapping the counter opens Your Matches
        if (counterGroup != null)
        {
            var relay = counterGroup.GetComponent<AboutTapRelay>();
            if (relay == null) relay = counterGroup.AddComponent<AboutTapRelay>();
            relay.OnTapped = () => { if (AllPupsMet && page == Page.Scan) OpenPupsMet(Page.Scan); };
        }

        // The counter and the see-through scanning page must not swallow taps
        // (they were covering the Back button and blocking tap / swipe / hold on the pups).
        if (counterGroup != null)
            foreach (var g in counterGroup.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        if (scanPanel != null)
        {
            var bg = scanPanel.GetComponent<Graphic>();
            if (bg != null) bg.raycastTarget = false;
        }
    }

    // Back on the scanning page: in Life size mode it goes back to scanning, otherwise to Home.
    void ScanBack()
    {
        var pb = PupButtons.Instance;
        Debug.Log("[AppFlow] Scanner Back pressed. In Life size: " + (pb != null && pb.InLifeSize) +
                  (pb == null ? " (no PupButtons found!)" : ""));
        if (pb != null && pb.InLifeSize) pb.EndLifeSize();
        else if (pb != null && pb.LifeEndedFrame == Time.frameCount) { }   // this same tap already left Life size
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
    }

    static void Hook(Button b, UnityEngine.Events.UnityAction action)
    {
        if (b != null) b.onClick.AddListener(action);
    }

    // ------------------------------------------------------------------ pages

    void ShowPage(Page p)
    {
        page = p;

        GameObject target = PanelFor(p);

        // turn the new page on first, then the others off (never a frame with no page)
        if (target != null) target.SetActive(true);
        foreach (var panel in AllPanels())
            if (panel != null && panel != target) panel.SetActive(false);
        if (target == null) Debug.LogWarning("[AppFlow] No panel set for " + p + ". Drag it into AppFlow.");

        // Skip button: only on the tutorial pages, drawn on top of them
        if (tutorialSkipButton != null)
        {
            bool tut = p == Page.Tutorial;
            tutorialSkipButton.gameObject.SetActive(tut);
            if (tut) tutorialSkipButton.transform.SetAsLastSibling();
        }

        // While the splash fades out, the Sign Up page already waits underneath it,
        // so the camera never shows through between the splash and Sign Up.
        if (p == Page.Splash && signUpPanel != null)
        {
            signUpPanel.SetActive(true);
            if (splashPanel != null && splashPanel.transform.parent == signUpPanel.transform.parent)
                splashPanel.transform.SetAsLastSibling();   // splash drawn on top
        }

        if (p != Page.Scan && popup != null) popup.SetActive(false);
        if (p == Page.Home || p == Page.Scan || p == Page.PupsMet) LoadFriendsFromFirebase();
        if (p == Page.Scan) UpdateCounter();
        if (p == Page.PupsMet) { if (pupsMetList != null) pupsMetList.Rerender(); RefreshAdoptButtons(); }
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

    // Keeps only the current page on, in case another script (an old OnClick, AuthManager,
    // MainMenuController...) switches a page on or off behind AppFlow's back.
    void LateUpdate()
    {
        if (page == Page.Splash) return;   // SplashScreen hides the splash by itself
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
        // SplashScreen turns the splash panel off when it has finished fading
        if (page == Page.Splash && (splashPanel == null || !splashPanel.activeSelf))
            ShowPage(Page.SignUp);

        // YourMatches fills its cards when the database answers, so keep the Adopt buttons up to date
        if (page == Page.PupsMet) RefreshAdoptButtons();

        // Backup for the Back buttons on Your Matches: works even if an invisible object lies on top of them
        if (page == Page.PupsMet && PetUtils.ReadPointer(out Vector2 pos, out bool down, out _, out bool up))
        {
            if (down) backPressPos = pos;
            if (up && (pos - backPressPos).magnitude < 40f && (TappedOn(pupsMetBackButton, pos) || TappedOnAny(morePupsMetBackButtons, pos)))
            {
                Debug.Log("[AppFlow] Back on Your Matches -> Home");
                ShowPage(Page.Home);
            }
        }
    }

    Vector2 backPressPos;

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

    // ------------------------------------------------------------------ sign up / sign in

    // AuthManager tells us exactly which button worked, so this no longer depends on
    // which page is showing or on the Sign Up / Log In button slots.
    // A remembered login (while the splash is showing) is ignored, so the flow is always
    // splash -> sign up -> sign in.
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
        friends.Clear(); friendOrder.Clear();               // a new user: start from what Firebase has for them
        LoadFriendsFromFirebase();
        StartTutorials(Page.Home);
    }

    // ------------------------------------------------------------------ tutorials

    void StartTutorials(Page whenDone)
    {
        afterTutorial = whenDone;
        tutIndex = 0;
        bool have = tutorialPanels != null && tutorialPanels.Length > 0 && tutorialPanels[0] != null;
        ShowPage(have ? Page.Tutorial : whenDone);
    }

    // The ? button on the scanning page (PupButtons calls this).
    public void ShowTutorialsAgain()
    {
        StartTutorials(page == Page.Scan ? Page.Scan : Page.Home);
    }

    int lastNextFrame = -1;

    void NextTutorial()
    {
        if (page != Page.Tutorial || lastNextFrame == Time.frameCount) return;   // one page per tap
        lastNextFrame = Time.frameCount;
        if (tutorialPanels == null || tutIndex >= tutorialPanels.Length - 1) ShowPage(afterTutorial);
        else { tutIndex++; ShowPage(Page.Tutorial); }
    }

    // ------------------------------------------------------------------ pup friends

    void OnDogInteracted(Transform dog)
    {
        if (page != Page.Scan || adopted != null) return;
        string pup = PetUtils.DogNameOf(dog, pupNames);
        if (string.IsNullOrEmpty(pup) || !friends.Add(pup)) return;
        friendOrder.Add(pup);
        clearingFriends = false;

        // save to Firebase (the counter updates straight away; Firebase confirms a moment later)
        if (DatabaseManager.Instance != null) DatabaseManager.Instance.RecordPupFriend(pup);

        UpdateCounter();
        if (AllPupsMet)
        {
            Play(allMetSound != null ? allMetSound : friendSound);
            ShowPopup(pup + " is your pup friend! All pups met!");
        }
        else
        {
            Play(friendSound);
            ShowPopup(pup + " is now your pup friend! " + friends.Count + "/" + pupNames.Length);
        }
    }

    void LoadFriendsFromFirebase()
    {
        if (DatabaseManager.Instance != null) DatabaseManager.Instance.LoadPupFriends();
    }

    // Firebase answered with this user's pup friends.
    void OnPupFriendsLoaded(List<string> names)
    {
        if (adopted != null) return;
        if (clearingFriends)
        {
            if (names.Count == 0) clearingFriends = false;   // Firebase list is empty now
            return;                                          // ignore the old list
        }
        bool wasAll = AllPupsMet;
        foreach (var n in names)
        {
            // match "bao" / "Bao" to "Bao"
            foreach (var pup in pupNames)
                if (string.Equals(pup, n.Trim(), System.StringComparison.OrdinalIgnoreCase) && friends.Add(pup)) friendOrder.Add(pup);
        }
        if (page == Page.Scan && (friends.Count > 0 || wasAll != AllPupsMet)) UpdateCounter();
        if (page == Page.PupsMet) { if (pupsMetList != null) pupsMetList.Rerender(); RefreshAdoptButtons(); }
    }

    void UpdateCounter() { UpdateCounter(true); }

    // Called by PupButtons when Life size starts / ends.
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
        // Your own "All pups met" panel (or button) if you have one; otherwise the counter changes its text.
        bool ownPanel = allPupsMetPanel != null || allPupsMetButton != null;

        GameObject show = (all && ownPanel)
            ? (allPupsMetPanel != null ? allPupsMetPanel : allPupsMetButton.gameObject)
            : counterGroup;

        if (counterGroup != null) counterGroup.SetActive(!life && show == counterGroup);
        if (allPupsMetPanel != null) allPupsMetPanel.SetActive(!life && show == allPupsMetPanel);
        if (allPupsMetButton != null) allPupsMetButton.gameObject.SetActive(!life && show == allPupsMetButton.gameObject);

        if (counterText != null)
            counterText.text = (all && !ownPanel) ? allMetCounterText : string.Format(counterFormat, friends.Count, pupNames.Length);

        // the counter only catches taps when it is the "All pups met" button (so it never blocks Back before that)
        if (counterGroup != null)
        {
            bool tappable = all && !ownPanel;
            var bg = counterGroup.GetComponent<Graphic>();
            if (bg != null) bg.raycastTarget = tappable;
            else if (counterText != null) counterText.raycastTarget = tappable;
        }

        if (bounce && show != null && !life) StartCoroutine(Punch(show.transform));
    }

    // ------------------------------------------------------------------ pups you've met + adopt

    void OpenPupsMet(Page backTo)
    {
        pupsMetBackTo = backTo;
        ShowPage(Page.PupsMet);
    }

    void RefreshAdoptButtons()
    {
        if (pupsMetList == null || pupsMetList.cardsParentTransform == null) return;
        bool canAdopt = AllPupsMet && adopted == null;
        if (lockedHint != null) lockedHint.SetActive(!canAdopt);
        if (pupsMetTitle != null && pupsMetTitleNormal != null)
        {
            string want = canAdopt ? pupsMetTitleAllMet : pupsMetTitleNormal;
            if (pupsMetTitle.text != want) pupsMetTitle.text = want;
        }

        Transform cards = pupsMetList.cardsParentTransform;
        for (int i = 0; i < cards.childCount; i++)
        {
            Transform card = cards.GetChild(i);
            Button adopt = FindButton(card, adoptButtonName);
            if (adopt == null)
            {
                // No Adopt button: tapping the pup's card itself adopts it (once all pups are met).
                if (wiredCards.Add(card))
                {
                    int cardSlot = i;
                    var img = card.GetComponentInChildren<Image>(true);
                    if (img != null) img.raycastTarget = true;
                    var relay = card.gameObject.GetComponent<AboutTapRelay>();
                    if (relay == null) relay = card.gameObject.AddComponent<AboutTapRelay>();
                    string cardPup = YourMatches.PupOf(card.name);   // card named "Lucky" adopts Lucky
                    relay.OnTapped = () =>
                    {
                        if (!AllPupsMet || adopted != null) return;
                        Debug.Log("[AppFlow] Tapped card '" + card.name + "' -> adopting " + (cardPup ?? "slot " + cardSlot));
                        if (cardPup != null) Adopt(cardPup); else AdoptSlot(cardSlot);
                    };
                }
                continue;
            }
            adopt.gameObject.SetActive(canAdopt);
            if (wiredAdoptButtons.Add(adopt))
            {
                int slot = i;
                string cardPup = YourMatches.PupOf(card.name);   // the Adopt button on card "Pico" adopts Pico
                adopt.onClick.AddListener(() =>
                {
                    Debug.Log("[AppFlow] Adopt button on card '" + card.name + "' -> adopting " + (cardPup ?? "slot " + slot));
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
        if (string.IsNullOrEmpty(pup) || adopted != null) return;
        adopted = pup;

        if (DatabaseManager.Instance != null) DatabaseManager.Instance.RecordAdoption(pup);
        Play(adoptSound);

        if (adoptedText != null) adoptedText.text = "You adopted " + pup + "!";
        if (instructionsText != null) instructionsText.text = instructions.Replace("{dog}", pup);
        if (adoptedImage != null)
        {
            Sprite pic = FindSprite(adoptedSprites, pup);
            if (pic != null) { adoptedImage.sprite = pic; adoptedImage.preserveAspect = true; }
            else Debug.LogWarning("[AppFlow] No picture with '" + pup + "' in its name in Adopted Sprites.");
        }
        ShowPage(Page.Congrats);
    }

    // Back to Start: new round on the Home page (still logged in).
    static Sprite FindSprite(Sprite[] list, string pup)
    {
        if (list == null || string.IsNullOrEmpty(pup)) return null;
        string p = pup.Trim().ToLowerInvariant();
        foreach (var sp in list)
            if (sp != null && sp.name.ToLowerInvariant().Contains(p)) return sp;
        return null;
    }

    // Log out (the button on the Congrats page): signs out of Firebase and goes back to the sign-in page.
    // The account's data in Firebase is kept.
    public void BackToStart()
    {
        friends.Clear(); friendOrder.Clear();
        adopted = null;
        clearingFriends = false;

        var auth = FindAnyObjectByType<AuthManager>();
        if (auth != null) auth.SignOut();
        else FirebaseAuth.DefaultInstance.SignOut();

        ShowPage(signInPanel != null ? Page.SignIn : Page.SignUp);
        if (signInMessage != null) signInMessage.text = "Logged out.\nSign in or sign up to adopt again";
    }

    // ------------------------------------------------------------------ popup, sound, bounce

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

    // Small bounce. It grows from the object's OWN size and goes back to it.
    // (Before, it always went back to size 1, which blew up a counter that was scaled down in the
    // editor: that was the giant, stretched "Pup Friends: 0/4".)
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
