using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(XRInteractorLineVisual))]
[RequireComponent(typeof(LineRenderer))]
[RequireComponent(typeof(XRBaseInteractor))]
public class ControllerAutoVisibility : MonoBehaviour
{
    [Header("指定当前脚本所属的手柄 (LeftHand / RightHand)")]
    public XRNode handNode = XRNode.RightHand;

    [Header("需要自动隐藏的子物体或组件")]
    public GameObject controllerModelObj; // 手柄 3D 模型物体（可留空，会自动隐藏子物体）

    private XRInteractorLineVisual _lineVisual;
    private LineRenderer _lineRenderer;
    private XRBaseInteractor _rayInteractor;
    private bool _lastValidState = true;

    void Awake()
    {
        _lineVisual = GetComponent<XRInteractorLineVisual>();
        _lineRenderer = GetComponent<LineRenderer>();
        _rayInteractor = GetComponent<XRBaseInteractor>();
    }

    void Start()
    {
        UpdateControllerVisibility(true);
    }

    void Update()
    {
        UpdateControllerVisibility(false);
    }

    private void UpdateControllerVisibility(bool forceUpdate)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(handNode);

        // 判断手柄是否已连接，且正在被追踪（排除休眠/丢追踪状态）
        bool isConnected = device.isValid;
        if (isConnected && device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked))
        {
            isConnected = isTracked;
        }

        if (forceUpdate || isConnected != _lastValidState)
        {
            _lastValidState = isConnected;
            SetVisualsActive(isConnected);
        }
    }

    private void SetVisualsActive(bool active)
    {
        if (_lineVisual != null) _lineVisual.enabled = active;
        if (_lineRenderer != null) _lineRenderer.enabled = active;
        if (_rayInteractor != null) _rayInteractor.enabled = active;

        if (controllerModelObj != null)
        {
            controllerModelObj.SetActive(active);
        }
        else
        {
            foreach (Transform child in transform)
            {
                child.gameObject.SetActive(active);
            }
        }
    }
}
