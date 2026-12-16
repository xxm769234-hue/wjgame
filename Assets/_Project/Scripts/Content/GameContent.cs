using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;


public sealed class ContentRequest : CustomYieldInstruction
{
    public Object asset { get; internal set; }
    public string error { get; internal set; }
    public bool isDone { get; internal set; }
    public float progress { get; internal set; }
    public long totalBytes { get; internal set; }
    public long readyBytes { get; internal set; }
    public long localBytes { get; internal set; }
    public long missingBytes { get; internal set; }
    public bool cacheStatusKnown { get; internal set; }
    public override bool keepWaiting => !isDone;
    public event Action<ContentRequest> completed;

    internal void Finish(Object value = null, string failure = null)
    {
        asset = value;
        error = failure;
        progress = 1f;
        isDone = true;
        completed?.Invoke(this);
    }
}

public static class GameContent
{
    private sealed class BundleState
    {
        public ContentBundle entry;
        public AssetBundle value;
        public bool loading;
        public int pins;
        public float used;
        public string error;
        public float progress;
    }

    private sealed class BundleBatch
    {
        public List<BundleState> bundles;
        public List<BundleState> queue;
        public int next;
        public int workers;
        public bool cancelled;
        public string error;
    }

    private const int MaxConcurrentDownloads = 3;
    private const long MaxConcurrentDownloadBytes = 24000000;

    private static GameContentSettings settings;
    private static readonly Dictionary<string, ContentAsset> Assets = new Dictionary<string, ContentAsset>(StringComparer.Ordinal);
    private static readonly Dictionary<string, ContentScene> Scenes = new Dictionary<string, ContentScene>(StringComparer.Ordinal);
    private static readonly Dictionary<string, BundleState> Bundles = new Dictionary<string, BundleState>(StringComparer.Ordinal);
    private static readonly Dictionary<string, ContentRequest> Pending = new Dictionary<string, ContentRequest>(StringComparer.Ordinal);
    private static readonly Dictionary<string, float> FailedUntil = new Dictionary<string, float>(StringComparer.Ordinal);
    private static readonly Dictionary<int, List<BundleState>> ScenePins = new Dictionary<int, List<BundleState>>();
    private static GameContentRunner runner;
    private static string initializationError;
    private static int navigationVersion;
    private static int activeDownloads;
    private static long activeDownloadBytes;
    private static int activeSceneLoads;
    private static bool memoryCleanupQueued;
    private static AsyncOperation memoryCleanup;

