using UnityEngine;
using UnityEngine.EventSystems;

public class ScreenClickTrigger : MonoBehaviour, IPointerClickHandler
{
    public VRScreenController controller;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (controller != null)
        {
            controller.ToggleControlPanel();
        }
    }
}
