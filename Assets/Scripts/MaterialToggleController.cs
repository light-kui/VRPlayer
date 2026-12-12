using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Toggle))]
public class MaterialToggleController : MonoBehaviour
{
    [Header("材质与 Shader 属性配置")]
    [Tooltip("拖入所有需要同步修改的材质，例如 ScreenMat2D 和 ScreenMat180")]
    public List<Material> targetMaterials = new List<Material>();

    [Tooltip("Shader 中的 Float 属性名")]
    public string propertyName = "";

    [Header("默认状态")]
    public bool defaultState = true;

    private Toggle _toggle;

    private void Awake()
    {
        _toggle = GetComponent<Toggle>();
        _toggle.onValueChanged.AddListener(OnToggleValueChanged);
    }

    private void Start()
    {
        _toggle.SetIsOnWithoutNotify(defaultState);
        ApplyToMaterials(defaultState);
    }

    private void OnDestroy()
    {
        if (_toggle != null)
        {
            _toggle.onValueChanged.RemoveListener(OnToggleValueChanged);
        }
    }

    private void OnToggleValueChanged(bool isOn)
    {
        ApplyToMaterials(isOn);
    }

    public void ResetToDefault()
    {
        if (_toggle != null)
        {
            _toggle.isOn = defaultState;
        }
        ApplyToMaterials(defaultState);
    }

    private void ApplyToMaterials(bool isOn)
    {
        if (targetMaterials == null || string.IsNullOrEmpty(propertyName))
        {
            return;
        }

        float value = isOn ? 1.0f : 0.0f;
        for (int i = 0; i < targetMaterials.Count; i++)
        {
            if (targetMaterials[i] != null)
            {
                targetMaterials[i].SetFloat(propertyName, value);
            }
        }
    }
}
