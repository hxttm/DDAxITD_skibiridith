using System;
using System.Collections.Generic;
using UnityEngine;
using Firebase;
using Firebase.Auth;
using Firebase.Database;
using Firebase.Extensions;

[Serializable]
public class PetRecord
{
    public string petId;
    public string breed;
    public string nickname;
    public string status = "Fully Vaccinated";
    public string birthday = "N/A";
    public string temperament = "Friendly";

    public PetRecord() { }

    public PetRecord(string petId, string breed, string nickname,
        string status = "Fully Vaccinated", string birthday = "N/A", string temperament = "Friendly")
    {
        this.petId = petId;
        this.breed = breed;
        this.nickname = nickname;
        this.status = status;
        this.birthday = birthday;
        this.temperament = temperament;
    }
}

public class DatabaseManager : MonoBehaviour
{
    public static DatabaseManager Instance { get; private set; }
    public static event Action<List<PetRecord>> OnMatchesLoaded;
    public static event Action<Dictionary<string, bool>> OnPupFriendsLoaded;
    public static event Action<string> OnSelectedPetLoaded;

    [Header("Firebase Database Path")]
    public string databaseUrl = "";

    public int CurrentMatchCount { get; private set; }
    public int PupFriendCount { get; private set; }
    public string SelectedPetName { get; private set; }

    private DatabaseReference dbRoot;
    private FirebaseAuth auth;
    private bool isInitialized;
    private string pendingEmailToSave;
    private string pendingEmailUid;

