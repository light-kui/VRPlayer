using UnityEngine;

public class AndroidUnityMessage : AndroidJavaProxy
{
    public enum ExoPlayer_PlaybackState
    {
        IDLE = 1,
        BUFFERING = 2,
        READY = 3,
        ENDED = 4
    }

    public enum ExoPlayer_PlayWhenReadyChangeReason
    {
        USER_REQUEST = 1,
        AUDIO_FOCUS_LOSS = 2,
        AUDIO_BECOMING_NOISY = 3,
        REMOTE = 4,
        END_OF_MEDIA_ITEM = 5
    }

    private readonly ExoPlayerAndroid _exoPlayerIns;

    public AndroidUnityMessage(ExoPlayerAndroid exoPlayer) : base("com.light.exoplayer.unity.IUnityMessage")
    {
        _exoPlayerIns = exoPlayer;
    }

    public void CreateOESTexture(int playerId, int textureID)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.CreateOESTexture(playerId, textureID);
        }
    }

    public void OnVideoInfoReady(int playerId, long durationMs, int width, int height)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.HandleVideoInfoReady(playerId, durationMs, width, height);
        }
    }

    public void OnPositionUpdate(int playerId, long positionMs)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.HandlePositionUpdate(playerId, positionMs);
        }
    }

    public void OnSeekCompleted(int playerId, long positionMs)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.HandleSeekCompleted(playerId, positionMs);
        }
    }

    public void OnPlayWhenReadyChanged(int playerId, bool playWhenReady, int reason)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.HandlePlayWhenReadyChanged(playerId, playWhenReady, reason);
        }
    }

    public void OnPlaybackStateChanged(int playerId, int playbackState)
    {
        if (_exoPlayerIns != null)
        {
            _exoPlayerIns.HandlePlaybackStateChanged(playerId, playbackState);
        }
    }
}
