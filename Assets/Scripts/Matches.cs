using System.Collections.Generic;
using UnityEngine;

public class Matches : MonoBehaviour
{
    [Header("Drag Child Panels Under Matches")]
    [SerializeField] private GameObject yayMatchesPanel;    // Your "YayMatches" object
    [SerializeField] private GameObject noMatchesYetPanel;  // Your "NoMatchesYet" object

    private void OnEnable()
    {
        DatabaseManager.OnPupFriendsLoaded += HandlePupFriendsLoaded;

        if (DatabaseManager.Instance != null)
        {
            DatabaseManager.Instance.LoadPupFriends();
        }
        else
        {
            UpdateState(0);
        }
    }

    private void OnDisable()
    {
        DatabaseManager.OnPupFriendsLoaded -= HandlePupFriendsLoaded;
    }

    private void HandlePupFriendsLoaded(List<string> pupNames)
    {
        int count = pupNames != null ? pupNames.Count : 0;
        UpdateState(count);
    }

    private void UpdateState(int matchCount)
    {
        bool hasMatches = matchCount > 0;

        if (yayMatchesPanel != null)
        {
            yayMatchesPanel.SetActive(hasMatches);
        }

        if (noMatchesYetPanel != null)
        {
            noMatchesYetPanel.SetActive(!hasMatches);
        }
    }
}