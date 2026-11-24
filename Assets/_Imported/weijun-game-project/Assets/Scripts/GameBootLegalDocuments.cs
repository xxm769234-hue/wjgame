using System;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// 登录页的《服务协议》与《儿童隐私保护指引》（接口文档第 67.3 节，V168）。
/// 两份协议登录前即可阅读：无需令牌的只读接口 GET /legal/documents/{type}/current，正文按纯文本展示。
/// 只提供阅读，不记录同意：读取失败或未发布都不会被当成「已阅读」，原有《隐私协议》的勾选与授权流程不变。
/// </summary>
public partial class GameBoot
{
    private const string ServiceAgreementType = "SERVICE_AGREEMENT";
    private const string ChildPrivacyType = "CHILD_PRIVACY";

    private Button serviceAgreementButton;
    private Button childPrivacyButton;
    private LoginAgreementPanel serviceAgreementView;
    private LoginAgreementPanel childPrivacyView;
    private int legalDocumentRequestSerial;

    [Serializable]
    private sealed class LegalDocumentResponse
    {
        public int code;
        public string message;
        public LegalDocumentData data;
    }

    [Serializable]
    private sealed class LegalDocumentData
    {
        public string documentType;
        public string documentVersion;
        public string title;
        public string summary;
        public string content;
        public string contentSha256;
        public string operatorName;
        public string contactEmail;
        public string effectiveTime;
    }

    private void EnsureLegalDocumentControls(RectTransform root)
    {
        if (root == null) return;
        serviceAgreementButton = EnsureLegalDocumentButton(root, "ServiceAgreementButton", "服务协议",
            () => ShowLegalDocument(ServiceAgreementType));
        childPrivacyButton = EnsureLegalDocumentButton(root, "ChildPrivacyButton", "儿童隐私保护指引",
            () => ShowLegalDocument(ChildPrivacyType));
    }

    private Button EnsureLegalDocumentButton(RectTransform root, string objectName, string label, UnityEngine.Events.UnityAction clicked)
    {
        Transform existing = root.Find(objectName);
        Button button = existing != null ? existing.GetComponent<Button>() : null;
        if (button == null)
        {
            button = CreateComplianceButton(root, objectName, label, Vector2.zero, new Vector2(180f, 40f),
                SecondaryButtonColor, FieldTextColor, 17);
        }
        LoginCanvasStyle.ApplyDialogButton(button, false);
        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            text.text = label;
            text.fontSize = 17f;
            text.enableAutoSizing = false;
            text.enableWordWrapping = false;
            text.color = new Color32(62, 48, 33, 255);
        }
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(clicked);
        return button;
    }

    /// <summary>跟随隐私协议控件摆放：登录首页时排在隐私协议那一行的下面；账号登录对话框里空间不够，不显示。</summary>
    private void PlaceLegalDocumentControls(bool inDialog)
    {
        if (serviceAgreementButton == null || childPrivacyButton == null || privacyControlsHome == null) return;
        serviceAgreementButton.gameObject.SetActive(!inDialog);
        childPrivacyButton.gameObject.SetActive(!inDialog);
        if (inDialog) return;
        serviceAgreementButton.transform.SetParent(privacyControlsHome, false);
        childPrivacyButton.transform.SetParent(privacyControlsHome, false);
        SetRect(serviceAgreementButton.GetComponent<RectTransform>(), CenterAnchor(), CenterAnchor(), CenterAnchor(),
            new Vector2(-126f, -384f), new Vector2(150f, 38f));
        SetRect(childPrivacyButton.GetComponent<RectTransform>(), CenterAnchor(), CenterAnchor(), CenterAnchor(),
            new Vector2(84f, -384f), new Vector2(250f, 38f));
    }

    private void ShowLegalDocument(string documentType)
    {
        bool service = documentType == ServiceAgreementType;
        LoginAgreementPanel view = service ? serviceAgreementView : childPrivacyView;
        if (view == null)
        {
            RectTransform root = loginCanvasView != null ? loginCanvasView.PrepareContentRoot() : null;
            if (root == null)
            {
                ShowError("协议界面创建失败");
                return;
            }
            view = LoginAgreementPanel.Create(root, service ? "ServiceAgreementOverlay" : "ChildPrivacyOverlay",
                service ? "服务协议" : "儿童隐私保护指引", "我知道了", HideLegalDocuments, HideLegalDocuments);
            if (service) serviceAgreementView = view;
            else childPrivacyView = view;
        }

        view.SetBody("正在读取协议内容…", false);
        view.Show();
        int serial = ++legalDocumentRequestSerial;
        StartCoroutine(LoadLegalDocument(documentType, view, serial));
    }

    private void HideLegalDocuments()
    {
        legalDocumentRequestSerial++;   // 关掉后，在途请求的结果不再写回
        if (serviceAgreementView != null) serviceAgreementView.gameObject.SetActive(false);
        if (childPrivacyView != null) childPrivacyView.gameObject.SetActive(false);
    }

    private IEnumerator LoadLegalDocument(string documentType, LoginAgreementPanel view, int serial)
    {
        if (!ApiRequestUtility.TryCreateGet("/legal/documents/" + documentType + "/current", false,
                out UnityWebRequest request, out string error))
        {
            Debug.LogWarning("协议请求未创建：" + error);
            if (serial == legalDocumentRequestSerial) view.SetBody("暂时无法读取协议内容，请稍后重试。", false);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (serial != legalDocumentRequestSerial || view == null) yield break;

            LegalDocumentResponse response = ParseResponse<LegalDocumentResponse>(request);
            bool ok = request.result == UnityWebRequest.Result.Success && response != null && response.code == 200
                && response.data != null && !string.IsNullOrWhiteSpace(response.data.content)
                && string.Equals(response.data.documentType, documentType, StringComparison.OrdinalIgnoreCase);
            if (!ok)
            {
                // 未发布返回 404；其它情况统一提示稍后重试。失败不算已阅读。
                view.SetBody(request.responseCode == 404
                    ? "该协议尚未发布，请稍后再查看。"
                    : "暂时无法读取协议内容，请稍后重试。", false);
                yield break;
            }

            view.SetBody(FormatLegalDocument(response.data), false);   // 纯文本展示，保留换行，不解析富文本标签
        }
    }

    private static string FormatLegalDocument(LegalDocumentData data)
    {
        StringBuilder builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(data.title)) builder.Append(data.title.Trim()).Append('\n');
        AppendLegalLine(builder, "版本", data.documentVersion);
        AppendLegalLine(builder, "生效时间", data.effectiveTime == null ? null : data.effectiveTime.Replace('T', ' '));
        AppendLegalLine(builder, "运营主体", data.operatorName);
        AppendLegalLine(builder, "联系邮箱", data.contactEmail);
        if (builder.Length > 0) builder.Append('\n');
        builder.Append(data.content.Replace("\r\n", "\n").Trim());
        return builder.ToString();
    }

    private static void AppendLegalLine(StringBuilder builder, string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        builder.Append(label).Append("：").Append(value.Trim()).Append('\n');
    }
}
