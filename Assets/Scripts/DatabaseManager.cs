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
    public string adoptedAt;
}

public class DatabaseManager : MonoBehaviour
{
    [Header("Database Config")]
    public string databaseUrl = "https://skibiridithdda-default-rtdb.asia-southeast1.firebasedatabase.app";

    public static event Action<string, DataSnapshot> OnUserDataLoaded;

    private DatabaseReference dbRoot;
    private string currentUserId;

    void OnEnable()
    {
        AuthManager.OnUserAuthenticated += HandleUserAuthenticated;
    }

    void OnDisable()
    {
        AuthManager.OnUserAuthenticated -= HandleUserAuthenticated;
    }

    private void HandleUserAuthenticated(FirebaseUser user)
    {
        if (user == null) return;
        currentUserId = user.UserId;

        FirebaseApp app = FirebaseApp.DefaultInstance;
        dbRoot = !string.IsNullOrEmpty(databaseUrl)
            ? FirebaseDatabase.GetInstance(app, databaseUrl).RootReference
            : FirebaseDatabase.DefaultInstance.RootReference;

        SaveUserProfileAndLoadData(user);
    }

    private void SaveUserProfileAndLoadData(FirebaseUser user)
    {
        DatabaseReference userRef = dbRoot.Child("users").Child(user.UserId);

        Dictionary<string, object> updates = new Dictionary<string, object>
        {
            { "email", user.Email ?? "" },
            { "lastLogin", DateTime.UtcNow.ToString("o") }
        };

        userRef.UpdateChildrenAsync(updates).ContinueWithOnMainThread(updateTask =>
        {
            if (updateTask.IsFaulted || updateTask.IsCanceled)
            {
                Debug.LogError($"Failed to update user profile: {updateTask.Exception}");
                return;
            }

            LoadUserData(user.UserId);
        });
    }

    public void LoadUserData(string userId)
    {
        if (dbRoot == null || string.IsNullOrEmpty(userId)) return;

        dbRoot.Child("users").Child(userId).GetValueAsync().ContinueWithOnMainThread(task =>
        {
            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogError($"Failed to load user data: {task.Exception}");
                return;
            }

            DataSnapshot snapshot = task.Result;
            Debug.Log($"Loaded Realtime Database data for {userId}: {snapshot.GetRawJsonValue()}");
            OnUserDataLoaded?.Invoke(userId, snapshot);
        });
    }

    public void SavePetForCurrentUser(PetRecord pet)
    {
        if (dbRoot == null || string.IsNullOrEmpty(currentUserId) || pet == null) return;

        string key = string.IsNullOrEmpty(pet.petId)
            ? dbRoot.Child("users").Child(currentUserId).Child("pets").Push().Key
            : pet.petId;

        pet.petId = key;
        if (string.IsNullOrEmpty(pet.adoptedAt))
        {
            pet.adoptedAt = DateTime.UtcNow.ToString("o");
        }

        string json = JsonUtility.ToJson(pet);
        dbRoot.Child("users").Child(currentUserId).Child("pets").Child(key).SetRawJsonValueAsync(json)
            .ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                {
                    Debug.LogError($"Failed to save pet: {task.Exception}");
                    return;
                }

                Debug.Log($"Saved pet '{pet.breed}' ({key}) to Realtime Database.");
            });
    }
}