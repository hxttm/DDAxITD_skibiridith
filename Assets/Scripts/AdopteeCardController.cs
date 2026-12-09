using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Firebase.Auth;
using Firebase.Database;
using Firebase.Extensions;

public class AdopteeCardController : MonoBehaviour
{
    [Header("Pet Info (Matches Firebase PetRecord)")]
    [SerializeField] private string petId = "princess_pom";
    [SerializeField] private string petName = "Princess";
    [SerializeField] private string breed = "Pomeranian";
    [SerializeField] private string status = "Fully Vaccinated";
    [SerializeField] private string birthday = "13 Sep 2019";
    [SerializeField] private string temperament = "Playful & Sweet";

    [Header("UI References")]
    [SerializeField] private GameObject aboutCardPanel;
    [SerializeField] private Button aboutButton;
    [SerializeField] private Button adoptButton;
    [SerializeField] private TMP_Text detailsText;
    [SerializeField] private TMP_Text adoptButtonLabel;

    [Header("Database Link")]
    [SerializeField] private DatabaseManager dbManager;

    private bool isSaving;

    private void Awake()
    {
        if (dbManager == null)
        {
            dbManager = DatabaseManager.Instance != null
                ? DatabaseManager.Instance
                : FindAnyObjectByType<DatabaseManager>();
        }

        if (aboutCardPanel != null)
        {
            aboutCardPanel.SetActive(false);
        }

        if (aboutButton != null)
        {
            aboutButton.onClick.AddListener(ToggleAboutCard);
        }

        if (adoptButton != null)
        {
            adoptButton.onClick.AddListener(OnAdoptClicked);
        }

        RefreshDetailsText();
    }

    public void SetPetData(string id, string name, string petBreed, string petStatus, string petBirthday, string petTemperament)
    {
        petId = id;
        petName = name;
        breed = petBreed;
        status = petStatus;
        birthday = petBirthday;
        temperament = petTemperament;
        RefreshDetailsText();
    }

    public void ToggleAboutCard()
    {
        if (aboutCardPanel == null) return;
        bool nextState = !aboutCardPanel.activeSelf;
        aboutCardPanel.SetActive(nextState);
        if (nextState)
        {
            RefreshDetailsText();
        }
    }

    private void RefreshDetailsText()
    {
        if (detailsText == null) return;

        detailsText.text =
            $"<b>Name: {petName}</b>\n" +
            $"Breed: {breed}\n" +
            $"Status: {status}\n" +
            $"Birthday: {birthday}\n" +
            $"Temperament: {temperament}";
    }

    public void OnAdoptClicked()
    {
        if (isSaving) return;

        // AppFlow handles adopting (only at 4/4, saves pets/selectedPup), so this card writes nothing itself.
        if (AppFlow.Instance != null)
        {
            // the pup this card is named after (card "Pico" adopts Pico), not a name left over from before
            string pup = null;
            for (Transform t = transform; t != null && pup == null; t = t.parent) pup = YourMatches.PupOf(t.name);
            if (pup == null) pup = petName;
            Debug.Log("AdopteeCardController: tapped card '" + name + "' -> adopting " + pup);
            if (AppFlow.Instance.AllPupsMet) AppFlow.Instance.Adopt(pup);
            else Debug.Log("AdopteeCardController: play with all 4 pups before adopting.");
            return;
        }

        string uid = FirebaseAuth.DefaultInstance?.CurrentUser?.UserId;
        if (string.IsNullOrEmpty(uid))
        {
            Debug.LogWarning("AdopteeCardController: No signed-in user found.");
            return;
        }

        isSaving = true;
        if (adoptButton != null) adoptButton.interactable = false;
        if (adoptButtonLabel != null) adoptButtonLabel.text = "Saving...";

        DatabaseReference petRef = FirebaseDatabase.DefaultInstance.RootReference
            .Child("users")
            .Child(uid)
            .Child("pets")
            .Child(petId);

        PetRecord record = new PetRecord(petId, breed, petName);
        string json = JsonUtility.ToJson(record);

        // ContinueWithOnMainThread: StartCoroutine only works on Unity's main thread
        petRef.SetRawJsonValueAsync(json).ContinueWithOnMainThread(task =>
        {
            bool success = !task.IsFaulted && !task.IsCanceled;
            if (!success)
            {
                Debug.LogError($"AdopteeCardController: Failed to save match: {task.Exception}");
            }

            StartCoroutine(CompleteAdoptOnMainThread(success));
        });
    }

    private IEnumerator CompleteAdoptOnMainThread(bool success)
    {
        yield return null;

        isSaving = false;
        if (adoptButton != null) adoptButton.interactable = true;

        if (adoptButtonLabel != null)
        {
            adoptButtonLabel.text = success ? "Matched!" : "Adopt";
        }

        if (success && dbManager != null)
        {
            dbManager.RefreshCurrentUserMatches();
        }
    }
}