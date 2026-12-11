using System;
using UnityEngine;
using UnityEngine.EventSystems;

public class SliderDragHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public Action onBeginDrag;
    public Action onEndDrag;

    public void OnPointerDown(PointerEventData eventData)
    {
        onBeginDrag?.Invoke();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        onEndDrag?.Invoke();
    }
}
