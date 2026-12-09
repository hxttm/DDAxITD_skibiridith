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
    // Pup friends = pups the player has PLAYED with (users/{uid}/pupFriends). Used by AppFlow's counter.
    public static event Action<List<string>> OnPupFriendsLoaded;

    [Header("Firebase Database Path")]
    [Tooltip("Leave empty to use default Firebase Realtime Database URL from google-services.json / GoogleService-Info.plist")]
    public string databaseUrl = "";

    public int CurrentMatchCount { get; private set; }
    public int PupFriendCount { get; private set; }

    private DatabaseReference dbRoot;
    private FirebaseAuth auth;
    private bool isInitialized;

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
        InitializeFirebase();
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
        // Shared with AuthManager so Firebase is only checked once, and the result comes back on Unity's main thread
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

            RefreshCurrentUserMatches();
            LoadPupFriends();
        });
    }

    // ------------------------------------------------------------------ pup friends

    // Saves users/{uid}/pupFriends/{pup} when the player plays with a pup for the first time.
    public void RecordPupFriend(string petName)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(petName))
        {
            Debug.LogWarning("DatabaseManager: Cannot save pup friend - Firebase not ready or user not signed in.");
            return;
        }

        string key = petName.Trim().ToLowerInvariant();
        Dictionary<string, object> data = new Dictionary<string, object>
        {
            { "petId", key },
            { "nickname", petName.Trim() },
            { "friendedAt", ServerValue.Timestamp }
        };

        dbRoot.Child("users").Child(uid).Child("pupFriends").Child(key).SetValueAsync(data).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
                Debug.LogWarning($"DatabaseManager: Failed to save pup friend '{petName}': {task.Exception}");
            LoadPupFriends();
        });
    }

    // Reads users/{uid}/pupFriends, updates users/{uid}/pupFriendCount and raises OnPupFriendsLoaded.
    public void LoadPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid)) return;

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        // oldest friend first (the order you played with them)
        userRef.Child("pupFriends").OrderByChild("friendedAt").GetValueAsync().ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to load pup friends: {task.Exception}");
                return;
            }

            List<string> names = new List<string>();
            DataSnapshot snapshot = task.Result;
            if (snapshot != null && snapshot.Exists)
            {
                foreach (DataSnapshot pupSnap in snapshot.Children)
                {
                    string nickname = pupSnap.Child("nickname").Value?.ToString();
                    names.Add(string.IsNullOrWhiteSpace(nickname) ? pupSnap.Key : nickname);
                }
            }

            PupFriendCount = names.Count;
            userRef.Child("pupFriendCount").SetValueAsync(names.Count);
            OnPupFriendsLoaded?.Invoke(names);
        });
    }

    // Back to Start: a new round, so the pup friends list is emptied (adoptions are kept).
    public void ClearPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid)) return;

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        userRef.Child("pupFriends").RemoveValueAsync().ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
                Debug.LogWarning($"DatabaseManager: Failed to clear pup friends: {task.Exception}");
            LoadPupFriends();
        });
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

    public void RecordSeenPuppy(string trackedKey, string breed = "", string nickname = "",
        string status = "Fully Vaccinated", string birthday = "N/A", string temperament = "Friendly")
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid))
        {
            Debug.LogWarning("DatabaseManager: Cannot record puppy—Firebase not ready or user not signed in.");
            return;
        }

        string cleanKey = (trackedKey ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(cleanKey)) return;

        string cleanStatus = string.IsNullOrWhiteSpace(status) ? "Fully Vaccinated" : status;
        string cleanBirthday = string.IsNullOrWhiteSpace(birthday) ? "N/A" : birthday;
        string cleanTemperament = string.IsNullOrWhiteSpace(temperament) ? "Friendly" : temperament;
        string cleanNickname = string.IsNullOrWhiteSpace(nickname)
            ? char.ToUpperInvariant(cleanKey[0]) + cleanKey.Substring(1)
            : nickname;

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        DatabaseReference petRef = userRef.Child("pets").Child(cleanKey);

        Dictionary<string, object> petData = new Dictionary<string, object>
        {
            { "petId", cleanKey },
            { "breed", breed ?? "" },
            { "nickname", cleanNickname },
            { "status", cleanStatus },
            { "birthday", cleanBirthday },
            { "temperament", cleanTemperament }
        };

        petRef.SetValueAsync(petData).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to save seen puppy '{cleanKey}': {task.Exception}");
                return;
            }

            LoadUserMatches(uid);
        });
    }

    // Saves the adopted pup under users/{uid}/adopted (called by AppFlow when the player adopts).
    public void RecordAdoption(string petName)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(petName))
        {
            Debug.LogWarning("DatabaseManager: Cannot record adoption - Firebase not ready or user not signed in.");
            return;
        }

        Dictionary<string, object> data = new Dictionary<string, object>
        {
            { "petId", petName.Trim().ToLowerInvariant() },
            { "nickname", petName.Trim() },
            { "status", "Pending collection" },
            { "adoptedAt", ServerValue.Timestamp }
        };

        dbRoot.Child("users").Child(uid).Child("adopted").SetValueAsync(data).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
                Debug.LogWarning($"DatabaseManager: Failed to save adoption of '{petName}': {task.Exception}");
            else
                Debug.Log($"DatabaseManager: Saved adoption of {petName}.");
        });
    }

    public void LoadUserMatches(string userId)
    {
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(userId))
        {
            CurrentMatchCount = 0;
            UnityMainThreadDispatcherOrInvoke(new List<PetRecord>());
            return;
        }

        DatabaseReference userRef = dbRoot.Child("users").Child(userId);
        userRef.Child("pets").GetValueAsync().ContinueWithOnMainThread(task =>
        {
            List<PetRecord> results = new List<PetRecord>();

            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to load pets for {userId}: {task.Exception}");
                UnityMainThreadDispatcherOrInvoke(results);
                return;
            }

            DataSnapshot snapshot = task.Result;
            if (snapshot != null && snapshot.Exists)
            {
                foreach (DataSnapshot petSnap in snapshot.Children)
                {
                    string keyId = petSnap.Key ?? "";
                    string petId = petSnap.Child("petId").Value?.ToString() ?? keyId;
                    string breed = petSnap.Child("breed").Value?.ToString() ?? "";
                    string nickname = petSnap.Child("nickname").Value?.ToString() ?? "";
                    string status = petSnap.Child("status").Value?.ToString();
                    string birthday = petSnap.Child("birthday").Value?.ToString();
                    string temperament = petSnap.Child("temperament").Value?.ToString();

                    if (string.IsNullOrWhiteSpace(status)) status = "Fully Vaccinated";
                    if (string.IsNullOrWhiteSpace(birthday)) birthday = "N/A";
                    if (string.IsNullOrWhiteSpace(temperament)) temperament = "Friendly";

                    results.Add(new PetRecord(petId, breed, nickname, status, birthday, temperament));
                }
            }

            // Write matchCount into Firebase Realtime Database JSON so it stays visible and synced
            userRef.Child("matchCount").SetValueAsync(results.Count);

            UnityMainThreadDispatcherOrInvoke(results);
        });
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