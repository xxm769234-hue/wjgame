using UnityEngine;
using WeChatWASM;

public static class GameContentWeChatRuntime
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        WX.InitSDK(result =>
        {
            if (result != 200) Debug.LogError("WeChat SDK initialization failed: " + result);
            else WX.OnMemoryWarning(warning => GameContent.RequestMemoryCleanup());
        });
#endif
    }
}
