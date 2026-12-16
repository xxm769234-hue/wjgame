using UnityEngine;

public static class BattlePlaybackClock
{
    private static Object owner;
    private static float speed = 1f;
    private static float elapsed;
    private static float sampledTime;

    public static float Speed => owner != null ? speed : 1f;
    public static float DeltaTime => Time.deltaTime * Speed;
    public static float Elapsed
    {
        get
        {
            float now = Time.time;
            elapsed += Mathf.Max(0f, now - sampledTime) * Speed;
            sampledTime = now;
            return elapsed;
        }
    }

    public static void SetSpeed(Object source, float multiplier)
    {
        if (source == null) return;
        _ = Elapsed;
        owner = source;
        speed = multiplier >= 2f ? 2f : 1f;
    }

    public static void Release(Object source)
    {
        if (owner != source) return;
        _ = Elapsed;
        owner = null;
        speed = 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        owner = null;
        speed = 1f;
        elapsed = 0f;
        sampledTime = Time.time;
    }
}
