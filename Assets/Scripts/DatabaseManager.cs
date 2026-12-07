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
    public static event Action<List<string>> OnPupFriendsLoaded;

    [Header("Firebase Database Path")]
    [Tooltip("Leave empty to use default Firebase Realtime Database URL from google-services.json / GoogleService-Info.plist")]
    public string databaseUrl = "";

    public int CurrentMatchCount { get; private set; }

    private DatabaseReference dbRoot;
    private FirebaseAuth auth;
    private bool isInitialized;
    private FirebaseUser queuedUserToSync;

    private readonly object lockObj = new object();
    private List<PetRecord> pendingMatchesToInvoke;
    private List<string> pendingPupFriendsToInvoke;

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

    private void OnEnable()
    {
        AuthManager.OnUserAuthenticated += HandleUserAuthenticated;
    }

    private void OnDisable()
    {
        AuthManager.OnUserAuthenticated -= HandleUserAuthenticated;
    }

    private void Update()
    {
        List<PetRecord> readyMatches = null;
        List<string> readyPupFriends = null;

        lock (lockObj)
        {
            if (pendingMatchesToInvoke != null)
            {
                readyMatches = pendingMatchesToInvoke;
                pendingMatchesToInvoke = null;
            }

            if (pendingPupFriendsToInvoke != null)
            {
                readyPupFriends = pendingPupFriendsToInvoke;
                pendingPupFriendsToInvoke = null;
            }
        }

        if (!Application.isPlaying) return;

        if (readyMatches != null)
        {
            CurrentMatchCount = readyMatches.Count;
            OnMatchesLoaded?.Invoke(readyMatches);
        }

        if (readyPupFriends != null)
        {
            OnPupFriendsLoaded?.Invoke(readyPupFriends);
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

            FirebaseUser userToSync = queuedUserToSync ?? auth.CurrentUser;
            queuedUserToSync = null;

            if (userToSync != null)
            {
                SyncUserProfile(userToSync);
                RefreshAllUserData(userToSync.UserId);
            }
            else
            {
                RefreshCurrentUserMatches();
            }
        });
    }

    private void HandleUserAuthenticated(FirebaseUser user)
    {
        if (user == null) return;

        if (!isInitialized || dbRoot == null)
        {
            queuedUserToSync = user;
            return;
        }

        SyncUserProfile(user);
        RefreshAllUserData(user.UserId);
    }

    private void RefreshAllUserData(string userId)
    {
        LoadUserMatches(userId);
        LoadPupFriends();
    }

    public void SyncUserProfile(FirebaseUser user)
    {
        if (user == null || string.IsNullOrEmpty(user.UserId) || !isInitialized || dbRoot == null)
            return;

        DatabaseReference userRef = dbRoot.Child("users").Child(user.UserId);
        Dictionary<string, object> profileUpdates = new Dictionary<string, object>();

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            profileUpdates["email"] = user.Email;
        }

        string lastLoginIso = GetLastLoginIsoString(user);
        if (!string.IsNullOrEmpty(lastLoginIso))
        {
            profileUpdates["lastLogin"] = lastLoginIso;
        }

        if (profileUpdates.Count == 0) return;

        userRef.UpdateChildrenAsync(profileUpdates).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to sync profile for {user.UserId}: {task.Exception}");
            }
        });
    }

    private string GetLastLoginIsoString(FirebaseUser user)
        {
            try
            {
                if (user?.Metadata != null)
                {
                    DateTime utcTime = user.Metadata.LastSignInTimestamp.ToUniversalTime();
                    if (utcTime > DateTime.UnixEpoch)
                    {
                        return utcTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"DatabaseManager: Could not read LastSignInTimestamp: {ex.Message}");
            }

            return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        }
        
    public void RefreshCurrentUserMatches()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (string.IsNullOrEmpty(uid))
        {
            CurrentMatchCount = 0;
            QueueMatchesInvoke(new List<PetRecord>());
            return;
        }

        LoadUserMatches(uid);
    }

    // Called by AppFlow when a pup is interacted with during scanning
    public void RecordPupFriend(string pupName)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(pupName))
            return;

        string cleanKey = pupName.Trim().ToLowerInvariant();
        string displayName = pupName.Trim();

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        userRef.Child("pupFriends").Child(cleanKey).SetValueAsync(displayName).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to record pup friend '{displayName}': {task.Exception}");
                return;
            }

            LoadPupFriends();
        });

        RecordSeenPuppy(cleanKey, nickname: displayName);
    }

    // Called by AppFlow to restore saved pup friends
    public void LoadPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid))
        {
            QueuePupFriendsInvoke(new List<string>());
            return;
        }

        dbRoot.Child("users").Child(uid).Child("pupFriends").GetValueAsync().ContinueWithOnMainThread(task =>
        {
            List<string> names = new List<string>();

            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to load pup friends for {uid}: {task.Exception}");
                QueuePupFriendsInvoke(names);
                return;
            }

            DataSnapshot snapshot = task.Result;
            if (snapshot != null && snapshot.Exists)
            {
                foreach (DataSnapshot child in snapshot.Children)
                {
                    string val = child.Value?.ToString();
                    if (!string.IsNullOrWhiteSpace(val))
                        names.Add(val.Trim());
                    else if (!string.IsNullOrWhiteSpace(child.Key))
                        names.Add(child.Key.Trim());
                }
            }

            QueuePupFriendsInvoke(names);
        });
    }

    // Called by AppFlow.BackToStart() to reset progress for a new round
    public void ClearPupFriends()
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid))
        {
            CurrentMatchCount = 0;
            QueuePupFriendsInvoke(new List<string>());
            QueueMatchesInvoke(new List<PetRecord>());
            return;
        }

        DatabaseReference userRef = dbRoot.Child("users").Child(uid);
        userRef.Child("pupFriends").RemoveValueAsync();
        userRef.Child("pets").RemoveValueAsync().ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to clear pup friends for {uid}: {task.Exception}");
                return;
            }

            userRef.Child("matchCount").SetValueAsync(0);
            CurrentMatchCount = 0;
            QueuePupFriendsInvoke(new List<string>());
            QueueMatchesInvoke(new List<PetRecord>());
        });
    }

    // Called by AppFlow.Adopt() when the user adopts a pup
    public void RecordAdoption(string pupName)
    {
        string uid = auth?.CurrentUser?.UserId;
        if (!isInitialized || dbRoot == null || string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(pupName))
            return;

        Dictionary<string, object> adoptionData = new Dictionary<string, object>
        {
            { "adoptedPup", pupName.Trim() },
            { "adoptedAt", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }
        };

        dbRoot.Child("users").Child(uid).Child("adoption").SetValueAsync(adoptionData).ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to record adoption for '{pupName}': {task.Exception}");
            }
        });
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
            QueueMatchesInvoke(new List<PetRecord>());
            return;
        }

        DatabaseReference userRef = dbRoot.Child("users").Child(userId);
        userRef.Child("pets").GetValueAsync().ContinueWithOnMainThread(task =>
        {
            List<PetRecord> results = new List<PetRecord>();

            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogWarning($"DatabaseManager: Failed to load pets for {userId}: {task.Exception}");
                QueueMatchesInvoke(results);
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

            userRef.Child("matchCount").SetValueAsync(results.Count);
            QueueMatchesInvoke(results);
        });
    }

    private void QueueMatchesInvoke(List<PetRecord> results)
    {
        if (results == null) return;
        lock (lockObj)
        {
            pendingMatchesToInvoke = results;
        }
    }

    private void QueuePupFriendsInvoke(List<string> names)
    {
        if (names == null) return;
        lock (lockObj)
        {
            pendingPupFriendsToInvoke = names;
        }
    }
}