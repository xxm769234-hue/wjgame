using System;
using System.Reflection;
using UnityEditor.Build;
using UnityEngine;

// Run with the real Unity serializer, before exporting the isolated player.
public static class ValidateWeChatLoginPayload
{
    [Serializable]
    private sealed class LegacyOptionalId
    {
        public bool recoverCancellation;
        public string cancellationRecoveryRequestId;
    }

    public static void Export()
    {
        Validate();
        ValidateApiEndpoints.Export();
    }

    public static void Validate()
    {
        string legacy = JsonUtility.ToJson(new LegacyOptionalId());
        Check(legacy.Contains("\"cancellationRecoveryRequestId\":\"\""), "Legacy null string must reproduce the invalid empty UUID.");
        Type boot = Type.GetType("GameBoot, WeijunGameProject", true);
        Type normalType = boot.GetNestedType("WeChatLoginRequest", BindingFlags.NonPublic);
        Type recoveryType = boot.GetNestedType("WeChatRecoveryLoginRequest", BindingFlags.NonPublic);
        object normal = Activator.CreateInstance(normalType, true);
        Populate(normal);
        string normalJson = JsonUtility.ToJson(normal);
        Check(!normalJson.Contains("cancellationRecoveryRequestId"), "Ordinary login must omit the optional recovery UUID.");
        Check(normalJson.Contains("\"recoverCancellation\":false"), "Ordinary login must not restore an account.");
        Check(normalJson.Contains("\"privacyAuthorized\":true")
            && normalJson.Contains("\"privacyPolicyVersion\":\"policy-test\"")
            && normalJson.Contains("\"privacyConsentRequestId\":\"2257b487-e1bc-4d02-8e56-552e6da734d4\""), "Ordinary login must preserve the consent fields.");

        object recovery = Activator.CreateInstance(recoveryType, true);
        Populate(recovery);
        recoveryType.GetField("recoverCancellation").SetValue(recovery, true);
        const string recoveryId = "9c5790c5-e3a8-4f9a-ae53-eb09183de3a8";
        recoveryType.GetField("cancellationRecoveryRequestId").SetValue(recovery, recoveryId);
        string recoveryJson = JsonUtility.ToJson(recovery);
        Check(recoveryJson.Contains("\"recoverCancellation\":true")
            && recoveryJson.Contains("\"cancellationRecoveryRequestId\":\"" + recoveryId + "\""), "Recovery must serialize its explicit UUID.");
        Check(recoveryJson.Contains("\"privacyPolicyVersion\":\"policy-test\"")
            && recoveryJson.Contains("\"code\":\"test-code\""), "Recovery must include the inherited login fields.");
        const string nickname = "玩家\"quoted\"\\\n";
        normalType.GetField("nickname").SetValue(normal, nickname);
        string escaped = JsonUtility.ToJson(normal);
        object roundtrip = JsonUtility.FromJson(escaped, normalType);
        Check((string)normalType.GetField("nickname").GetValue(roundtrip) == nickname, "User input must retain JSON escaping.");
        Debug.Log("[WeChatLoginPayloadCheck] PASS 7 real Unity JsonUtility checks; old empty UUID reproduced; ordinary login omits recovery ID; explicit recovery preserves UUID and inherited fields.");
    }

    private static void Populate(object payload)
    {
        Type type = payload.GetType();
        type.GetField("code").SetValue(payload, "test-code");
        type.GetField("nickname").SetValue(payload, "");
        type.GetField("privacyAuthorized").SetValue(payload, true);
        type.GetField("privacyPolicyVersion").SetValue(payload, "policy-test");
        type.GetField("privacyConsentRequestId").SetValue(payload, "2257b487-e1bc-4d02-8e56-552e6da734d4");
        type.GetField("clientVersion").SetValue(payload, "test");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
