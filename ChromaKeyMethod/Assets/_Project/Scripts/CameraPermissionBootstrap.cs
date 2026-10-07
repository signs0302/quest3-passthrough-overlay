using UnityEngine;

namespace PassthroughCameraSamples
{
    /// <summary>
    /// カメラ権限(HEADSET_CAMERA / CAMERA)を起動時に要求するブートストラップ。
    ///
    /// MRUK の PassthroughCameraAccess は権限を要求しないため、
    /// シーンのロード後に PassthroughCameraPermissions で要求する。
    /// GameObject を起動時に生成して使うため、シーン配線は不要。
    /// </summary>
    public static class CameraPermissionBootstrap
    {
#if UNITY_ANDROID
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RequestCameraPermissions()
        {
            var go = new GameObject(nameof(CameraPermissionBootstrap) + "_Requester");
            Object.DontDestroyOnLoad(go);

            var permissions = go.AddComponent<PassthroughCameraPermissions>();
            // クロマキー方式では Scene API を使わないため、追加の Scene permission を外す。
            permissions.PermissionRequestsOnStartup.Clear();
            permissions.AskCameraPermissions();
        }
#endif
    }
}
