using System;
using UnityEngine;
using UnityEngine.Video;

[RequireComponent(typeof(VideoPlayer))]
[RequireComponent(typeof(ExoPlayerAndroid))]
public class PlayerControl : MonoBehaviour
{
    [Header("直出屏幕材质球 (拖入 ScreenMat2D 和 ScreenMat180)")]
    public Material screenMat2D;
    public Material screenMat180;

    [Header("PC 编辑器调试专用 RenderTexture (拖入 VideoRT)")]
    public RenderTexture VideoRT;

    [Header("ExoPlayer 垂直翻转修正 (若画面上下颠倒可切换此项)")]
    public bool flipExoVertical = false;

    public event Action<int, int> OnVideoPrepared;
    public event Action OnVideoFinished;
    public event Action<string> OnVideoError;
    public event Action<bool> OnPlayStateChanged;

    public int VideoWidth { get; private set; }
    public int VideoHeight { get; private set; }
    public bool IsSeeking { get; private set; }

    private VideoPlayer _videoPlayer;
    private ExoPlayerAndroid _exoPlayer;

#if UNITY_ANDROID && !UNITY_EDITOR
    public bool IsPrepared => _exoPlayer != null && _exoPlayer.IsPrepared;
    public bool IsPlaying => _exoPlayer != null && _exoPlayer.IsPlaying;
    public bool CanSetTime => _exoPlayer != null && _exoPlayer.CanSetTime;
    public double CurrentTime => _exoPlayer != null ? _exoPlayer.CurrentTime : 0.0;
    public double Duration => _exoPlayer != null ? _exoPlayer.Duration : 0.0;
#else
    public bool IsPrepared => _videoPlayer != null && _videoPlayer.isPrepared;
    public bool IsPlaying => _videoPlayer != null && _videoPlayer.isPlaying;
    public bool CanSetTime => _videoPlayer != null && _videoPlayer.canSetTime;
    public double CurrentTime => _videoPlayer != null ? _videoPlayer.time : 0.0;
    public double Duration => _videoPlayer != null ? _videoPlayer.length : 0.0;
#endif

    void Awake()
    {
        IsSeeking = false;
        _videoPlayer = GetComponent<VideoPlayer>();
        _exoPlayer = GetComponent<ExoPlayerAndroid>();
        _videoPlayer.playOnAwake = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        _videoPlayer.enabled = false;
        _exoPlayer.enabled = true;

        _exoPlayer.screenMat2D = screenMat2D;
        _exoPlayer.screenMat180 = screenMat180;
        _exoPlayer.flipVertical = flipExoVertical;

        _exoPlayer.OnVideoSizeReady += (w, h) =>
        {
            VideoWidth = w;
            VideoHeight = h;
            OnVideoPrepared?.Invoke(w, h);
        };
        _exoPlayer.OnPlayStateChanged += (playing) =>
        {
            OnPlayStateChanged?.Invoke(playing);
        };
        _exoPlayer.OnSeekCompleted += (curTime) =>
        {
            IsSeeking = false;
        };
        _exoPlayer.OnVideoFinished += () =>
        {
            OnVideoFinished?.Invoke();
        };
        _exoPlayer.OnError += (msg) =>
        {
            OnVideoError?.Invoke(msg);
        };
#else
        _exoPlayer.enabled = false;
        _videoPlayer.enabled = true;
        _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        _videoPlayer.targetTexture = VideoRT;

        _videoPlayer.prepareCompleted += (vp) =>
        {
            int w = vp.texture != null ? vp.texture.width : (int)vp.width;
            int h = vp.texture != null ? vp.texture.height : (int)vp.height;
            VideoWidth = w;
            VideoHeight = h;

            if (screenMat2D != null)
            {
                screenMat2D.mainTexture = VideoRT;
                screenMat2D.SetFloat("_FlipY", 0.0f);
            }
            if (screenMat180 != null)
            {
                screenMat180.mainTexture = VideoRT;
                screenMat180.SetFloat("_FlipY", 0.0f);
            }

            OnVideoPrepared?.Invoke(w, h);
            OnPlayStateChanged?.Invoke(true);
        };

        _videoPlayer.loopPointReached += (vp) =>
        {
            OnPlayStateChanged?.Invoke(false);
            OnVideoFinished?.Invoke();
        };

        _videoPlayer.seekCompleted += (vp) =>
        {
            IsSeeking = false;
        };
        _videoPlayer.errorReceived += (vp, msg) =>
        {
            OnVideoError?.Invoke(msg);
        };
#endif
    }

    public void PlayUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        VideoWidth = 0;
        VideoHeight = 0;

#if UNITY_ANDROID && !UNITY_EDITOR
        _exoPlayer.PlayUrl(url);
#else
        _videoPlayer.targetTexture = VideoRT;
        _videoPlayer.url = url;
        _videoPlayer.Prepare();
        _videoPlayer.Play();
#endif
    }

    public void Play()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        _exoPlayer.Play();
#else
        if (_videoPlayer.isPrepared)
        {
            _videoPlayer.Play();
            OnPlayStateChanged?.Invoke(true);
        }
#endif
    }

    public void Pause()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        _exoPlayer.Pause();
#else
        if (_videoPlayer.isPrepared)
        {
            _videoPlayer.Pause();
            OnPlayStateChanged?.Invoke(false);
        }
#endif
    }

    public void TogglePlayPause()
    {
        if (IsPlaying)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    public void SeekSeconds(double targetSeconds)
    {
        if (!CanSetTime) return;
        IsSeeking = true;
        double clamped = Math.Max(0.0, Math.Min(targetSeconds, Duration));
#if UNITY_ANDROID && !UNITY_EDITOR
        _exoPlayer.SeekSeconds(clamped);
#else
        _videoPlayer.time = clamped;
#endif
    }

    public void Stop()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        _exoPlayer.Stop();
#else
        _videoPlayer.Stop();
#endif
    }

    void OnDestroy()
    {
        Stop();
    }
}
