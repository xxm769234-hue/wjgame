using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public sealed class PlayerFeatureAccess : MonoBehaviour
{
    private static PlayerFeatureAccess instance;
    private static PlayerFeaturesSnapshot snapshot;
    private static int ownerId;
    private static string ownerToken;
    private static string unavailableReason = "正在读取功能开放状态";
    private bool running;
    private bool queued;
    private int revision;
    private int observedLevel;
    private int observedStage;
    private float nextCheck;
    private float nextRefresh;
    private int consecutiveFailures;
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        snapshot = null;
        ownerId = 0;
        ownerToken = null;
        Changed = null;
        unavailableReason = "正在读取功能开放状态";
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (instance != null) return;
        instance = new GameObject("Player Feature Access").AddComponent<PlayerFeatureAccess>();
        DontDestroyOnLoad(instance.gameObject);
        instance.CheckSession();
    }

    public static bool IsUnlocked(string featureCode)
    {
        PlayerFeatureState feature = Find(featureCode);
        return feature != null && feature.enabled && feature.unlocked;
    }

    public static string LockedReason(string featureCode)
    {
        PlayerFeatureState feature = Find(featureCode);
        if (feature == null) return unavailableReason;
        if (feature.lockedReasons != null && feature.lockedReasons.Length > 0)
            return string.Join("\n", feature.lockedReasons);
        return feature.enabled ? "该功能尚未解锁" : "该功能暂未开放";
    }

    private static PlayerFeatureState Find(string featureCode)
    {
        if (!GameSession.IsAuthenticated || ownerId != GameSession.PlayerId || ownerToken != GameSession.Token
            || snapshot == null || snapshot.features == null) return null;
        foreach (PlayerFeatureState feature in snapshot.features)
            if (feature != null && feature.featureCode == featureCode) return feature;
        return null;
    }

    public static void Refresh()
    {
        if (!Application.isPlaying) return;
        Initialize();
        instance.queued = true;
        instance.revision++;
    }

    public static void ObserveResponse(int code, bool mutation, string requestToken)
    {
        if (!GameSession.IsAuthenticated || requestToken != GameSession.Token) return;
        if (code == 8101 || code == 8102)
        {
            snapshot = null;
            unavailableReason = code == 8102 ? "功能配置暂不可用，请稍后再试" : "功能开放状态已变化，正在刷新";
            Changed?.Invoke();
            Refresh();
        }
        else if (code == 200 && mutation) Refresh();
    }

    private void Update()
    {
        if (ownerId != GameSession.PlayerId || ownerToken != GameSession.Token || Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + .5f;
            CheckSession();
        }
        if (queued && !running && GameSession.IsAuthenticated && Time.unscaledTime >= nextRefresh)
            StartCoroutine(Load());
    }

    private void CheckSession()
    {
        int playerId = GameSession.IsAuthenticated ? GameSession.PlayerId : 0;
        string token = playerId > 0 ? GameSession.Token : string.Empty;
        if (ownerId != playerId || ownerToken != token)
        {
            ownerId = playerId;
            ownerToken = token;
            snapshot = null;
            unavailableReason = playerId > 0 ? "正在读取功能开放状态" : "请先登录";
            queued = playerId > 0;
            revision++;
            nextRefresh = 0f;
            consecutiveFailures = 0;
            Changed?.Invoke();
        }
        int level = PlayerPrefs.GetInt("PlayerLv", 0);
        int stage = PlayerPrefs.GetInt("weijun.idleAdventure.highestClearedStage", 0);
        if (level != observedLevel || stage != observedStage)
        {
            observedLevel = level;
            observedStage = stage;
            queued = playerId > 0;
            revision++;
        }
    }

    private IEnumerator Load()
    {
        running = true;
        queued = false;
        int requestedRevision = revision;
        int playerId = ownerId;
        string token = ownerToken;
        bool acceptedResult = false;
        bool retryable = true;
        try
        {
            if (!ApiRequestUtility.TryCreateGetWithToken("/player/features", token, out UnityWebRequest request, out string error))
            {
                unavailableReason = error;
                snapshot = null;
                acceptedResult = true;
                retryable = false;
                yield break;
            }
            using (request)
            {
                yield return request.SendWebRequest();
                if (playerId != GameSession.PlayerId || token != GameSession.Token || requestedRevision != revision) yield break;
                acceptedResult = true;
                PlayerFeaturesEnvelope response = null;
                try { response = JsonUtility.FromJson<PlayerFeaturesEnvelope>(request.downloadHandler.text); }
                catch (ArgumentException) { }
                if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200
                    && response.data != null && response.data.contractVersion == 1 && response.data.features != null)
                {
                    snapshot = response.data;
                    unavailableReason = "该功能尚未开放";
                }
                else
                {
                    snapshot = null;
                    unavailableReason = response != null && !string.IsNullOrWhiteSpace(response.message)
                        ? response.message : "暂时无法读取功能状态，请稍后再试";
                    long status = request.responseCode;
                    int code = response != null ? response.code : 0;
                    retryable = !(status >= 400 && status < 500 && status != 408 && status != 429)
                        && code != 401 && code != 403 && code != 7603;
                    if (request.result == UnityWebRequest.Result.Success && code == 200) retryable = false;
                    Debug.LogWarning($"[PlayerFeatures] HTTP {status}, code {code}; "
                        + (retryable ? "retry delayed" : "automatic retry stopped"));
                }
            }
        }
        finally
        {
            running = false;
            if (acceptedResult && playerId == GameSession.PlayerId && token == GameSession.Token && requestedRevision == revision)
            {
                consecutiveFailures = snapshot != null ? 0 : Math.Min(consecutiveFailures + 1, 5);
                nextRefresh = Time.unscaledTime + (snapshot != null ? .25f
                    : retryable ? Mathf.Min(60f, 5f * (1 << (consecutiveFailures - 1))) : 60f);
                queued = snapshot == null && retryable && GameSession.IsAuthenticated;
                Changed?.Invoke();
            }
        }
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) Refresh();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) Refresh();
    }
}

[Serializable]
public sealed class PlayerFeaturesEnvelope
{
    public int code;
    public string message;
    public PlayerFeaturesSnapshot data;
}

[Serializable]
public sealed class PlayerFeaturesSnapshot
{
    public int contractVersion;
    public long configVersion;
    public int playerLevel;
    public int highestClearedStage;
    public string mainGuideStatus;
    public string serverTime;
    public PlayerFeatureState[] features;
}

[Serializable]
public sealed class PlayerFeatureState
{
    public string featureCode;
    public string displayName;
    public bool enabled;
    public bool unlocked;
    public bool permanentlyUnlocked;
    public int requiredPlayerLevel;
    public int requiredClearedStage;
    public bool requireMainGuideCompleted;
    public string[] lockedReasons;
}
