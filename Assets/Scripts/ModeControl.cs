using System;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.InputSystem.Controls.AxisControl;

public class ModeControl : MonoBehaviour
{
    public enum PlayMode
    {
        Flat_2D,         // 巨幕 2D
        Flat_3D_LR,      // 巨幕 左右 3D
        Flat_3D_TB,      // 巨幕 上下 3D
        VR180_2D,        // 180°2D
        VR180_3D_LR,     // 180°左右 3D
        VR180_3D_TB,     // 180°上下 3D
        VR360_2D,        // 360°2D
        VR360_3D_LR,     // 360°左右 3D
        VR360_3D_TB,     // 360°上下 3D
        VR360_EAC_2D,    // 360°EAC 2D
        VR360_EAC_3D_LR, // 360°EAC 左右 3D
        VR360_EAC_3D_TB, // 360°EAC 上下 3D
        FishEye_2D,      // 鱼眼 2D
        FishEye_3D_LR,   // 鱼眼 左右 3D
        FishEye_3D_TB    // 鱼眼 上下 3D
    }

    [Serializable]
    public class VideoConfig
    {
        public string status;
        public float _IsFlatScreen;
        public float _StereoMode;
        public float _ViewAngle;
        public float _ProjectionType;
        public float _FisheyeFOV;
        public float _StereoOffset;
        public float _VerticalOffset;
        public float _RollOffset;
        public float _HDRFix;
        public float _Sharpness;
        public float _Brightness;
        public float _Contrast;
        public float _Saturation;
        public float _ShadowBoost;
    }

    [Header("屏幕模型与材质引用")]
    public GameObject screen2DObj;        // 拖入 Screen2D
    public Material screenMat2D;          // 拖入 ScreenMat2D
    public GameObject screen180Obj;       // 拖入 Screen180
    public Material screenMat180;         // 拖入 ScreenMat180

    [Header("2D 巨幕最大尺寸限制（米）")]
    public float maxScreenWidth2D = 8.0f;
    public float maxScreenHeight2D = 4.5f;
    public float defaultDistance = 6.0f;

    [Header("模式设置面板")]
    public Button btnFlat2D;
    public Button btnFlat3D_LR;
    public Button btnFlat3D_TB;
    public Button btnVR180_2D;
    public Button btnVR180_3D_LR;
    public Button btnVR180_3D_TB;
    public Button btnVR360_2D;
    public Button btnVR360_3D_LR;
    public Button btnVR360_3D_TB;
    public Button btnVR360_EAC_2D;
    public Button btnVR360_EAC_3D_LR;
    public Button btnVR360_EAC_3D_TB;
    public Button btnFishEye_2D;
    public Button btnFishEye_3D_LR;
    public Button btnFishEye_3D_TB;

    [Header("单左眼")]
    public Toggle leftEyeOnly;
    [Header("单左眼默认状态")]
    public bool defLeftEyeOnly = true;

    [Header("按钮高亮颜色")]
    public Color normalItemColor = new Color(0.15f, 0.18f, 0.25f, 1.0f);
    public Color highlightItemColor = new Color(0.0f, 0.55f, 0.95f, 1.0f);

    [Header("缩放滑块")]
    public Button decreaseBtn;
    public Button increaseBtn;
    public Text distanceText;

    [Header("步进与范围设置")]
    public float distanceStep = 1.0f;     // 巨幕距离每次调节 1 米
    public float minDistance = 10.0f;
    public float maxDistance = 30.0f;
    public float zoomStep = 0.1f;        // 全景缩放每次调节 0.1x
    public float minZoom = 0.75f;
    public float maxZoom = 2.0f;

    [Tooltip("每增加 1.0 倍变焦时自动叠加的 3D 立体收敛补偿值（建议 0.010 ~ 0.015）")]
    public float stereoCompensationFactor = 0.005f;
    public MaterialFloatStepper stereoOffset;
    public MaterialFloatStepper verticalOffset;
    public MaterialFloatStepper rollOffset;
    public MaterialFloatStepper fovPanel;
    public MaterialFloatStepper hdrFixPanel;
    public MaterialFloatStepper casPanel;
    public MaterialFloatStepper brightnessPanel;
    public MaterialFloatStepper contrastPanel;
    public MaterialFloatStepper saturationPanel;
    public MaterialFloatStepper shadowBoostPanel;

