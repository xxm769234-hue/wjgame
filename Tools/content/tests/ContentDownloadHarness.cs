using System;
using System.Collections;
using System.Collections.Generic;

public sealed class Coroutine
{
    public Stack<IEnumerator> stack = new Stack<IEnumerator>();
    public int wake;
    public bool done;
}
public sealed class Scheduler
{
    public static int frame;
    private readonly List<Coroutine> routines = new List<Coroutine>();
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        var task = new Coroutine(); task.stack.Push(routine); routines.Add(task); Advance(task); return task;
    }
    private void Advance(Coroutine task)
    {
        while (task.stack.Count > 0)
        {
            IEnumerator current = task.stack.Peek();
            if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); task.stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) { task.stack.Push(nested); continue; }
            task.wake = frame + (current.Current is WaitForSecondsRealtime delay ? (int)(delay.seconds * 10) : 1);
            return;
        }
        task.done = true;
    }
    public void Tick()
    {
        frame++;
        foreach (Coroutine task in routines.ToArray()) if (!task.done && frame >= task.wake) Advance(task);
        routines.RemoveAll(task => task.done);
    }
    public void Run()
    {
        for (int ticks = 0; routines.Count > 0 && ticks < 1000; ticks++) Tick();
        if (routines.Count > 0) throw new Exception("Coroutine deadlock");
    }
}
public sealed class WaitForSecondsRealtime { public float seconds; public WaitForSecondsRealtime(float value) { seconds = value; } }
public static class Mathf
{
    public static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
    public static float Clamp01(float value) => Math.Max(0, Math.Min(1, value));
}
public struct Hash128 { public static Hash128 Parse(string value) => new Hash128(); }
public sealed class AssetBundle { }
public sealed class ContentBundle { public string name, file, hash; public uint crc; public long size; }
public sealed class ContentRequest { public long totalBytes, readyBytes, localBytes, missingBytes; public float progress; public bool cacheStatusKnown; }
public static class Caching
{
    public static bool ready = true;
    public static readonly HashSet<string> files = new HashSet<string>();
    public static bool IsVersionCached(string url, Hash128 hash) => files.Contains(url);
}
public sealed class Settings { public int retries = 2, timeoutSeconds = 30; public string baseUrl = "https://test/"; }
public sealed class UnityWebRequestAsyncOperation
{
    public int end;
    public bool isDone => Scheduler.frame >= end;
}
public sealed class UnityWebRequest : IDisposable
{
    public enum Result { Success, ProtocolError }
    public static readonly Dictionary<string, Queue<int>> codes = new Dictionary<string, Queue<int>>();
    public static readonly Dictionary<string, int> calls = new Dictionary<string, int>();
    public static int active, peak;
    public static int networkCalls;
    public static bool evictUnreadOnNetwork;
    public bool fromCache;
    public int timeout, started;
    public long responseCode;
    public Result result => responseCode == 200 ? Result.Success : Result.ProtocolError;
    public float downloadProgress => Math.Min(1f, (Scheduler.frame - started) / 10f);
    public string url;
    public UnityWebRequestAsyncOperation SendWebRequest()
    {
        started = Scheduler.frame; active++; peak = Math.Max(peak, active);
        fromCache = Caching.files.Contains(url);
        if (!fromCache)
        {
            networkCalls++;
            if (evictUnreadOnNetwork) Caching.files.Clear();
        }
        calls[url] = calls.ContainsKey(url) ? calls[url] + 1 : 1;
        responseCode = codes.ContainsKey(url) && codes[url].Count > 0 ? codes[url].Dequeue() : 200;
        return new UnityWebRequestAsyncOperation { end = started + 10 };
    }
    public void Dispose() { active--; if (responseCode == 200) Caching.files.Add(url); }
}
public static class UnityWebRequestAssetBundle
{
    public static UnityWebRequest GetAssetBundle(string url, Hash128 hash, uint crc) => new UnityWebRequest { url = url };
}
public static class DownloadHandlerAssetBundle
{
    public static AssetBundle GetContent(UnityWebRequest request) => new AssetBundle();
}
public static class Harness
{
    private static Settings settings = new Settings();
    private static Scheduler Runner;
    private static int activeDownloads;
    private static long activeDownloadBytes;
    /* CONTENT_LIMITS */
    private static int checks;
    /* CONTENT_METHODS */
    private static void Check(bool valid, string label)
    {
        if (!valid) throw new Exception(label);
        checks++; Console.WriteLine("PASS " + label);
    }
    private static void Reset()
    {
        Runner = new Scheduler(); Scheduler.frame = 0; activeDownloads = 0; activeDownloadBytes = 0;
        UnityWebRequest.active = UnityWebRequest.peak = 0; UnityWebRequest.calls.Clear(); UnityWebRequest.codes.Clear();
        UnityWebRequest.networkCalls = 0; UnityWebRequest.evictUnreadOnNetwork = false;
        Caching.files.Clear(); Caching.ready = true;
    }
    private static BundleState State(string name, long size = 100) => new BundleState { entry = new ContentBundle { name = name, file = name, size = size, hash = "hash" } };
    private static BundleBatch Batch(params BundleState[] values) => new BundleBatch { bundles = new List<BundleState>(values) };
    public static void Main()
    {
        Reset();
        var parallel = Batch(State("one"), State("two"), State("three"), State("four"), State("five"), State("six"));
        var progress = new ContentRequest(); Runner.StartCoroutine(EnsureBundles(parallel, progress, null));
        for (int tick = 0; tick < 5; tick++) Runner.Tick();
        Check(UnityWebRequest.peak == 3, "three independent downloads overlap");
        Check(progress.progress > 0 && progress.progress < 1, "progress advances before the first bundle finishes");
        Runner.Run();
        Check(Scheduler.frame < 40 && parallel.error == null, "six transfers complete in two waves instead of six");
        Check(progress.readyBytes == 600 && progress.progress == 1f, "byte progress completes exactly");
        Check(activeDownloads == 0 && UnityWebRequest.active == 0, "download permits released");

        Reset();
        var large = Batch(State("large-a", 18000000), State("large-b", 18000000), State("large-c", 18000000));
        Runner.StartCoroutine(EnsureBundles(large, new ContentRequest(), null)); Runner.Run();
        Check(UnityWebRequest.peak == 1 && large.error == null, "large bundles decode one at a time within the byte budget");
        Check(activeDownloadBytes == 0, "byte permits released after large downloads");
        Reset();
        var oversized = Batch(State("oversized", 50000000), State("small", 100));
        Runner.StartCoroutine(EnsureBundles(oversized, new ContentRequest(), null)); Runner.Run();
        Check(oversized.error == null && UnityWebRequest.peak == 1 && activeDownloadBytes == 0,
            "one bundle larger than the budget makes progress without overlapping another transfer");

        Reset(); var shared = State("shared");
        Runner.StartCoroutine(EnsureBundles(Batch(shared, State("left")), new ContentRequest(), null));
        Runner.StartCoroutine(EnsureBundles(Batch(shared, State("right")), new ContentRequest(), null)); Runner.Run();
        Check(UnityWebRequest.calls["https://test/shared"] == 1 && UnityWebRequest.peak <= 3, "overlapping callers share one transfer and global limit");

        Reset(); shared = State("missing"); UnityWebRequest.codes["https://test/missing"] = new Queue<int>(new[] {404,404,404});
        var first = Batch(shared); var second = Batch(shared);
        Runner.StartCoroutine(EnsureBundles(first, new ContentRequest(), null));
        Runner.StartCoroutine(EnsureBundles(second, new ContentRequest(), null)); Runner.Run();
        Check(first.error != null && second.error != null && UnityWebRequest.calls["https://test/missing"] == 1, "404 stops and shared waiters do not start another retry sequence");

        Reset(); UnityWebRequest.codes["https://test/flaky"] = new Queue<int>(new[] {503,200});
        var retry = Batch(State("flaky")); Runner.StartCoroutine(EnsureBundles(retry, new ContentRequest(), null)); Runner.Run();
        Check(retry.error == null && UnityWebRequest.calls["https://test/flaky"] == 2, "transient server failure retries and recovers");
        Check(activeDownloadBytes == 0, "retry releases byte permits on every attempt");

        Reset(); bool cancelled = false;
        var cancel = Batch(State("one"), State("two"), State("three"), State("four"), State("five"));
        Runner.StartCoroutine(EnsureBundles(cancel, new ContentRequest(), () => cancelled)); Runner.Tick(); cancelled = true; Runner.Run();
        Check(cancel.error == "Navigation cancelled." && UnityWebRequest.calls.Count == 3 && activeDownloads == 0, "cancellation drains in-flight work without starting queued downloads");

        Reset(); var cached = State("cached"); cached.value = new AssetBundle();
        Runner.StartCoroutine(EnsureBundles(Batch(cached), new ContentRequest(), null)); Runner.Run();
        Check(UnityWebRequest.calls.Count == 0, "loaded bundle skips network");

        var weighted = Batch(State("small", 10), State("large", 990)); weighted.bundles[0].value = new AssetBundle();
        var weightedProgress = new ContentRequest { totalBytes = 1000 };
        UpdateBatchProgress(weighted, weightedProgress);
        Check(Math.Abs(weightedProgress.progress - .01f) < .0001f, "progress weights file bytes instead of bundle count");
        weighted.bundles[1].progress = .5f; UpdateBatchProgress(weighted, weightedProgress);
        long previous = weightedProgress.readyBytes; weighted.bundles[1].progress = 0; UpdateBatchProgress(weighted, weightedProgress);
        Check(weightedProgress.readyBytes == previous, "retry does not move displayed progress backwards");

        Reset();
        Caching.files.Add("https://test/cached-a"); Caching.files.Add("https://test/cached-b");
        Caching.files.Add("https://test/cached-c"); Caching.files.Add("https://test/cached-d");
        UnityWebRequest.evictUnreadOnNetwork = true;
        var revisit = Batch(State("new"), State("cached-a"), State("cached-b"), State("cached-c"), State("cached-d"));
        var revisitProgress = new ContentRequest();
        Runner.StartCoroutine(EnsureBundles(revisit, revisitProgress, null)); Runner.Run();
        Check(UnityWebRequest.networkCalls == 1, "cache is fully read before new downloads can evict unread files");
        Check(revisitProgress.localBytes == 400 && revisitProgress.missingBytes == 100 && revisitProgress.cacheStatusKnown,
            "cached and missing resource bytes are reported separately");
        Check(revisitProgress.progress == 1 && revisit.error == null, "both cache and download phases complete");

        UnityWebRequest.evictUnreadOnNetwork = false;
        Caching.files.Clear();
        foreach (BundleState item in revisit.bundles) { Caching.files.Add("https://test/" + item.entry.file); item.value = null; }
        int transfersBeforeReturn = UnityWebRequest.networkCalls;
        Runner.StartCoroutine(EnsureBundles(Batch(revisit.bundles.ToArray()), new ContentRequest(), null)); Runner.Run();
        Check(UnityWebRequest.networkCalls == transfersBeforeReturn, "returning after memory unload reads persistent cache without network");

        Reset(); Caching.files.Add("https://test/local"); cancelled = false;
        var cachedCancel = Batch(State("missing"), State("local"));
        Runner.StartCoroutine(EnsureBundles(cachedCancel, new ContentRequest(), () => cancelled));
        Runner.Tick(); cancelled = true; Runner.Run();
        Check(UnityWebRequest.networkCalls == 0 && cachedCancel.cancelled && activeDownloads == 0,
            "cancelling during local reads never starts the network phase");

        Reset(); Caching.ready = false;
        var unknownProgress = new ContentRequest();
        Runner.StartCoroutine(EnsureBundles(Batch(State("unknown")), unknownProgress, null)); Runner.Run();
        Check(!unknownProgress.cacheStatusKnown && unknownProgress.progress == 1,
            "unavailable cache probes preserve loading without claiming a cache miss");
        Console.WriteLine("Content download checks passed: " + checks);
    }
}