    public static bool Enabled { get { Initialize(); return settings.enabled; } }
    public static string InitializationError { get { Initialize(); return initializationError; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (BundleState state in Bundles.Values)
            if (state.value != null) state.value.Unload(false);
        settings = null;
        runner = null;
        initializationError = null;
        navigationVersion = 0;
        activeDownloads = 0;
        activeDownloadBytes = 0;
        activeSceneLoads = 0;
        memoryCleanupQueued = false;
        memoryCleanup = null;
        Assets.Clear(); Scenes.Clear(); Bundles.Clear(); Pending.Clear(); FailedUntil.Clear();
        ScenePins.Clear();
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
    }

    private static void Initialize()
    {
        if (settings != null) return;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        settings = new GameContentSettings();
#if UNITY_EDITOR
        if (!Application.isPlaying) return;
#endif
        TextAsset config = Resources.Load<TextAsset>("GameContentSettings");
        try
        {
            if (config != null) settings = JsonUtility.FromJson<GameContentSettings>(config.text) ?? settings;
            if (!settings.enabled) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            string externalBaseUrl = BookDream_ContentBaseUrl();
            if (!string.IsNullOrWhiteSpace(externalBaseUrl)) settings.baseUrl = externalBaseUrl;
#endif
            if (!Uri.TryCreate(settings.baseUrl, UriKind.Absolute, out Uri uri) || !AllowedScheme(uri)
                || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidOperationException("Content base URL must be HTTPS without credentials, query or fragment.");
            settings.baseUrl = settings.baseUrl.TrimEnd('/') + "/";
            TextAsset catalogAsset = Resources.Load<TextAsset>("GameContentCatalog");
            if (catalogAsset == null) throw new InvalidOperationException("Content catalog is missing.");
            GameContentCatalog catalog = JsonUtility.FromJson<GameContentCatalog>(catalogAsset.text);
            catalog.Validate();
            if (catalog.platform != "WebGL" && Application.platform == RuntimePlatform.WebGLPlayer)
                throw new InvalidOperationException("Content catalog platform does not match the player.");
            foreach (ContentBundle bundle in catalog.bundles) Bundles.Add(bundle.name, new BundleState { entry = bundle });
            foreach (ContentAsset asset in catalog.assets) Assets.Add(asset.key + "|" + asset.kind, asset);
            foreach (ContentScene scene in catalog.scenes) Scenes.Add(scene.name, scene);
        }
        catch (Exception exception)
        {
            initializationError = exception.Message;
            Assets.Clear(); Scenes.Clear(); Bundles.Clear();
            Debug.LogError("[GameContent] " + initializationError);
        }
    }

    private static bool AllowedScheme(Uri uri)
    {
#if UNITY_EDITOR
        if (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) return true;
#endif
        return uri.Scheme == Uri.UriSchemeHttps;
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern string BookDream_ContentBaseUrl();

    [DllImport("__Internal")]
    private static extern int BookDream_ContentCacheStatus(string url);
#endif

    private static GameContentRunner Runner
    {
        get
        {
            if (runner == null)
            {
                runner = new GameObject("GameContent").AddComponent<GameContentRunner>();
                Object.DontDestroyOnLoad(runner.gameObject);
            }
            return runner;
        }
    }

    public static T Load<T>(string key) where T : Object
    {
        Initialize();
        if (string.IsNullOrEmpty(key)) return null;
        if (!settings.enabled || !Assets.TryGetValue(AssetKey(key, typeof(T)), out ContentAsset entry)) return Resources.Load<T>(key);
        BundleState state = Bundles[entry.bundle];
        if (state.value != null && DependenciesReady(state))
        {
            state.used = Time.realtimeSinceStartup;
            return ReadAsset(state.value, entry.address, typeof(T)) as T;
        }
        string pendingKey = key + "|" + typeof(T).FullName;
        if (!Pending.ContainsKey(pendingKey) && (!FailedUntil.TryGetValue(pendingKey, out float until) || Time.realtimeSinceStartup >= until))
            LoadAsync<T>(key);
        return null;
    }

    public static ContentRequest LoadAsync<T>(string key) where T : Object
    {
        Initialize();
        string pendingKey = key + "|" + typeof(T).FullName;
        if (Pending.TryGetValue(pendingKey, out ContentRequest existing)) return existing;
        var request = new ContentRequest();
        Pending.Add(pendingKey, request);
        Runner.StartCoroutine(LoadAsset(key, typeof(T), pendingKey, request));
        return request;
    }

    private static IEnumerator LoadAsset(string key, Type type, string pendingKey, ContentRequest request)
    {
        yield return null;
        Object result = null;
        string failure = null;
        if (string.IsNullOrEmpty(key)) failure = "Empty resource key.";
        else if (settings.enabled && initializationError != null) failure = initializationError;
        else if (!settings.enabled || !Assets.TryGetValue(AssetKey(key, type), out ContentAsset entry))
        {
            ResourceRequest local = Resources.LoadAsync(key, type);
            yield return local;
            result = local.asset;
        }
        else
        {
            List<BundleState> pinned = Pin(entry.bundle);
            var batch = new BundleBatch { bundles = pinned };
            yield return EnsureBundles(batch, request, null);
            failure = batch.error;
            if (failure == null)
            {
                AssetBundle bundle = Bundles[entry.bundle].value;
                Type assetType = typeof(Component).IsAssignableFrom(type) ? typeof(GameObject) : type;
                AssetBundleRequest operation = bundle.LoadAssetAsync(entry.address, assetType);
                yield return operation;
                result = operation.asset;
                if (result is GameObject prefab && assetType != type) result = prefab.GetComponent(type);
            }
            Unpin(pinned);
        }
        if (result == null && failure == null) failure = "Resource unavailable: " + key;
        Pending.Remove(pendingKey);
        if (failure != null) FailedUntil[pendingKey] = Time.realtimeSinceStartup + 15f;
        request.Finish(result, failure);
        TrimBundles();
    }

    private static Object ReadAsset(AssetBundle bundle, string address, Type type)
    {
        if (!typeof(Component).IsAssignableFrom(type)) return bundle.LoadAsset(address, type);
        GameObject prefab = bundle.LoadAsset<GameObject>(address);
        return prefab != null ? prefab.GetComponent(type) : null;
    }

    private static string AssetKey(string key, Type type) => key + "|" + (type == typeof(TextAsset) ? "text" : "object");

    private static bool DependenciesReady(BundleState state)
    {
        foreach (string dependency in state.entry.dependencies)
            if (Bundles[dependency].value == null) return false;
        return true;
    }

    private static List<BundleState> Pin(string name)
    {
        var ordered = new List<BundleState>();
        Collect(name, new HashSet<string>(), ordered);
        foreach (BundleState state in ordered) { state.pins++; state.used = Time.realtimeSinceStartup; }
        return ordered;
    }

    private static void Collect(string name, HashSet<string> visited, List<BundleState> ordered)
    {
        if (!visited.Add(name)) return;
        BundleState state = Bundles[name];
        foreach (string dependency in state.entry.dependencies) Collect(dependency, visited, ordered);
        ordered.Add(state);
    }

    private static void Unpin(List<BundleState> ordered)
    {
        foreach (BundleState state in ordered) state.pins--;
    }

    private static IEnumerator EnsureBundles(BundleBatch batch, ContentRequest request, Func<bool> cancelled)
    {
        request.totalBytes = 0;
        request.localBytes = request.missingBytes = 0;
        request.cacheStatusKnown = true;
        var cached = new List<BundleState>();
        var missing = new List<BundleState>();
        foreach (BundleState state in batch.bundles)
        {
            request.totalBytes += state.entry.size;
            int status = GetBundleCacheStatus(state);
            if (status > 0) request.localBytes += state.entry.size;
            else if (status == 0) request.missingBytes += state.entry.size;
            else request.cacheStatusKnown = false;
            if (state.value != null) continue;
            if (status > 0) cached.Add(state);
            else missing.Add(state);
        }
        foreach (List<BundleState> queue in new[] { cached, missing })
        {
            if (cancelled != null && cancelled()) batch.cancelled = true;
            if (batch.cancelled || batch.error != null) break;
            batch.queue = queue;
            batch.next = 0;
            batch.workers = Math.Min(MaxConcurrentDownloads, queue.Count);
            int workerCount = batch.workers;
            for (int index = 0; index < workerCount; index++) Runner.StartCoroutine(DownloadBatchWorker(batch));
            while (batch.workers > 0)
            {
                if (cancelled != null && cancelled()) batch.cancelled = true;
                UpdateBatchProgress(batch, request);
                yield return null;
            }
        }
        UpdateBatchProgress(batch, request);
        if (batch.cancelled) batch.error = "Navigation cancelled.";
    }

    private static int GetBundleCacheStatus(BundleState state)
    {
        if (state.value != null) return 1;
        string url = settings.baseUrl + state.entry.file;
#if UNITY_WEBGL && !UNITY_EDITOR
        return BookDream_ContentCacheStatus(url);
#else
        if (!Caching.ready) return -1;
        return Caching.IsVersionCached(url, Hash128.Parse(state.entry.hash)) ? 1 : 0;
#endif
    }

    private static void UpdateBatchProgress(BundleBatch batch, ContentRequest request)
    {
        double ready = 0;
        foreach (BundleState state in batch.bundles)
            ready += state.entry.size * (state.value != null ? 1d : state.progress);
        request.readyBytes = Math.Max(request.readyBytes, Math.Min(request.totalBytes, (long)ready));
        request.progress = request.totalBytes == 0 ? 1f : (float)((double)request.readyBytes / request.totalBytes);
    }

    private static IEnumerator DownloadBatchWorker(BundleBatch batch)
    {
        try
        {
            while (!batch.cancelled && batch.error == null && batch.next < batch.queue.Count)
            {
                BundleState state = batch.queue[batch.next++];
                yield return EnsureBundle(state);
                if (state.value == null) batch.error = state.error ?? "Resource unavailable: " + state.entry.name;
            }
        }
        finally { batch.workers--; }
    }

    private static IEnumerator EnsureBundle(BundleState state)
    {
        if (state.loading)
        {
            while (state.loading) yield return null;
            yield break;
        }
        if (state.value != null) yield break;
        state.loading = true;
        state.error = null;
        int retries = Mathf.Clamp(settings.retries, 0, 3);
        try
        {
            for (int attempt = 0; attempt <= retries; attempt++)
            {
                while (activeDownloads >= MaxConcurrentDownloads
                    || (activeDownloads > 0 && activeDownloadBytes + state.entry.size > MaxConcurrentDownloadBytes)) yield return null;
                activeDownloads++;
                activeDownloadBytes += state.entry.size;
                bool retryable = true;
                state.progress = 0f;
                try
                {
                    string url = settings.baseUrl + state.entry.file;
                    using (UnityWebRequest download = UnityWebRequestAssetBundle.GetAssetBundle(url, Hash128.Parse(state.entry.hash), state.entry.crc))
                    {
                        download.timeout = Mathf.Clamp(settings.timeoutSeconds, 5, 120);
                        UnityWebRequestAsyncOperation operation = download.SendWebRequest();
                        while (!operation.isDone)
                        {
                            state.progress = Mathf.Clamp01(download.downloadProgress);
                            yield return null;
                        }
                        if (download.result == UnityWebRequest.Result.Success)
                        {
                            state.value = DownloadHandlerAssetBundle.GetContent(download);
                            state.error = state.value == null ? "Invalid resource bundle: " + state.entry.name : null;
                        }
                        else
                        {
                            state.error = "Resource download failed (" + download.responseCode + "): " + state.entry.name;
                            retryable = download.responseCode < 400 || download.responseCode >= 500
                                || download.responseCode == 408 || download.responseCode == 429;
                        }
                    }
                }
                finally { activeDownloads--; activeDownloadBytes -= state.entry.size; }
                if (state.value != null) { state.progress = 1f; break; }
                if (!retryable) break;
                if (attempt < retries) yield return new WaitForSecondsRealtime(1 << attempt);
            }
        }
        finally
        {
            state.loading = false;
            if (state.value == null) state.progress = 0f;
        }
    }

    public static bool CanLoadScene(string name)
    {
        Initialize();
        return Application.CanStreamedLevelBeLoaded(name) || Scenes.ContainsKey(name);
    }

    public static void LoadScene(string name)
    {
        if (!Enabled)
        {
            if (PageTurnTransition.ShouldUse(name))
            {
                int version = ++navigationVersion;
                Runner.StartCoroutine(PageTurnLoadRoutine(name, version));
                return;
            }
            SceneManager.LoadScene(name);
            return;
        }
        LoadSceneAsync(name);
    }

    /// <summary>未启用资源包时的单场景切换：截旧页面 → 同步加载 → 翻页露出新页面。</summary>
    private static IEnumerator PageTurnLoadRoutine(string name, int version)
    {
        yield return PageTurnTransition.Capture();
        if (version != navigationVersion) { PageTurnTransition.Cancel(); yield break; }
        SceneManager.LoadScene(name);
        yield return null;
        PageTurnTransition.Reveal();
    }

    public static ContentRequest LoadSceneAsync(string name, LoadSceneMode mode = LoadSceneMode.Single)
    {
        Initialize();
        var request = new ContentRequest();
        int version = mode == LoadSceneMode.Single ? ++navigationVersion : navigationVersion;
        Runner.StartCoroutine(LoadSceneTracked(name, mode, version, request));
        return request;
    }

    private static IEnumerator LoadSceneTracked(string name, LoadSceneMode mode, int version, ContentRequest request)
    {
        activeSceneLoads++;
        try { yield return LoadSceneRoutine(name, mode, version, request); }
        finally { activeSceneLoads--; }
    }

    private static IEnumerator LoadSceneRoutine(string name, LoadSceneMode mode, int version, ContentRequest request)
    {
        yield return null;
        bool pageTurn = mode == LoadSceneMode.Single && PageTurnTransition.ShouldUse(name);
        if (pageTurn) yield return PageTurnTransition.Capture();
        if (!settings.enabled || name == "Launch")
        {
            Runner.HideLoading();
            AsyncOperation local = SceneManager.LoadSceneAsync(name, mode);
            yield return local;
            request.Finish();
            if (pageTurn) PageTurnTransition.Reveal();
            yield break;
        }
        if (initializationError != null || !Scenes.TryGetValue(name, out ContentScene scene))
        {
            request.Finish(null, initializationError ?? "Scene not in catalog: " + name);
            if (pageTurn) PageTurnTransition.Cancel();
            Runner.ShowFailure(request.error, () => LoadScene(name));
            yield break;
        }
        Runner.ShowLoading();
        var names = new HashSet<string> { scene.bundle };
        foreach (ContentAsset asset in Assets.Values)
            if (Array.IndexOf(scene.preloadGroups, asset.group) >= 0) names.Add(asset.bundle);
        var pinned = new List<BundleState>();
        var visited = new HashSet<string>();
        foreach (string bundle in names) Collect(bundle, visited, pinned);
        foreach (BundleState state in pinned) state.pins++;
        var batch = new BundleBatch { bundles = pinned };
        ContentRequest downloadRequest = new ContentRequest();
        Coroutine downloads = Runner.StartCoroutine(EnsureBundles(batch, downloadRequest, () => version != navigationVersion));
        Debug.Log("[GameContent] Scene " + name + ": resourceBytes=" + downloadRequest.totalBytes
            + ", localBytes=" + downloadRequest.localBytes + ", missingBytes=" + downloadRequest.missingBytes
            + ", cacheStatusKnown=" + downloadRequest.cacheStatusKnown);
        while (downloadRequest.progress < 1f && batch.error == null && !batch.cancelled)
        {
            request.progress = downloadRequest.progress * .95f;
            request.totalBytes = downloadRequest.totalBytes;
            request.readyBytes = downloadRequest.readyBytes;
            request.localBytes = downloadRequest.localBytes;
            request.missingBytes = downloadRequest.missingBytes;
            request.cacheStatusKnown = downloadRequest.cacheStatusKnown;
            if (version == navigationVersion) Runner.ShowDownloadProgress(request);
            yield return null;
        }
        yield return downloads;
        string failure = batch.error;
        if (failure == null && version != navigationVersion) failure = "Navigation cancelled.";
        if (failure == null)
        {
            if (version == navigationVersion) Runner.ShowScenePreparation();
            yield return ReleaseUnusedAssets();
            LogMemory("before scene activation: " + name);
            if (version != navigationVersion) failure = "Navigation cancelled.";
        }
        if (failure == null)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scene.path, mode);
            while (!operation.isDone)
            {
                request.progress = .95f + .04f * Mathf.Clamp01(operation.progress / .9f);
                if (version == navigationVersion) Runner.ShowDownloadProgress(request);
                yield return null;
            }
            Scene loaded = SceneManager.GetSceneByPath(scene.path);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                if (ScenePins.TryGetValue(loaded.handle, out List<BundleState> previous)) Unpin(previous);
                ScenePins[loaded.handle] = pinned;
            }
            else failure = "Scene activation failed: " + name;
        }
        if (failure != null) Unpin(pinned);
        if (failure == null && version == navigationVersion)
        {
            yield return ReleaseUnusedAssets();
            LogMemory("scene ready: " + name);
            Runner.ShowSceneReady();
            yield return null;
        }
        request.Finish(null, failure);
        if (pageTurn)
        {
            if (failure == null && version == navigationVersion) PageTurnTransition.Reveal();
            else PageTurnTransition.Cancel();
        }
        if (version == navigationVersion)
        {
            if (failure == null) Runner.HideLoading();
            else Runner.ShowFailure(failure, () => LoadSceneAsync(name, mode));
        }
    }

