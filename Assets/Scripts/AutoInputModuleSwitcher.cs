using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class AutoInputModuleSwitcher : MonoBehaviour
{
    void Awake()
    {
#if UNITY_EDITOR
        gameObject.AddComponent<StandaloneInputModule>();
#else
        gameObject.AddComponent<XRUIInputModule>();
#endif
    }
}
