using System;
using System.Collections;
using UnityEngine;

public class ExoPlayerAndroid : MonoBehaviour
{
    public int PlayerId = 1;
    public Material screenMat2D;
    public Material screenMat180;
    public bool flipVertical = false;

    public event Action<int, int> OnVideoSizeReady;
    public event Action<bool> OnPlayStateChanged;
    public event Action<double> OnSeekCompleted;
    public event Action OnVideoFinished;
    public event Action<string> OnError;

    public bool IsPrepared { get; private set; }
    public bool IsPlaying { get; private set; }
    public int VideoWidth { get; private set; }
    public int VideoHeight { get; private set; }
    public double CurrentTime { get; private set; }
    public double Duration { get; private set; }
    public bool CanSetTime => IsPrepared && Duration > 0;

    private static readonly Vector4 DefaultEacVideoSize = new Vector4(4320f, 2160f, 1f / 4320f, 1f / 2160f);
    private static AndroidUnityMessage s_unityMessage;

    private Texture _fallbackTexture;
    private IntPtr _exoPlayerClass;
    private IntPtr _unityMessageGlobalRef;

    private IntPtr _mtdInitId;
    private IntPtr _mtdPlayId;
    private IntPtr _mtdPauseId;
    private IntPtr _mtdStopId;
    private IntPtr _mtdSeekId;

    private RenderingPlugin _renderingPlugin;
    private Coroutine _updateTextureRoutine;

    private volatile int _pendingTextureId = -1;
    private volatile bool _pendingPreparedEvent;
    private volatile bool _pendingPlayStateEvent;
    private volatile bool _pendingSeekEvent;
    private volatile bool _pendingFinishedEvent;

    private void Awake()
    {
        _fallbackTexture = Texture2D.blackTexture;
        _renderingPlugin = new RenderingPlugin(PlayerId);
        InitAndroidJni();
    }

    private void InitAndroidJni()
    {
        try
        {
            if (s_unityMessage == null)
            {
                s_unityMessage = new AndroidUnityMessage(this);
            }

            IntPtr localClass = AndroidJNI.FindClass("com/light/exoplayer/unity/UnityExoPlayer");
            _exoPlayerClass = AndroidJNI.NewGlobalRef(localClass);
            AndroidJNI.DeleteLocalRef(localClass);

            IntPtr localProxy = AndroidJNIHelper.CreateJavaProxy(s_unityMessage);
            _unityMessageGlobalRef = AndroidJNI.NewGlobalRef(localProxy);
            AndroidJNI.DeleteLocalRef(localProxy);

            _mtdInitId = AndroidJNI.GetStaticMethodID(_exoPlayerClass, "Init", "(Ljava/lang/String;Lcom/light/exoplayer/unity/IUnityMessage;I)V");
            _mtdPlayId = AndroidJNI.GetStaticMethodID(_exoPlayerClass, "Play", "(I)V");
            _mtdPauseId = AndroidJNI.GetStaticMethodID(_exoPlayerClass, "Pause", "(I)V");
            _mtdStopId = AndroidJNI.GetStaticMethodID(_exoPlayerClass, "Stop", "(I)V");
            _mtdSeekId = AndroidJNI.GetStaticMethodID(_exoPlayerClass, "Seek", "(ID)V");
        }
        catch (Exception e)
        {
            Debug.LogError($"[ExoPlayerAndroid] JNI init err: {e.Message}");
            OnError?.Invoke(e.Message);
        }
    }

    private IEnumerator CallPluginAtEndOfFrames()
    {
        var waitFrame = new WaitForEndOfFrame();
        while (true)
        {
            yield return waitFrame;
            _renderingPlugin?.IssuePluginEvent();
        }
    }

    public void CreateOESTexture(int playerId, int textureId)
    {
        if (playerId != PlayerId) return;
        _pendingTextureId = textureId;
    }

    public void HandleVideoInfoReady(int playerId, long durationMs, int width, int height)
    {
        if (playerId != PlayerId) return;
        Duration = durationMs > 0 ? (durationMs / 1000.0) : 0.0;
        if (width > 0 && height > 0)
        {
            VideoWidth = width;
            VideoHeight = height;
        }
        _pendingPreparedEvent = true;
    }

    public void HandlePositionUpdate(int playerId, long positionMs)
    {
        if (playerId != PlayerId) return;
        CurrentTime = positionMs / 1000.0;
    }

    public void HandleSeekCompleted(int playerId, long positionMs)
    {
        if (playerId != PlayerId) return;
        CurrentTime = positionMs / 1000.0;
        _pendingSeekEvent = true;
    }

    public void HandlePlayWhenReadyChanged(int playerId, bool playWhenReady, int reason)
    {
        if (playerId != PlayerId) return;
        IsPlaying = playWhenReady;
        _pendingPlayStateEvent = true;
    }

    public void HandlePlaybackStateChanged(int playerId, int playbackState)
    {
        if (playerId != PlayerId) return;

        var state = (AndroidUnityMessage.ExoPlayer_PlaybackState)playbackState;
        if (state == AndroidUnityMessage.ExoPlayer_PlaybackState.READY)
        {
            IsPrepared = true;
        }
        else if (state == AndroidUnityMessage.ExoPlayer_PlaybackState.ENDED)
        {
            IsPlaying = false;
            _pendingPlayStateEvent = true;
            _pendingFinishedEvent = true;
        }
    }