    private static void OnSceneUnloaded(Scene scene)
    {
        if (!ScenePins.TryGetValue(scene.handle, out List<BundleState> pinned)) return;
        ScenePins.Remove(scene.handle);
        Unpin(pinned);
        TrimBundles();
    }

    public static void TrimBundles()
    {
        TrimBundles(false);
    }

    private static void TrimBundles(bool releaseAllUnused)
    {
        var loaded = new List<BundleState>();
        foreach (BundleState state in Bundles.Values)
            if (state.value != null) loaded.Add(state);
        loaded.Sort((left, right) => left.used.CompareTo(right.used));
        int remaining = loaded.Count;
        foreach (BundleState state in loaded)
        {
            if (!releaseAllUnused && remaining <= Mathf.Max(4, settings.maxLoadedBundles)) break;
            if (state.pins != 0 || state.loading) continue;
            state.value.Unload(false);
            state.value = null;
            state.progress = 0f;
            remaining--;
        }
    }

    public static void RequestMemoryCleanup()
    {
        Initialize();
        if (memoryCleanupQueued) return;
        memoryCleanupQueued = true;
        Runner.StartCoroutine(HandleMemoryWarning());
    }

    private static IEnumerator HandleMemoryWarning()
    {
        Debug.LogWarning("[GameContent] Memory warning; releasing unused resources at the next safe point.");
        PageTurnTransition.Cancel();
        while (activeSceneLoads > 0 || Pending.Count > 0 || activeDownloads > 0) yield return null;
        yield return ReleaseUnusedAssets();
        memoryCleanupQueued = false;
    }

    private static IEnumerator ReleaseUnusedAssets()
    {
        if (Pending.Count > 0) yield break;
        TrimBundles(true);
        if (memoryCleanup == null) memoryCleanup = Resources.UnloadUnusedAssets();
        yield return memoryCleanup;
        memoryCleanup = null;
    }

    private static void LogMemory(string phase)
    {
        Debug.Log("[GameContentMemory] " + phase + "; unityAllocatedBytes=" + UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()
            + "; unityReservedBytes=" + UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong()
            + "; astcSupported=" + SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_6x6));
    }
}
