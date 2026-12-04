using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TMPro;

public class YourMatchesData : MonoBehaviour
{
    [Header("Your Matches UI")]
    public TMP_Text matchesListText;
    public GameObject emptyStatePrompt; // Optional panel/button saying "Start finding your match!"
    public TMP_Text emptyStateText;

    void OnEnable()
    {
        DatabaseManager.OnMatchesLoaded += HandleMatchesLoaded;
    }

    void OnDisable()
    {
        DatabaseManager.OnMatchesLoaded -= HandleMatchesLoaded;
    }

    private void HandleMatchesLoaded(List<PetRecord> matches)
    {
        bool hasMatches = matches != null && matches.Count > 0;

        if (!hasMatches)
        {
            if (matchesListText != null) matchesListText.text = "";
            if (emptyStatePrompt != null) emptyStatePrompt.SetActive(true);
            if (emptyStateText != null) emptyStateText.text = "Start finding your match!";
            return;
        }

        if (emptyStatePrompt != null) emptyStatePrompt.SetActive(false);

        StringBuilder sb = new StringBuilder();
        foreach (PetRecord pet in matches)
        {
            string displayName = string.IsNullOrEmpty(pet.nickname) ? pet.petId : pet.nickname;
            sb.AppendLine($"• {displayName} ({pet.breed})");
        }

        if (matchesListText != null)
        {
            matchesListText.text = sb.ToString();
        }
    }
}