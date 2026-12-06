using System;
using System.Collections.Generic;
using UnityEngine;
using Firebase;
using Firebase.Auth;
using Firebase.Database;

[Serializable]
public class PetRecord
{
    public string petId;
    public string breed;
    public string nickname;

    public PetRecord() { }

    public PetRecord(string petId, string breed, string nickname)
    {
        this.petId = petId;
        this.breed = breed;
        this.nickname = nickname;
    }
}

public class DatabaseManager : MonoBehaviour
{
    public static DatabaseManager Instance { get; private set; }
    public static event Action<List<PetRecord>> OnMatchesLoaded;

    [Header("Firebase Database Path")]
    [Tooltip("Leave empty to use default Firebase Realtime Database URL from google-services.json / GoogleService-Info.plist")]
    public string databaseUrl = "";

    private DatabaseReference dbRoot;
    private FirebaseAuth auth;
    private bool isInitialized;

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

    private void InitializeFirebase()
    {
        FirebaseApp.CheckAndFixDependenciesAsync().ContinueWith(task =>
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
            OnMatchesLoaded?.Invoke(new List<PetRecord>());
            return;
        }

        LoadUserMatches(uid);
    }

    public void LoadUserMatches(string userId)
    {
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(userId))
        {
            OnMatchesLoaded?.Invoke(new List<PetRecord>());
            return;
        }

        dbRoot.Child("users").Child(userId).Child("pets").GetValueAsync().ContinueWith(task =>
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

                    results.Add(new PetRecord(petId, breed, nickname));
                }
            }

            UnityMainThreadDispatcherOrInvoke(results);
        });
    }

    private void UnityMainThreadDispatcherOrInvoke(List<PetRecord> results)
    {
        // Ensures UI updates run safely on Unity's main thread if needed
        if (Application.isPlaying)
        {
            OnMatchesLoaded?.Invoke(results);
        }
    }
}