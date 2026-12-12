using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class MaterialFloatStepper : MonoBehaviour
{
    [Header("材质与 Shader 属性配置")]
    [Tooltip("拖入所有需要同步修改的材质，例如 ScreenMat2D 和 ScreenMat180")]
    public List<Material> targetMaterials = new List<Material>();

    [Tooltip("Shader 中的 Float 属性名")]
    public string propertyName = "";

    [Header("数值范围与步进")]
    public float defaultValue = 0.0f;
    public float minValue = 0.0f;
    public float maxValue = 1.0f;
    public float step = 0.1f;

    [Header("UI 控件绑定")]
    public Button decButton;
    public Button addButton;
    [Tooltip("用于显示当前数值")]
    public Text valueText;
    [Tooltip("数值显示格式，例如 F1 显示 1.0，F2 显示 1.00")]
    public string displayFormat = "F1";

    private float _currentValue;

    private void Awake()
    {
        if (decButton != null)
        {
            decButton.onClick.AddListener(OnDecClicked);
        }
        if (addButton != null)
        {
            addButton.onClick.AddListener(OnAddClicked);
        }
    }

    private void Start()
    {
        SetValue(defaultValue);
    }

    private void OnDestroy()
    {
        if (decButton != null)
        {
            decButton.onClick.RemoveListener(OnDecClicked);
        }
        if (addButton != null)
        {
            addButton.onClick.RemoveListener(OnAddClicked);
        }
    }

    public void OnDecClicked()
    {
        SetValue(_currentValue - step);
    }

    public void OnAddClicked()
    {
        SetValue(_currentValue + step);
    }

    public void ResetToDefault()
    {
        SetValue(defaultValue);
    }

    public void SetValue(float newValue)
    {
        float clamped = Mathf.Clamp(newValue, minValue, maxValue);
        _currentValue = (float)System.Math.Round(clamped, 4);

        ApplyToMaterials();
        UpdateUI();
    }

    private void ApplyToMaterials()
    {
        if (targetMaterials == null || string.IsNullOrEmpty(propertyName))
        {
            return;
        }

        for (int i = 0; i < targetMaterials.Count; i++)
        {
            if (targetMaterials[i] != null)
            {
                targetMaterials[i].SetFloat(propertyName, _currentValue);
            }
        }
    }

    private void UpdateUI()
    {
        string textStr = _currentValue.ToString(displayFormat);
        if (valueText != null)
        {
            valueText.text = textStr;
        }
        if (decButton != null)
        {
            decButton.interactable = _currentValue > minValue + 0.0001f;
        }
        if (addButton != null)
        {
            addButton.interactable = _currentValue < maxValue - 0.0001f;
        }
    }
}
