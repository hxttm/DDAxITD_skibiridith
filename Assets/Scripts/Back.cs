using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class Back : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private GameObject panelToClose; 
    [SerializeField] private GameObject panelToOpen;  

    private void Awake()
    {
        Image img = GetComponent<Image>();
        if (img != null)
        {
            img.raycastTarget = true;
        }

        if (panelToClose == null && transform.parent != null)
        {
            panelToClose = transform.parent.gameObject;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        GoBack();
    }

    public void GoBack()
    {
        if (panelToClose != null)
        {
            panelToClose.SetActive(false);
        }

        if (panelToOpen != null)
        {
            panelToOpen.SetActive(true);
        }
    }
}