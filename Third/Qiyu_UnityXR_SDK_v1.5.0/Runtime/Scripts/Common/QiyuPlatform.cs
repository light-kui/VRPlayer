//=============================================================================
//
//          Copyright (c) 2022 Beijing Dreamagic Science and Technology Co.,Ltd.
//                          All Rights Reserved.
//
//=============================================================================
namespace Unity.XR.Qiyu
{
    public class QiyuPlatform
    {
        private static bool sIsAndroid;

        static QiyuPlatform()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            sIsAndroid = true;
#else
            sIsAndroid= false;
#endif
        }

        public static bool IsAndroid
        {
            get { return sIsAndroid; }
        }
    }
}