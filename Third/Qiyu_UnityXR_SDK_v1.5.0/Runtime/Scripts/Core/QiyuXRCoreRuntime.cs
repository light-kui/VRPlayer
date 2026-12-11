//=============================================================================
//
//          Copyright (c) 2022 Beijing Dreamagic Science and Technology Co.,Ltd.
//                          All Rights Reserved.
//
//=============================================================================
using UnityEngine;
using UnityEngine.XR.Management;

namespace Unity.XR.Qiyu
{
    public class QiyuXRCoreRuntime : QiyuSingletion<QiyuXRCoreRuntime>
    {
        const string TAG = "QiyuXRCoreRuntime";
        bool running = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void AutoInit_Core()
        {
            if (QiyuPlatform.IsAndroid)
            {
                XRManagerSettings manager = XRGeneralSettings.Instance.Manager;
                if (manager.activeLoader is QiyuLoader)
                {
                    QiyuXRCoreRuntime.Instance.Register();
                }
            }
        }

        public override void Awake()
        {
            base.Awake();
            Debug.Log(TAG + " Awake");
            running = true;
        }

        public void OnDestroy()
        {
            Debug.Log(TAG + " OnDestroy");
        }

        public void Start()
        {
            Debug.Log(TAG + " Start");
        }

        public void Update()
        {
            if (running == false) return;

            QiyuXRCore.Update(Time.unscaledDeltaTime);
        }

        public void OnApplicationPause(bool pause)
        {
            Debug.Log(TAG + " OnApplicationPause:" + pause);

            if (running == false) return;

            QiyuXRCore.OnApplicationPause(pause);
        }
    }
}