    [Tooltip("球幕半径（米），用于自动限制最大安全前移/后退比例（±15%）")]
    public float sphereRadius = 50.0f;

    [Header("统一播放器控制器")]
    public PlayerControl playerControl;

    private PlayMode _currentMode = PlayMode.Flat_2D;
    private float _currentDistance;
    private float _currentZoom = 1.0f;

    private void Awake()
    {
        BindUIEvents();
    }

    private void Start()
    {
        _currentDistance = defaultDistance;
        _currentZoom = 1.0f;

        leftEyeOnly.SetIsOnWithoutNotify(defLeftEyeOnly);
        SetForceMono(defLeftEyeOnly);
        SetPlayMode(PlayMode.Flat_2D);
    }

    private void BindUIEvents()
    {
        if (btnFlat2D != null) btnFlat2D.onClick.AddListener(() => SetPlayMode(PlayMode.Flat_2D));
        if (btnFlat3D_LR != null) btnFlat3D_LR.onClick.AddListener(() => SetPlayMode(PlayMode.Flat_3D_LR));
        if (btnFlat3D_TB != null) btnFlat3D_TB.onClick.AddListener(() => SetPlayMode(PlayMode.Flat_3D_TB));

        if (btnVR180_2D != null) btnVR180_2D.onClick.AddListener(() => SetPlayMode(PlayMode.VR180_2D));
        if (btnVR180_3D_LR != null) btnVR180_3D_LR.onClick.AddListener(() => SetPlayMode(PlayMode.VR180_3D_LR));
        if (btnVR180_3D_TB != null) btnVR180_3D_TB.onClick.AddListener(() => SetPlayMode(PlayMode.VR180_3D_TB));

        if (btnVR360_2D != null) btnVR360_2D.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_2D));
        if (btnVR360_3D_LR != null) btnVR360_3D_LR.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_3D_LR));
        if (btnVR360_3D_TB != null) btnVR360_3D_TB.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_3D_TB));

        if (btnVR360_EAC_2D != null) btnVR360_EAC_2D.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_EAC_2D));
        if (btnVR360_EAC_3D_LR != null) btnVR360_EAC_3D_LR.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_EAC_3D_LR));
        if (btnVR360_EAC_3D_TB != null) btnVR360_EAC_3D_TB.onClick.AddListener(() => SetPlayMode(PlayMode.VR360_EAC_3D_TB));

        if (btnFishEye_2D != null) btnFishEye_2D.onClick.AddListener(() => SetPlayMode(PlayMode.FishEye_2D));
        if (btnFishEye_3D_LR != null) btnFishEye_3D_LR.onClick.AddListener(() => SetPlayMode(PlayMode.FishEye_3D_LR));
        if (btnFishEye_3D_TB != null) btnFishEye_3D_TB.onClick.AddListener(() => SetPlayMode(PlayMode.FishEye_3D_TB));

        if (decreaseBtn != null) decreaseBtn.onClick.AddListener(() => AdjustDistanceOrZoom(_currentMode, -1));
        if (increaseBtn != null) increaseBtn.onClick.AddListener(() => AdjustDistanceOrZoom(_currentMode, 1));

        if (leftEyeOnly != null) leftEyeOnly.onValueChanged.AddListener(SetForceMono);
    }

    public void UpdateScreen2DAspect(int videoWidth, int videoHeight)
    {
        if (_currentMode != PlayMode.Flat_2D && _currentMode != PlayMode.Flat_3D_LR && _currentMode != PlayMode.Flat_3D_TB) return;
        UpdateScreen2DAspect(_currentMode, videoWidth, videoHeight);
    }

    private void UpdateScreen2DAspect(PlayMode mode)
    {
        if (playerControl == null || !playerControl.IsPrepared) return;
        UpdateScreen2DAspect(mode, playerControl.VideoWidth, playerControl.VideoHeight);
    }

    /// 接收视频实际分辨率并自适应调整 2D 巨幕网格比例（兼容普通 2D、左右 3D、上下 3D）
    private void UpdateScreen2DAspect(PlayMode mode, int videoWidth, int videoHeight)
    {
        if (screen2DObj == null || videoWidth <= 0 || videoHeight <= 0 || maxScreenHeight2D <= 0f)
        {
            return;
        }

        float videoAspect = (float)videoWidth / videoHeight;
        if (mode == PlayMode.Flat_3D_LR && videoAspect > 2.6f)
        {
            videoAspect *= 0.5f;
        }
        else if (mode == PlayMode.Flat_3D_TB && videoAspect < 1.1f)
        {
            videoAspect *= 2.0f;
        }

        float boxAspect = maxScreenWidth2D / maxScreenHeight2D;
        float targetWidth, targetHeight;
        if (videoAspect >= boxAspect)
        {
            targetWidth = maxScreenWidth2D;
            targetHeight = maxScreenWidth2D / videoAspect;
        }
        else
        {
            targetHeight = maxScreenHeight2D;
            targetWidth = maxScreenHeight2D * videoAspect;
        }

        screen2DObj.transform.localScale = new Vector3(targetWidth, targetHeight, 1f);
    }

    public void SetPlayMode(PlayMode mode)
    {
        bool isFlatScreen = (mode == PlayMode.Flat_2D || mode == PlayMode.Flat_3D_LR || mode == PlayMode.Flat_3D_TB);
        if (isFlatScreen)
        {
            if (screen2DObj != null) screen2DObj.SetActive(true);
            if (screen180Obj != null) screen180Obj.SetActive(false);

            if (screenMat2D != null)
            {
                screenMat2D.SetFloat("_IsFlatScreen", 1.0f);
                switch (mode)
                {
                    case PlayMode.Flat_2D:
                        screenMat2D.SetFloat("_StereoMode", 0f);
                        break;
                    case PlayMode.Flat_3D_LR:
                        screenMat2D.SetFloat("_StereoMode", 1f);
                        break;
                    case PlayMode.Flat_3D_TB:
                        screenMat2D.SetFloat("_StereoMode", 2f);
                        break;
                }
            }
            UpdateScreen2DAspect(mode);
        }
        else
        {
            if (screen2DObj != null) screen2DObj.SetActive(false);
            if (screen180Obj != null) screen180Obj.SetActive(true);

            if (screenMat180 != null)
            {
                screenMat180.SetFloat("_IsFlatScreen", 0.0f);
                switch (mode)
                {
                    case PlayMode.VR180_2D:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 0f);
                        break;
                    case PlayMode.VR180_3D_LR:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 1f);
                        break;
                    case PlayMode.VR180_3D_TB:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 2f);
                        break;
                    case PlayMode.VR360_2D:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 0f);
                        break;
                    case PlayMode.VR360_3D_LR:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 1f);
                        break;
                    case PlayMode.VR360_3D_TB:
                        screenMat180.SetFloat("_ProjectionType", 0f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 2f);
                        break;
                    case PlayMode.VR360_EAC_2D:
                        screenMat180.SetFloat("_ProjectionType", 1f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 0f);
                        break;
                    case PlayMode.VR360_EAC_3D_LR:
                        screenMat180.SetFloat("_ProjectionType", 2f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 1f);
                        break;
                    case PlayMode.VR360_EAC_3D_TB:
                        screenMat180.SetFloat("_ProjectionType", 2f);
                        screenMat180.SetFloat("_ViewAngle", 1f);
                        screenMat180.SetFloat("_StereoMode", 2f);
                        break;
                    case PlayMode.FishEye_2D:
                        screenMat180.SetFloat("_ProjectionType", 3f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 0f);
                        break;
                    case PlayMode.FishEye_3D_LR:
                        screenMat180.SetFloat("_ProjectionType", 3f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 1f);
                        break;
                    case PlayMode.FishEye_3D_TB:
                        screenMat180.SetFloat("_ProjectionType", 3f);
                        screenMat180.SetFloat("_ViewAngle", 0f);
                        screenMat180.SetFloat("_StereoMode", 2f);
                        break;
                }
            }
        }

        ApplyDistanceOrZoom(mode);
        SetButtonHighlight(_currentMode, false);
        SetButtonHighlight(mode, true);
        _currentMode = mode;
    }

    private void SetButtonHighlight(PlayMode mode, bool isHighlighted)
    {
        Button button;
        switch (mode)
        {
            default: return;
            case PlayMode.Flat_2D:
                button = btnFlat2D;
                break;
            case PlayMode.Flat_3D_LR:
                button = btnFlat3D_LR;
                break;
            case PlayMode.Flat_3D_TB:
                button = btnFlat3D_TB;
                break;
            case PlayMode.VR180_2D:
                button = btnVR180_2D;
                break;
            case PlayMode.VR180_3D_LR:
                button = btnVR180_3D_LR;
                break;
            case PlayMode.VR180_3D_TB:
                button = btnVR180_3D_TB;
                break;
            case PlayMode.VR360_2D:
                button = btnVR360_2D;
                break;
            case PlayMode.VR360_3D_LR:
                button = btnVR360_3D_LR;
                break;
            case PlayMode.VR360_3D_TB:
                button = btnVR360_3D_TB;
                break;
            case PlayMode.VR360_EAC_2D:
                button = btnVR360_EAC_2D;
                break;
            case PlayMode.VR360_EAC_3D_LR:
                button = btnVR360_EAC_3D_LR;
                break;
            case PlayMode.VR360_EAC_3D_TB:
                button = btnVR360_EAC_3D_TB;
                break;
            case PlayMode.FishEye_2D:
                button = btnFishEye_2D;
                break;
            case PlayMode.FishEye_3D_LR:
                button = btnFishEye_3D_LR;
                break;
            case PlayMode.FishEye_3D_TB:
                button = btnFishEye_3D_TB;
                break;
        }

        if (button == null) return;
        if (button.TryGetComponent<Image>(out var bg))
        {
            bg.color = isHighlighted ? highlightItemColor : normalItemColor;
        }
    }

    public void AdjustDistanceOrZoom(PlayMode mode, int direction)
    {
        if ((mode == PlayMode.Flat_2D || mode == PlayMode.Flat_3D_LR || mode == PlayMode.Flat_3D_TB))
        {
            _currentDistance = Mathf.Clamp(_currentDistance + direction * distanceStep, minDistance, maxDistance);
            _currentDistance = Mathf.Round(_currentDistance * 100f) / 100f;
        }
        else
        {
            _currentZoom = Mathf.Clamp(_currentZoom + direction * zoomStep, minZoom, maxZoom);
            _currentZoom = (float)System.Math.Round(_currentZoom, 2);
        }

        ApplyDistanceOrZoom(mode);
    }

    private void ApplyDistanceOrZoom(PlayMode mode)
    {
        if (mode == PlayMode.Flat_2D || mode == PlayMode.Flat_3D_LR || mode == PlayMode.Flat_3D_TB)
        {
            if (screen2DObj != null)
            {
                Vector3 pos = screen2DObj.transform.position;
                pos.z = _currentDistance;
                screen2DObj.transform.position = pos;
            }
            if (distanceText != null)
                distanceText.text = $"{_currentDistance:F1}m";
        }
        else
        {
            // 若从 180° (如 0.75x) 切到 360° 模式，自动保底拉回 1.00x 防止脑后裂开黑边
            if (mode != PlayMode.VR180_3D_LR && mode != PlayMode.VR180_3D_TB && _currentZoom < 1.00f)
            {
                _currentZoom = 1.00f;
            }

            if (screenMat180 != null)
            {
                screenMat180.SetFloat("_Zoom", _currentZoom);
                float autoCompensation = (_currentZoom - 1.0f) * stereoCompensationFactor;
                if (stereoOffset != null)
                {
                    stereoOffset.SetValue(autoCompensation);
                }
            }
            if (distanceText != null)
                distanceText.text = $"{_currentZoom:F2}x";
        }
    }

    public void SetForceMono(bool isOn)
    {
        isOn = leftEyeOnly.isOn || isOn;
        float forceMonoVal = isOn ? 1.0f : 0.0f;
        if (screenMat2D != null) screenMat2D.SetFloat("_ForceMono", forceMonoVal);
        if (screenMat180 != null) screenMat180.SetFloat("_ForceMono", forceMonoVal);
    }

    public void SetVideoConfig(VideoConfig cfg)
    {
        if (cfg == null || screenMat180 == null) return;

        PlayMode mode = GetPlayModeByVideoConfig(cfg);
        SetPlayMode(mode);

        fovPanel.SetValue(cfg._FisheyeFOV);
        stereoOffset.SetValue(cfg._StereoOffset);
        verticalOffset.SetValue(cfg._VerticalOffset);
        rollOffset.SetValue(cfg._RollOffset);
        hdrFixPanel.SetValue(cfg._HDRFix);
        casPanel.SetValue(cfg._Sharpness);
        brightnessPanel.SetValue(cfg._Brightness);
        contrastPanel.SetValue(cfg._Contrast);
        saturationPanel.SetValue(cfg._Saturation);
        shadowBoostPanel.SetValue(cfg._ShadowBoost);
    }

    public PlayMode GetPlayModeByVideoConfig(VideoConfig cfg)
    {
        if (cfg._IsFlatScreen > 0.5)
        {
            if (cfg._StereoMode > 1.5)
            {
                return PlayMode.Flat_3D_TB;
            }
            else if (cfg._StereoMode > 0.5)
            {
                return PlayMode.Flat_3D_LR;
            }
            else
            {
                return PlayMode.Flat_2D;
            }
        }

        if (cfg._StereoMode > 1.5)
        {
            if (cfg._ProjectionType > 2.5)
            {
                return PlayMode.FishEye_3D_TB;
            }
            else if (cfg._ProjectionType > 1.5)
            {
                return PlayMode.VR360_EAC_3D_TB;
            }
            else if (cfg._ProjectionType > 0.5)
            {
                return PlayMode.VR360_EAC_3D_TB; // 出错了
            }
            else
            {
                if (cfg._ViewAngle > 0.5)
                {
                    return PlayMode.VR360_3D_TB;
                }
                else
                {
                    return PlayMode.VR180_3D_TB;
                }
            }
        }
        else if (cfg._StereoMode > 0.5)
        {
            if (cfg._ProjectionType > 2.5)
            {
                return PlayMode.FishEye_3D_LR;
            }
            else if (cfg._ProjectionType > 1.5)
            {
                return PlayMode.VR360_EAC_3D_LR;
            }
            else if (cfg._ProjectionType > 0.5)
            {
                return PlayMode.VR360_EAC_3D_LR; // 出错了
            }
            else
            {
                if (cfg._ViewAngle > 0.5)
                {
                    return PlayMode.VR360_3D_LR;
                }
                else
                {
                    return PlayMode.VR180_3D_LR;
                }
            }
        }
        else
        {
            if (cfg._ProjectionType > 2.5)
            {
                return PlayMode.FishEye_2D;
            }
            else if (cfg._ProjectionType > 1.5)
            {
                return PlayMode.VR360_EAC_2D; // 出错了
            }
            else if (cfg._ProjectionType > 0.5)
            {
                return PlayMode.VR360_EAC_2D;
            }
            else
            {
                if (cfg._ViewAngle > 0.5)
                {
                    return PlayMode.VR360_2D;
                }
                else
                {
                    return PlayMode.VR180_2D;
                }
            }
        }
    }
}
