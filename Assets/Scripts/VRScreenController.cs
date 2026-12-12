using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.XR;

public class VRScreenController : MonoBehaviour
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

    [System.Serializable]
    public class VideoItem
    {
        public string name;
        public string url;
    }

    [System.Serializable]
    private class VideoItemListWrapper
    {
        public List<VideoItem> data;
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

    [Header("主面板与设置/选片弹窗")]
    public GameObject controlPanelObj;
    public Text currentTitleText;
    public GameObject playlistPanelObj;
    public Transform playlistContentParent; // ScrollView 下的 Content 物体
    public GameObject videoItemPrefab;
    public Button playlistToggleBtn;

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

    [Header("列表与按钮高亮颜色")]
    public Color normalItemColor = new Color(0.15f, 0.18f, 0.25f, 1.0f);
    public Color highlightItemColor = new Color(0.0f, 0.55f, 0.95f, 1.0f);

    [Header("播放控制按钮与图标")]
    public Button playPauseBtn;
    public Image playPauseBtnIcon;
    public Sprite playSprite;
    public Sprite pauseSprite;
    public Button rewindBtn;
    public Button forwardBtn;

    [Header("进度条与距离/缩放滑块")]
    public Slider progressSlider;
    public SliderDragHandler progressDragHandler;
    public Text timeText;
    public Button decreaseBtn;
    public Button increaseBtn;
    public Text distanceText;

    [Header("步进与范围设置")]
    public float distanceStep = 0.5f;     // 巨幕距离每次调节 0.5 米
    public float minDistance = 3.0f;
    public float maxDistance = 15.0f;
    public float zoomStep = 0.05f;        // 全景缩放每次调节 0.05x
    public float maxZoom = 1.50f;

    [Header("网络流媒体与远程列表配置")]
    public string playlistApiUrl = "http://192.168.2.100:8080/api/playlist";

    [Header("统一播放器控制器")]
    public PlayerControl playerControl;

    [Header("拖入头显主摄像机 (CenterEyeAnchor / Main Camera)")]
    public Transform vrCamera;

    [Header("拖入包裹视频球幕和 2D 巨幕的统一父节点")]
    public Transform screenRoot;

    private float _lastReqNetTime = -1.0f;
    private float _lastUpdateTime = -1.0f;

    private List<GameObject> _totalObjList = new List<GameObject>();
    private int _localListCount = -1;
    private int _curHighLightIndex = -1;
    private bool _isDraggingProgress = false;
    private PlayMode _currentMode = PlayMode.Flat_2D;
    private float _inputCooldown = 0f;
    private float _currentDistance;
    private float _currentZoom = 1.0f;

    void Awake()
    {
        if (playerControl != null)
        {
            playerControl.OnVideoPrepared += (w, h) =>
            {
                UpdateScreen2DAspect(_currentMode, w, h);
            };
            playerControl.OnPlayStateChanged += (isPlaying) =>
            {
                UpdatePlayButtonIcon(isPlaying);
            };
            playerControl.OnVideoFinished += () =>
            {
                UpdatePlayButtonIcon(false);
            };
            playerControl.OnVideoError += (msg) =>
            {
                if (currentTitleText != null)
                    currentTitleText.text = $"播放错误: {msg}";
            };
        }

        BindUIEvents();
    }

    void Start()
    {
        _currentDistance = defaultDistance;
        _currentZoom = 1.0f;

        if (playlistPanelObj != null) playlistPanelObj.SetActive(false);

        SetPlayMode(PlayMode.Flat_2D);

#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(Permission.ExternalStorageRead))
        {
            Permission.RequestUserPermission(Permission.ExternalStorageRead);
            Invoke(nameof(InitVideoLibrary), 1.5f);
        }
        else
        {
            InitVideoLibrary();
        }
#else
        InitVideoLibrary();
#endif
    }

    private void InitVideoLibrary()
    {
        List<VideoItem> localList = ScanLocalVideos();
        BuildPlaylistUI(localList);

        ReqNetPlaylist();
    }

    private void ReqNetPlaylist()
    {
        if (_lastReqNetTime < 0.0f || Time.unscaledTime - _lastReqNetTime > 10.0f)
        {
            _lastReqNetTime = Time.unscaledTime;
            StartCoroutine(FetchRemotePlaylist());
        }
    }

    private IEnumerator FetchRemotePlaylist()
    {
        Debug.Log("FetchRemotePlaylist");
        if (!string.IsNullOrEmpty(playlistApiUrl))
        {
            using (UnityWebRequest request = UnityWebRequest.Get(playlistApiUrl))
            {
                request.timeout = 5;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.ConnectionError
                    && request.result != UnityWebRequest.Result.ProtocolError)
                {
                    string rawJson = request.downloadHandler.text.Trim();
                    VideoItemListWrapper wrapper = JsonUtility.FromJson<VideoItemListWrapper>(rawJson);
                    if (wrapper != null && wrapper.data != null && wrapper.data.Count > 0)
                    {
                        // 合并远程列表后，重新刷新选片列表 UI
                        BuildPlaylistUI(wrapper.data);
                    }
                }
                else
                {
                    Debug.LogWarning($"VRScreenController FetchRemotePlaylist err: {request.error}");
                    if (_totalObjList.Count == 0 && currentTitleText != null)
                        currentTitleText.text = $"列表加载失败: {request.error}";
                }
            }
        }
        else if (_totalObjList.Count == 0 && currentTitleText != null)
        {
            currentTitleText.text = "未找到本地视频 (请检查存储权限或Movies目录)";
        }
    }

    private void BuildPlaylistUI(List<VideoItem> list)
    {
        if (playlistContentParent == null || videoItemPrefab == null) return;

        if (_localListCount < 0) // 初始情况，为本地列表
        {
            _localListCount = list.Count;
            foreach (Transform child in playlistContentParent)
            {
                Destroy(child.gameObject);
            }
            foreach (GameObject child in _totalObjList)
            {
                Destroy(child);
            }
            _totalObjList.Clear();

            for (int index = 0; index < list.Count; index++)
            {
                addOrUpdateOneVideoItem(index, list[index]);
            }
        }
        else
        {
            // 追加或更新,为网络列表
            for (int index = 0; index < list.Count; index++)
            {
                addOrUpdateOneVideoItem(index + _localListCount, list[index]);
            }

            // 更新后，列表变少，隐藏多余的列表对象
            for (int index = _localListCount + list.Count; index < _totalObjList.Count; index++)
            {
                _totalObjList[index].SetActive(false);
            }
        }

        if (_totalObjList.Count > 0)
        {
            if (currentTitleText != null)
                currentTitleText.text = $"共加载 {_totalObjList.Count} 个视频，请在列表中选择";
            if (playlistPanelObj != null)
                playlistPanelObj.SetActive(true);
        }
    }

    private void addOrUpdateOneVideoItem(int index, VideoItem item) {
        GameObject itemObj = null;
        if (index >= _totalObjList.Count)
        {
            itemObj = Instantiate(videoItemPrefab, playlistContentParent);
            _totalObjList.Add(itemObj);
        }
        else
        {
            itemObj = _totalObjList[index];
        }

        Text itemText = itemObj.GetComponentInChildren<Text>();
        if (itemText != null)
        {
            itemText.text = item.name;
        }

        Button itemBtn = itemObj.GetComponent<Button>();
        if (itemBtn != null)
        {
            itemBtn.onClick.RemoveAllListeners();
            itemBtn.onClick.AddListener(() =>
            {
                PlayVideo(index, item);
            });
        }
        itemObj.SetActive(true);
    }

    private void PlayVideo(int index, VideoItem item)
    {
        if (playerControl == null) return;
        if (index >= _totalObjList.Count) return;

        playerControl.PlayUrl(item.url);
        if (currentTitleText != null)
        {
            currentTitleText.text = item.name;
        }

        // 恢复之前的按钮颜色
        if (_curHighLightIndex >= 0 && _curHighLightIndex < _totalObjList.Count)
        {
            Image itemBg = _totalObjList[_curHighLightIndex].GetComponent<Image>();
            itemBg.color = normalItemColor;
        }

        // 设置当前按钮高亮
        _curHighLightIndex = index;
        if (_curHighLightIndex >= 0 && _curHighLightIndex < _totalObjList.Count)
        {
            Image itemBg = _totalObjList[_curHighLightIndex].GetComponent<Image>();
            itemBg.color = highlightItemColor;
        }
        if (playlistPanelObj != null) playlistPanelObj.SetActive(false);
    }

    void Update()
    {
#if UNITY_EDITOR
        if (UnityEngine.InputSystem.Keyboard.current.hKey.wasPressedThisFrame) ToggleControlPanel();
        if (UnityEngine.InputSystem.Keyboard.current.rKey.wasPressedThisFrame) RecenterView();
#endif
        HandleVRControllerInput();

        if (_lastUpdateTime < 0.0f || Time.unscaledTime - _lastUpdateTime > 1.0f)
        {
            _lastUpdateTime = Time.unscaledTime;
            if (playerControl != null 
                && !playerControl.IsSeeking
                && playerControl.IsPrepared 
                && playerControl.Duration > 0 
                && !_isDraggingProgress)
            {
                if (progressSlider != null)
                {
                    progressSlider.value = (float)(playerControl.CurrentTime / playerControl.Duration);
                }
                UpdateTimeDisplay(playerControl.CurrentTime, playerControl.Duration);
            }
        }
    }

    private void HandleVRControllerInput()
    {
        if (_inputCooldown > 0f) _inputCooldown -= Time.deltaTime;

        // 获取右手柄设备
        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (rightHand.isValid)
        {
            // 按下 A 键（primaryButton）：播放 / 暂停切换
            if (rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out bool aPressed) && aPressed)
            {
                if (_inputCooldown <= 0f)
                {
                    TogglePlayPause();
                    _inputCooldown = 0.3f;
                }
            }

            // 按下 B 键（secondaryButton）：显示 / 隐藏控制面板
            if (rightHand.TryGetFeatureValue(CommonUsages.secondaryButton, out bool bPressed) && bPressed)
            {
                if (_inputCooldown <= 0f)
                {
                    ToggleControlPanel();
                    _inputCooldown = 0.3f;
                }
            }

            // 左右拨动右摇杆（primary2DAxis）：快进 / 快退 10 秒
            if (rightHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick))
            {
                if (_inputCooldown <= 0f)
                {
                    if (stick.x > 0.7f)
                    {
                        Seek(10.0);
                        _inputCooldown = 0.4f;
                    }
                    else if (stick.x < -0.7f)
                    {
                        Seek(-10.0);
                        _inputCooldown = 0.4f;
                    }
                }
            }

            if (rightHand.TryGetFeatureValue(CommonUsages.gripButton, out bool tPressed) && tPressed)
            {
                RecenterView();
            }
        }
    }

    private void BindUIEvents()
    {
#if UNITY_EDITOR
        controlPanelObj.transform.localPosition = new Vector3(0.0f, -0.5f, 2.2f);
#endif
        if (playPauseBtn != null)
            playPauseBtn.onClick.AddListener(TogglePlayPause);

        if (rewindBtn != null)
            rewindBtn.onClick.AddListener(() => Seek(-10.0));

        if (forwardBtn != null)
            forwardBtn.onClick.AddListener(() => Seek(10.0));

        if (playlistToggleBtn != null)
        {
            playlistToggleBtn.onClick.AddListener(() =>
            {
                if (playlistPanelObj != null)
                {
                    bool nextState = !playlistPanelObj.activeSelf;
                    if (nextState)
                    {
                        ReqNetPlaylist();
                    }
                    playlistPanelObj.SetActive(nextState);
                }
            });
        }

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

        if (decreaseBtn != null)
            decreaseBtn.onClick.AddListener(() => AdjustDistanceOrZoom(_currentMode , -1));

        if (increaseBtn != null)
            increaseBtn.onClick.AddListener(() => AdjustDistanceOrZoom(_currentMode, 1));

        if (progressDragHandler != null)
        {
            progressDragHandler.onBeginDrag = () => { _isDraggingProgress = true; };
            progressDragHandler.onEndDrag = () =>
            {
                _isDraggingProgress = false;
                if (playerControl != null && playerControl.CanSetTime && progressSlider != null)
                {
                    playerControl.SeekSeconds(progressSlider.value * playerControl.Duration);
                }
            };
        }

        if (progressSlider != null)
        {
            progressSlider.onValueChanged.AddListener((val) =>
            {
                if (_isDraggingProgress && playerControl.Duration > 0)
                {
                    UpdateTimeDisplay(val * playerControl.Duration, playerControl.Duration);
                }
            });
        }
    }

    private List<VideoItem> ScanLocalVideos()
    {
        List<VideoItem> localList = new List<VideoItem>();
#if UNITY_ANDROID && !UNITY_EDITOR
        string[] folders = { 
            "/storage/emulated/0/Movies", 
            "/storage/emulated/0/Download", 
            "/storage/emulated/0/DCIM",
            "/storage/emulated/0/Videos"
        };
#else
    string[] folders = { @"Z:\test\" };
#endif

        foreach (string folder in folders)
        {
            if (Directory.Exists(folder))
            {
                foreach (string file in Directory.GetFiles(folder))
                {
                    string ext = Path.GetExtension(file).ToLower();
                    if (ext == ".mp4" || ext == ".flv" || ext == ".mkv" || ext == ".mov" || ext == ".avi" || ext == ".webm")
                    {
                        var uri = new Uri(file); // folder 是绝对路径，file也是，不用再获取绝对路径
                        localList.Add(new VideoItem
                        {
                            
                            name = Path.GetFileName(file),
                            url = uri.AbsoluteUri
                        });
                    }
                }
            }
        }
        return localList;
    }

    private void UpdateScreen2DAspect(PlayMode mode)
    {
        if (playerControl == null || !playerControl.IsPrepared) return;
        UpdateScreen2DAspect(mode, playerControl.VideoWidth, playerControl.VideoHeight);
    }

    /// 接收视频实际分辨率并自适应调整 2D 巨幕网格比例（兼容普通 2D、左右 3D、上下 3D）
    private void UpdateScreen2DAspect(PlayMode mode, int videoWidth, int videoHeight)
    {
        if (screen2DObj == null || videoWidth <= 0 || videoHeight <= 0) return;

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
        Button button = null;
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

        Image bg = button.GetComponent<Image>();
        if (bg != null)
        {
            bg.color = isHighlighted ? highlightItemColor : normalItemColor;
        }
    }

    public void TogglePlayPause()
    {
        if (playerControl == null || !playerControl.IsPrepared) return;
        playerControl.TogglePlayPause();
    }

    private void UpdatePlayButtonIcon(bool isPlaying)
    {
        if (playPauseBtnIcon != null)
        {
            playPauseBtnIcon.sprite = isPlaying ? pauseSprite : playSprite;
        }
    }

    public void ToggleControlPanel()
    {
        if (controlPanelObj == null) return;
        bool nextState = !controlPanelObj.activeSelf;
        controlPanelObj.SetActive(nextState);

        float forceMonoVal = 1.0f;
        if (!nextState)
        {
            forceMonoVal = 0.0f;
            if (playlistPanelObj != null) playlistPanelObj.SetActive(false);
        }
        if (screenMat2D != null) screenMat2D.SetFloat("_ForceMono", forceMonoVal);
        if (screenMat180 != null) screenMat180.SetFloat("_ForceMono", forceMonoVal);
    }

    public void Seek(double seconds)
    {
        if (playerControl == null || !playerControl.CanSetTime) return;
        playerControl.SeekSeconds(playerControl.CurrentTime + seconds);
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
            float minZoom = 1.00f;
            if (mode == PlayMode.VR180_3D_LR || mode == PlayMode.VR180_3D_TB)
            {
                minZoom = 0.50f;
            }
            _currentZoom = Mathf.Clamp(_currentZoom + direction * zoomStep, minZoom, maxZoom);
            _currentZoom = Mathf.Round(_currentZoom * 100f) / 100f;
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
            }
            if (distanceText != null)
                distanceText.text = $"{_currentZoom:F2}x";
        }
    }

    private void UpdateTimeDisplay(double current, double total)
    {
        if (timeText == null) return;
        timeText.text = $"{FormatSeconds(current)} / {FormatSeconds(total)}";
    }

    private string FormatSeconds(double sec)
    {
        int totalSec = Mathf.FloorToInt((float)sec);
        int mins = totalSec / 60;
        int secs = totalSec % 60;
        return $"{mins:D2}:{secs:D2}";
    }

    private void RecenterView()
    {
        if (vrCamera == null || screenRoot == null) return;
        screenRoot.position = vrCamera.position;
        screenRoot.rotation = vrCamera.rotation;
    }
}
