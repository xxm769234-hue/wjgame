using System;
using System.IO;
using System.Reflection;
using UnityEditor.Build;
using UnityEngine;

public static class ValidateApiEndpoints
{
    public static void Export()
    {
        Validate();
        GameContentWeChatBuild.Export();
    }

    public static void Build()
    {
        Validate();
        GameContentWeChatBuild.Build();
    }

    private static void Validate()
    {
        const string expectedBase = "https://api.shuyumengxing.com/api";
        const string expectedSocket = "wss://api.shuyumengxing.com/api/ws/realtime";
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Endpoint verification requires the isolated staging project.");
        var runtime = Type.GetType("ApiRuntimeConfig, WeijunGameProject", true);
        object[] getBase = { null, null };
        if (!(bool)runtime.GetMethod("TryGetBaseUrl").Invoke(null, getBase) || (string)getBase[0] != expectedBase)
            throw new BuildFailedException("Unexpected effective API base URL: " + getBase[0] + " " + getBase[1]);
        object[] login = { "/user/login", null, null };
        if (!(bool)runtime.GetMethod("TryBuildUrl").Invoke(null, login) || (string)login[1] != expectedBase + "/user/login")
            throw new BuildFailedException("Imported client HTTP path did not resolve correctly.");
        object[] realtime = { null, null };
        if (!(bool)runtime.GetMethod("TryBuildRealtimeUrl").Invoke(null, realtime) || (string)realtime[0] != expectedSocket)
            throw new BuildFailedException("Realtime WebSocket URL did not resolve correctly.");
        MethodInfo backendJoin = typeof(BackendApiClient).GetMethod("BuildUrl", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (string prefix in new[] { expectedBase, expectedBase + "/", null })
            foreach (string path in new[] { "user/login", "/user/login" })
                if ((string)backendJoin.Invoke(null, new object[] { prefix, path }) != expectedBase + "/user/login")
                    throw new BuildFailedException("Backend client HTTP path did not resolve correctly.");
        Debug.Log("[ApiEndpointCheck] PASS HTTP " + login[1] + "; WebSocket " + realtime[0] + "; six backend URL combinations; /api appears once.");
    }
}