    private readonly object lockObj = new object();
    private List<PetRecord> pendingMatchesToInvoke;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        AuthManager.OnUserAuthenticated += HandleUserAuthenticated;
        InitializeFirebase();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        AuthManager.OnUserAuthenticated -= HandleUserAuthenticated;
    }

    private void Update()
    {
        List<PetRecord> readyMatches = null;
        lock (lockObj)
        {
            if (pendingMatchesToInvoke != null)
            {
                readyMatches = pendingMatchesToInvoke;
                pendingMatchesToInvoke = null;
            }
        }

        if (readyMatches != null && Application.isPlaying)
        {
            CurrentMatchCount = readyMatches.Count;
            OnMatchesLoaded?.Invoke(readyMatches);
        }
    }

    private void InitializeFirebase()
    {
        FirebaseInit.CheckDependencies().ContinueWithOnMainThread(task =>
        {
            if (task.Result != DependencyStatus.Available)
            {
                Debug.LogError($"DatabaseManager: Could not resolve Firebase dependencies: {task.Result}");
                return;
            }

            auth = FirebaseAuth.DefaultInstance;

            FirebaseDatabase database = string.IsNullOrWhiteSpace(databaseUrl)
                ? FirebaseDatabase.DefaultInstance
                : FirebaseDatabase.GetInstance(databaseUrl);

            dbRoot = database.RootReference;
            isInitialized = true;

            string activeUid = auth?.CurrentUser?.UserId;
            string activeEmail = auth?.CurrentUser?.Email;

            if (!string.IsNullOrWhiteSpace(pendingEmailToSave))
            {
                SaveUserEmail(pendingEmailToSave, pendingEmailUid ?? activeUid);
            }
            else if (!string.IsNullOrWhiteSpace(activeEmail) && !string.IsNullOrWhiteSpace(activeUid))
            {
                SaveUserEmail(activeEmail, activeUid);
            }

            LoadPupFriends();
            RefreshCurrentUserMatches();
        });
    }

    private void HandleUserAuthenticated(FirebaseUser user)
    {
        if (user == null) return;

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            SaveUserEmail(user.Email, user.UserId);
        }

        LoadPupFriends();
        RefreshCurrentUserMatches();
    }

    public void SaveUserEmail(string email, string explicitUid = null)
    {
        if (string.IsNullOrWhiteSpace(email)) return;

        string trimmedEmail = email.Trim();
        string uid = !string.IsNullOrWhiteSpace(explicitUid) ? explicitUid : auth?.CurrentUser?.UserId;

        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid))
        {
            pendingEmailToSave = trimmedEmail;
            if (!string.IsNullOrWhiteSpace(uid)) pendingEmailUid = uid;
            Debug.Log($"DatabaseManager: Queued email '{trimmedEmail}' (uid='{uid ?? "null"}', init={isInitialized})");
            return;
        }

        pendingEmailToSave = null;
        pendingEmailUid = null;

        dbRoot.Child("users").Child(uid).Child("email").SetValueAsync(trimmedEmail)
            .ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                    Debug.LogWarning($"DatabaseManager: Failed to save user email: {task.Exception}");
                else
                    Debug.Log($"DatabaseManager: Saved email '{trimmedEmail}' under users/{uid}/email");
            });
    }

    public void RecordPupFriend(string petName, bool interactedFully = true)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(petName))
            return;

        string email = auth?.CurrentUser?.Email;
        if (!string.IsNullOrWhiteSpace(email))
        {
            dbRoot.Child("users").Child(uid).Child("email").SetValueAsync(email.Trim());
        }

        string cleanName = FormatProperName(petName);

        dbRoot.Child("users").Child(uid).Child("pupFriends").Child(cleanName)
            .SetValueAsync(interactedFully)
            .ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                    Debug.LogWarning($"DatabaseManager: Failed to save pup friend '{cleanName}': {task.Exception}");
                LoadPupFriends();
            });
    }

    public void LoadPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid)) return;

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        userRef.Child("pupFriends").GetValueAsync().ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to load pup friends: {task.Exception}");
                return;
            }

            Dictionary<string, bool> friendsMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            DataSnapshot snapshot = task.Result;
            if (snapshot != null && snapshot.Exists)
            {
                foreach (DataSnapshot pupSnap in snapshot.Children)
                {
                    string dogName = FormatProperName(pupSnap.Key);
                    bool fullyInteracted = false;
                    if (pupSnap.Value is bool b) fullyInteracted = b;
                    else bool.TryParse(pupSnap.Value?.ToString(), out fullyInteracted);

                    friendsMap[dogName] = fullyInteracted;
                }
            }

            PupFriendCount = friendsMap.Count;
            CurrentMatchCount = friendsMap.Count;
            userRef.Child("matchCount").SetValueAsync(friendsMap.Count);

            OnPupFriendsLoaded?.Invoke(friendsMap);
            RefreshCurrentUserMatches();
        });
    }

    public void ClearPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid)) return;

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        userRef.Child("pupFriends").RemoveValueAsync();
        userRef.Child("pets").RemoveValueAsync();
        userRef.Child("matchCount").SetValueAsync(0).ContinueWithOnMainThread(_ =>
        {
            SelectedPetName = null;
            LoadPupFriends();
        });
    }

    public void RecordAdoption(string petName)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(petName))
            return;

        if (PupFriendCount < 4)
        {
            Debug.LogWarning("DatabaseManager: Cannot save selectedPup before matchCount is 4/4.");
            return;
        }

        string email = auth?.CurrentUser?.Email;
        if (!string.IsNullOrWhiteSpace(email))
        {
            dbRoot.Child("users").Child(uid).Child("email").SetValueAsync(email.Trim());
        }

        string cleanName = FormatProperName(petName);
        SelectedPetName = cleanName;

        Dictionary<string, object> petsData = new Dictionary<string, object>
        {
            { "selectedPup", cleanName }
        };

        dbRoot.Child("users").Child(uid).Child("pets").SetValueAsync(petsData).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to save selectedPup '{cleanName}': {task.Exception}");
                return;
            }

            OnSelectedPetLoaded?.Invoke(cleanName);
            RefreshCurrentUserMatches();
        });
    }

    public void RecordSeenPuppy(string trackedKey, string breed = "", string nickname = "",
        string status = "Fully Vaccinated", string birthday = "N/A", string temperament = "Friendly")
    {
    }

    public void RefreshCurrentUserMatches()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (string.IsNullOrEmpty(uid))
        {
            CurrentMatchCount = 0;
            UnityMainThreadDispatcherOrInvoke(new List<PetRecord>());
            return;
        }

        LoadUserMatches(uid);
    }

    public void LoadUserMatches(string userId)
    {
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(userId))
        {
            UnityMainThreadDispatcherOrInvoke(new List<PetRecord>());
            return;
        }

        DatabaseReference userRef = dbRoot.Child("users").Child(userId);
        userRef.GetValueAsync().ContinueWithOnMainThread(task =>
        {
            List<PetRecord> results = new List<PetRecord>();

            if (task.IsFaulted || task.IsCanceled || task.Result == null || !task.Result.Exists)
            {
                UnityMainThreadDispatcherOrInvoke(results);
                return;
            }

            DataSnapshot userSnap = task.Result;
            int matchCount = 0;
            int.TryParse(userSnap.Child("matchCount").Value?.ToString(), out matchCount);

            string selectedPup = userSnap.Child("pets").Child("selectedPup").Value?.ToString();
            SelectedPetName = selectedPup;

            if (matchCount >= 4 && !string.IsNullOrWhiteSpace(selectedPup))
            {
                string cleanName = FormatProperName(selectedPup);
                results.Add(new PetRecord(cleanName.ToLowerInvariant(), "", cleanName));
                OnSelectedPetLoaded?.Invoke(cleanName);
            }
            else
            {
                DataSnapshot friendsSnap = userSnap.Child("pupFriends");
                if (friendsSnap.Exists)
                {
                    foreach (DataSnapshot child in friendsSnap.Children)
                    {
                        string cleanName = FormatProperName(child.Key);
                        bool interacted = false;
                        bool.TryParse(child.Value?.ToString(), out interacted);
                        string statusLabel = interacted ? "Interacted Fully" : "Not Interacted Fully";
                        results.Add(new PetRecord(cleanName.ToLowerInvariant(), "", cleanName, statusLabel));
                    }
                }
            }

            UnityMainThreadDispatcherOrInvoke(results);
        });
    }

    private static string FormatProperName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        return char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
    }

    private void UnityMainThreadDispatcherOrInvoke(List<PetRecord> results)
    {
        if (results == null) return;
        lock (lockObj)
        {
            pendingMatchesToInvoke = results;
        }
    }
}