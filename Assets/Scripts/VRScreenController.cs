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
    [System.Serializable]
    public class VideoItem
    {
        public string name;
        public string url;
        public ModeControl.VideoConfig config;
    }

    [System.Serializable]
    private class VideoItemListWrapper
    {
        public List<VideoItem> data;
    }

    [Header("主面板与设置/选片弹窗")]
    public GameObject controlPanelObj;
    public Text currentTitleText;
    public GameObject playlistPanelObj;
    public Transform playlistContentParent; // ScrollView 下的 Content 物体
    public GameObject videoItemPrefab;
    public Button playlistToggleBtn;

    [Header("列表高亮颜色")]
    public Color normalItemColor = new Color(0.15f, 0.18f, 0.25f, 1.0f);
    public Color highlightItemColor = new Color(0.0f, 0.55f, 0.95f, 1.0f);

    [Header("播放控制按钮与图标")]
    public Button playPauseBtn;
    public Image playPauseBtnIcon;
    public Sprite playSprite;
    public Sprite pauseSprite;
    public Button rewindBtn;
    public Button forwardBtn;

    [Header("进度条与距离")]
    public Slider progressSlider;
    public SliderDragHandler progressDragHandler;
    public Text timeText;

    [Header("网络流媒体与远程列表配置")]
    public string playlistApiUrl = "http://192.168.2.100:8080/api/playlist";
    public string playConfigApiUrl = "http://192.168.2.100:8080/api/config?name=";

    [Header("统一播放器控制器")]
    public PlayerControl playerControl;

    [Header("模式选择面板")]
    public ModeControl modeControl;

    [Header("拖入头显主摄像机 (CenterEyeAnchor / Main Camera)")]
    public Transform vrCamera;

    [Header("拖入包裹视频球幕和 2D 巨幕的统一父节点")]
    public Transform screenRoot;

    private float _lastReqNetTime = -1.0f;
    private float _lastUpdateTime = -1.0f;

    private readonly List<GameObject> _totalObjList = new List<GameObject>();
    private int _localListCount = -1;
    private int _curHighLightIndex = -1;
    private bool _isDraggingProgress = false;
    private float _inputCooldown = 0f;

    private float pollIntervalSeconds = 2.0f;
    private int maxPollAttempts = 30;

    private Coroutine _pollCoroutine;
    private UnityWebRequest _currentRequest;
    private string _currentPollingVideoName;

    private void Awake()
    {
        if (playerControl != null)
        {
            playerControl.OnVideoPrepared += (w, h) =>
            {
                if (modeControl != null)
                    modeControl.UpdateScreen2DAspect(w, h);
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

    private void Start()
    {
        if (playlistPanelObj != null) playlistPanelObj.SetActive(false);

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
            using UnityWebRequest request = UnityWebRequest.Get(playlistApiUrl);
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
                AddOrUpdateOneVideoItem(index, list[index]);
            }
        }
        else
        {
            // 追加或更新,为网络列表
            for (int index = 0; index < list.Count; index++)
            {
                AddOrUpdateOneVideoItem(index + _localListCount, list[index]);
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

    private void AddOrUpdateOneVideoItem(int index, VideoItem item)
    {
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

        if (itemObj.TryGetComponent<Button>(out var itemBtn))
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
        if (item.config != null && item.config.status == "ready")
        {
            modeControl.SetVideoConfig(item.config);
        }
        else
        {
            if (item.url != null && item.url.StartsWith("http://192.")) // 是本地url
            {
                FetchAndApplyConfig(item.name);
            }
        }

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

        if (!nextState)
        {
            if (playlistPanelObj != null) playlistPanelObj.SetActive(false);
        }
        if (modeControl != null)
            modeControl.SetForceMono(nextState);
    }

    public void Seek(double seconds)
    {
        if (playerControl == null || !playerControl.CanSetTime) return;
        playerControl.SeekSeconds(playerControl.CurrentTime + seconds);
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
        screenRoot.SetPositionAndRotation(vrCamera.position, vrCamera.rotation);
    }

    public void StopPollingConfig()
    {
        _currentPollingVideoName = null;

        if (_pollCoroutine != null)
        {
            StopCoroutine(_pollCoroutine);
            _pollCoroutine = null;
        }

        if (_currentRequest != null)
        {
            _currentRequest.Abort();
            _currentRequest.Dispose();
            _currentRequest = null;
        }
    }

    private void OnDestroy()
    {
        StopPollingConfig();
    }

    public void FetchAndApplyConfig(string videoFileName)
    {
        StopPollingConfig();

        if (string.IsNullOrEmpty(videoFileName)) return;

        _currentPollingVideoName = videoFileName;
        _pollCoroutine = StartCoroutine(PollConfigCoroutine(videoFileName));
    }

    private IEnumerator PollConfigCoroutine(string videoFileName)
    {
        string requestUrl = playConfigApiUrl + UnityWebRequest.EscapeURL(videoFileName);
        for (int attempt = 0; attempt < maxPollAttempts; attempt++)
        {
            if (_currentPollingVideoName != videoFileName) yield break;

            _currentRequest = UnityWebRequest.Get(requestUrl);
            _currentRequest.timeout = 5;

            yield return _currentRequest.SendWebRequest();

            if (_currentPollingVideoName != videoFileName || _currentRequest == null)
            {
                yield break;
            }

            if (_currentRequest.result == UnityWebRequest.Result.Success)
            {
                string json = _currentRequest.downloadHandler.text;
                _currentRequest.Dispose();
                _currentRequest = null;

                ModeControl.VideoConfig cfg = JsonUtility.FromJson<ModeControl.VideoConfig>(json);
                if (cfg != null)
                {
                    if (cfg.status == "ready")
                    {
                        modeControl.SetVideoConfig(cfg);
                        Debug.Log($"[AutoConfig] 已自动应用视频配置: {videoFileName}");
                        _currentPollingVideoName = null;
                        _pollCoroutine = null;
                        yield break;
                    }
                    else if (cfg.status == "error")
                    {
                        Debug.LogWarning($"[AutoConfig] 服务端分析该视频失败，停止轮询: {videoFileName}");
                        _currentPollingVideoName = null;
                        _pollCoroutine = null;
                        yield break;
                    }
                }
            }
            else
            {
                Debug.LogWarning($"[AutoConfig] 请求配置接口失败 ({_currentRequest.error})，稍后重试...");
                _currentRequest.Dispose();
                _currentRequest = null;
            }

            yield return new WaitForSeconds(pollIntervalSeconds);
        }

        if (_currentPollingVideoName == videoFileName)
        {
            Debug.LogWarning($"[AutoConfig] 轮询超时，未获取到 {videoFileName} 的就绪配置。");
            _currentPollingVideoName = null;
            _pollCoroutine = null;
        }
    }
}
