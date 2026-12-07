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

    [Header("Firebase Database Path")]
    [Tooltip("Leave empty to use default Firebase Realtime Database URL from google-services.json / GoogleService-Info.plist")]
    public string databaseUrl = "";

    public int CurrentMatchCount { get; private set; }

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