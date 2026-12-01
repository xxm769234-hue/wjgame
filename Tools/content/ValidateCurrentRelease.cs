using System.IO;
using UnityEngine;

public static class ValidateCurrentRelease
{
    public static void Build()
    {
        ValidateLandPurchaseContract.Validate();
        ValidateLoadingOverlay.Validate();
        ValidateWeChatLoginPayload.Validate();
        ValidateApiEndpoints.Build();
        File.WriteAllText("../build-complete.txt", "Validated current Unity source and exported WeChat package.\n");
        Debug.Log("[CurrentRelease] Build and validations completed.");
    }
}
