using System;
using System.Runtime.InteropServices;
using UnityEngine;

public class RenderingPlugin
{
    [DllImport("RenderingPlugin")]
    private static extern IntPtr GetRenderEventFunc();

    private int _textureID = -1; // not used, only record
    private readonly int _playerId = -1;
    private Texture2D _oesTex;

    public Texture2D OesTex => _oesTex;

    public RenderingPlugin(int _playerId)
    {
        this._playerId = _playerId;
    }

    public void IssuePluginEvent()
    {
        if (_playerId >= 0)
        {
            GL.IssuePluginEvent(GetRenderEventFunc(), _playerId);
        }
    }

    public Texture2D CreateOesTexture(int externalID)
    {
        if (_oesTex != null)
        {
            UnityEngine.Object.Destroy(_oesTex);
            _oesTex = null;
            Debug.Log("RenderingPlugin: destroyed old texture before create playerId=" + _playerId);
        }
        Debug.Log("Texture ID from Unity (player): " + externalID + " playerId: " + _playerId);
        _oesTex = Texture2D.CreateExternalTexture(1, 1, TextureFormat.RGB24, false, true, (IntPtr)externalID);
        _oesTex.wrapMode = TextureWrapMode.Clamp;
        _oesTex.filterMode = FilterMode.Bilinear;
        _textureID = externalID;
        return _oesTex;
    }

    public void ClearTexture()
    {
        if (_oesTex != null)
        {
            UnityEngine.Object.Destroy(_oesTex);
            _oesTex = null;
            Debug.Log("RenderingPlugin: ClearTexture destroyed playerId=" + _playerId);
        }
        _textureID = 0;
    }
}
