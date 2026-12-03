using System.Collections;
using UnityEngine;

public class SplashScreen : MonoBehaviour
{
    [Header("UI")]
    public GameObject splashPanel;
    public CanvasGroup canvasGroup;

    [Header("Timing")]
    public float minDisplayTime = 1.5f;
    public float fadeDuration = 0.5f;

    void Start()
    {
        if (splashPanel != null) splashPanel.SetActive(true);
        if (canvasGroup != null) canvasGroup.alpha = 1f;

        StartCoroutine(PlaySplash());
    }

    private IEnumerator PlaySplash()
    {
        yield return new WaitForSeconds(minDisplayTime);

        if (canvasGroup != null && fadeDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                canvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
                yield return null;
            }
            canvasGroup.alpha = 0f;
        }

        if (splashPanel != null) splashPanel.SetActive(false);
    }
}