    private void Update()
    {
        DrainPendingCreateOes();
        UpdateTexture();
        DispatchMainThreadEvents();
    }

    private void DrainPendingCreateOes()
    {
        int texId = _pendingTextureId;
        if (texId < 0) return;
        _pendingTextureId = -1;

        if (_renderingPlugin == null)
        {
            _renderingPlugin = new RenderingPlugin(PlayerId);
        }
        _renderingPlugin.CreateOesTexture(texId);
        Play();
    }

    private void UpdateTexture()
    {
        if (screenMat2D == null && screenMat180 == null) return;

        Texture tex = _renderingPlugin?.OesTex;
        Texture targetTex = tex != null ? tex : _fallbackTexture;

        if (screenMat2D != null && screenMat2D.mainTexture != targetTex)
        {
            float flipVal = (tex != null && flipVertical) ? 1.0f : 0.0f;
            screenMat2D.mainTexture = targetTex;
            screenMat2D.SetFloat("_FlipY", flipVal);
            screenMat2D.SetVector("_VideoSize", DefaultEacVideoSize);
        }
        if (screenMat180 != null && screenMat180.mainTexture != targetTex)
        {
            float flipVal = (tex != null && flipVertical) ? 1.0f : 0.0f;
            screenMat180.mainTexture = targetTex;
            screenMat180.SetFloat("_FlipY", flipVal);
            screenMat180.SetVector("_VideoSize", DefaultEacVideoSize);
        }
    }

    private void DispatchMainThreadEvents()
    {
        if (_pendingPreparedEvent)
        {
            _pendingPreparedEvent = false;
            OnVideoSizeReady?.Invoke(VideoWidth, VideoHeight);
        }
        if (_pendingPlayStateEvent)
        {
            _pendingPlayStateEvent = false;
            OnPlayStateChanged?.Invoke(IsPlaying);
        }
        if (_pendingSeekEvent)
        {
            _pendingSeekEvent = false;
            OnSeekCompleted?.Invoke(CurrentTime);
        }
        if (_pendingFinishedEvent)
        {
            _pendingFinishedEvent = false;
            OnVideoFinished?.Invoke();
        }
    }

    public void PlayUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return;

        IsPrepared = false;
        IsPlaying = false;
        VideoWidth = 0;
        VideoHeight = 0;
        CurrentTime = 0.0;
        Duration = 0.0;

        if (_renderingPlugin == null)
        {
            _renderingPlugin = new RenderingPlugin(PlayerId);
        }

        if (_exoPlayerClass == IntPtr.Zero || _mtdInitId == IntPtr.Zero) return;

        IntPtr urlJStr = AndroidJNI.NewStringUTF(url);
        jvalue[] initArgs = new jvalue[3];
        initArgs[0].l = urlJStr;
        initArgs[1].l = _unityMessageGlobalRef;
        initArgs[2].i = PlayerId;
        AndroidJNI.CallStaticVoidMethod(_exoPlayerClass, _mtdInitId, initArgs);
        AndroidJNI.DeleteLocalRef(urlJStr);

        if (_updateTextureRoutine == null)
        {
            _updateTextureRoutine = StartCoroutine(CallPluginAtEndOfFrames());
        }
    }

    public void Play()
    {
        if (_exoPlayerClass == IntPtr.Zero || _mtdPlayId == IntPtr.Zero) return;
        jvalue[] args = new jvalue[1];
        args[0].i = PlayerId;
        AndroidJNI.CallStaticVoidMethod(_exoPlayerClass, _mtdPlayId, args);
    }

    public void Pause()
    {
        if (_exoPlayerClass == IntPtr.Zero || _mtdPauseId == IntPtr.Zero) return;
        jvalue[] args = new jvalue[1];
        args[0].i = PlayerId;
        AndroidJNI.CallStaticVoidMethod(_exoPlayerClass, _mtdPauseId, args);
    }

    public void Stop()
    {
        if (_exoPlayerClass != IntPtr.Zero && _mtdStopId != IntPtr.Zero)
        {
            jvalue[] args = new jvalue[1];
            args[0].i = PlayerId;
            AndroidJNI.CallStaticVoidMethod(_exoPlayerClass, _mtdStopId, args);
        }
        IsPrepared = false;
        IsPlaying = false;
        _renderingPlugin?.ClearTexture();
    }

    public void SeekSeconds(double targetSeconds)
    {
        if (!CanSetTime) return;
        double clamped = Math.Max(0.0, Math.Min(targetSeconds, Duration));
        double percent = Duration > 0 ? (clamped / Duration) : 0.0;
        if (_exoPlayerClass == IntPtr.Zero || _mtdSeekId == IntPtr.Zero) return;
        jvalue[] args = new jvalue[2];
        args[0].i = PlayerId;
        args[1].d = percent;
        AndroidJNI.CallStaticVoidMethod(_exoPlayerClass, _mtdSeekId, args);
        CurrentTime = clamped;
    }

    private void OnDestroy()
    {
        Stop();
        if (_unityMessageGlobalRef != IntPtr.Zero)
        {
            AndroidJNI.DeleteGlobalRef(_unityMessageGlobalRef);
            _unityMessageGlobalRef = IntPtr.Zero;
        }
        if (_exoPlayerClass != IntPtr.Zero)
        {
            AndroidJNI.DeleteGlobalRef(_exoPlayerClass);
            _exoPlayerClass = IntPtr.Zero;
        }
    }
}