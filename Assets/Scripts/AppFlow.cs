using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Firebase.Auth;

// AppFlow
// Links all your existing screens (panels) into one flow:
//   Splash -> Sign Up -> Sign In -> Tutorial 1 -> 2 -> 3 -> Home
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

    [Header("4-6. Tutorials (in order)")]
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

    [Header("9. Pups you've met (your YourMatches panel)")]
    public GameObject pupsMetPanel;
    public Button pupsMetBackButton;
    public YourMatches pupsMetList;
    [Tooltip("Name of the Adopt button inside each card slot.")]
    public string adoptButtonName = "AdoptButton";
    [Tooltip("Optional text: 'Play with all 4 pups to unlock adoption'. Hidden once you can adopt.")]
    public GameObject lockedHint;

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
    bool waitingSignUp, waitingSignIn;
    Page pupsMetBackTo = Page.Home;
    readonly HashSet<string> friends = new HashSet<string>();
    readonly HashSet<Button> wiredAdoptButtons = new HashSet<Button>();
    string adopted;
    bool clearingFriends;   // waiting for Firebase to finish emptying the list after Back to Start
    AudioSource sfx;
    Coroutine popupRoutine;

    public int FriendCount => friends.Count;
    public bool AllPupsMet => friends.Count >= pupNames.Length;
    public bool IsScanning => page == Page.Scan;

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        Instance = this;
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        AuthManager.OnUserAuthenticated += OnAuthenticated;
        PetInteractions.DogInteracted += OnDogInteracted;
        DatabaseManager.OnPupFriendsLoaded += OnPupFriendsLoaded;

        Hook(signUpButton, () => { waitingSignUp = true; waitingSignIn = false; });
        Hook(signInButton, () => { waitingSignIn = true; waitingSignUp = false; });
        Hook(goToSignInButton, () => ShowPage(Page.SignIn));
        Hook(goToSignUpButton, () => ShowPage(Page.SignUp));

        if (tutorialNextButtons != null)
            foreach (var b in tutorialNextButtons) Hook(b, NextTutorial);
        Hook(tutorialSkipButton, () => ShowPage(Page.Home));

        Hook(meetThePupsButton, () => ShowPage(Page.Scan));
        Hook(pupFriendsButton, () => OpenPupsMet(Page.Home));
        Hook(scanBackButton, () => ShowPage(Page.Home));
        Hook(allPupsMetButton, () => OpenPupsMet(Page.Scan));
        Hook(pupsMetBackButton, () => ShowPage(pupsMetBackTo));
        Hook(backToStartButton, BackToStart);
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
        AuthManager.OnUserAuthenticated -= OnAuthenticated;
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

        GameObject target = null;
        switch (p)
        {
            case Page.Splash: target = splashPanel; break;
            case Page.SignUp: target = signUpPanel; break;
            case Page.SignIn: target = signInPanel; break;
            case Page.Tutorial: target = TutorialPanel(tutIndex); break;
            case Page.Home: target = homePanel; break;
            case Page.Scan: target = scanPanel; break;
            case Page.PupsMet: target = pupsMetPanel; break;
            case Page.Congrats: target = congratsPanel; break;
        }

        foreach (var panel in AllPanels())
            if (panel != null && panel != target) panel.SetActive(false);
        if (target != null) target.SetActive(true);
        else Debug.LogWarning("[AppFlow] No panel set for " + p + ". Drag it into AppFlow.");

        if (p != Page.Scan && popup != null) popup.SetActive(false);
        if (p == Page.Home || p == Page.Scan || p == Page.PupsMet) LoadFriendsFromFirebase();
        if (p == Page.Scan) UpdateCounter();
        if (p == Page.PupsMet) RefreshAdoptButtons();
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
    }

    // ------------------------------------------------------------------ sign up / sign in

    void OnAuthenticated(FirebaseUser user)
    {
        if (page == Page.SignUp && waitingSignUp)
        {
            waitingSignUp = false;
            ShowPage(Page.SignIn);
            if (signInMessage != null) signInMessage.text = "Account created! Please sign in.";
        }
        else if (page == Page.SignIn && waitingSignIn)
        {
            waitingSignIn = false;
            friends.Clear();               // a new user: start from what Firebase has for them
            LoadFriendsFromFirebase();
            tutIndex = 0;
            ShowPage(tutorialPanels != null && tutorialPanels.Length > 0 ? Page.Tutorial : Page.Home);
        }
        // anything else (e.g. remembered login while the splash is showing) is ignored,
        // so the flow always goes splash -> sign up -> sign in
    }

    // ------------------------------------------------------------------ tutorials

    void NextTutorial()
    {
        if (tutorialPanels == null || tutIndex >= tutorialPanels.Length - 1) ShowPage(Page.Home);
        else { tutIndex++; ShowPage(Page.Tutorial); }
    }

    // ------------------------------------------------------------------ pup friends

    void OnDogInteracted(Transform dog)
    {
        if (page != Page.Scan || adopted != null) return;
        string pup = PetUtils.DogNameOf(dog, pupNames);
        if (string.IsNullOrEmpty(pup) || !friends.Add(pup)) return;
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
                if (string.Equals(pup, n.Trim(), System.StringComparison.OrdinalIgnoreCase)) friends.Add(pup);
        }
        if (page == Page.Scan && (friends.Count > 0 || wasAll != AllPupsMet)) UpdateCounter();
        if (page == Page.PupsMet) RefreshAdoptButtons();
    }

    void UpdateCounter()
    {
        bool all = AllPupsMet;
        if (counterGroup != null) counterGroup.SetActive(!all);
        if (allPupsMetButton != null) allPupsMetButton.gameObject.SetActive(all);
        if (counterText != null) counterText.text = string.Format(counterFormat, friends.Count, pupNames.Length);
        if (counterGroup != null && !all) StartCoroutine(Punch(counterGroup.transform));
        if (all && allPupsMetButton != null) StartCoroutine(Punch(allPupsMetButton.transform));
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

        Transform cards = pupsMetList.cardsParentTransform;
        for (int i = 0; i < cards.childCount; i++)
        {
            Button adopt = FindButton(cards.GetChild(i), adoptButtonName);
            if (adopt == null) continue;
            adopt.gameObject.SetActive(canAdopt);
            if (wiredAdoptButtons.Add(adopt))
            {
                int slot = i;
                adopt.onClick.AddListener(() => AdoptSlot(slot));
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
        ShowPage(Page.Congrats);
    }

    // Back to Start: new round on the Home page (still logged in).
    public void BackToStart()
    {
        friends.Clear();
        if (DatabaseManager.Instance != null)
        {
            clearingFriends = true;
            DatabaseManager.Instance.ClearPupFriends();
        }
        adopted = null;
        ShowPage(Page.Home);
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

    IEnumerator Punch(Transform t)
    {
        const float time = 0.25f;
        for (float x = 0f; x < time; x += Time.unscaledDeltaTime)
        {
            if (t == null) yield break;
            float s = 1f + 0.1f * Mathf.Sin(x / time * Mathf.PI);
            t.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        if (t != null) t.localScale = Vector3.one;
    }
}
