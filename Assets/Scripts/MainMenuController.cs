using UnityEngine;
using UnityEngine.UI;

public class MainMenuController : MonoBehaviour
{
    [Header("Panels")]
    public GameObject mainAppPanel;
    public GameObject yourMatchesPanel;
    public GameObject findMatchPanel; // Optional: assign if "Find a Match" opens a UI panel

    [Header("Buttons")]
    public Button yourMatchesButton;
    public Button findMatchButton;
    public Button backButton; // Optional: back button inside YourMatchesPanel

    void Start()
    {
        if (yourMatchesButton != null)
            yourMatchesButton.onClick.AddListener(OpenYourMatches);

        if (findMatchButton != null)
            findMatchButton.onClick.AddListener(OpenFindMatch);

        if (backButton != null)
            backButton.onClick.AddListener(BackToMainApp);
    }

    public void OpenYourMatches()
    {
        if (mainAppPanel != null) mainAppPanel.SetActive(false);
        if (findMatchPanel != null) findMatchPanel.SetActive(false);
        if (yourMatchesPanel != null) yourMatchesPanel.SetActive(true);
    }

    public void OpenFindMatch()
    {
        if (mainAppPanel != null) mainAppPanel.SetActive(false);
        if (yourMatchesPanel != null) yourMatchesPanel.SetActive(false);
        if (findMatchPanel != null) findMatchPanel.SetActive(true);
    }

    public void BackToMainApp()
    {
        if (yourMatchesPanel != null) yourMatchesPanel.SetActive(false);
        if (findMatchPanel != null) findMatchPanel.SetActive(false);
        if (mainAppPanel != null) mainAppPanel.SetActive(true);
    }
}