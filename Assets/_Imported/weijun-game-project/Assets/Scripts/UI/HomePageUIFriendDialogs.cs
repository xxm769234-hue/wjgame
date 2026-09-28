using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TMP_Text;

public partial class HomePageUI
{
    private int friendRequestPageIndex;

    private static List<Transform> GetFriendRequestRows(Transform root)
    {
        List<Transform> rows = new List<Transform>();
        Transform parent = FindSceneTransform(root, "FriendRequestRowP");
        if (parent != null)
        {
            for (int index = 0; index < parent.childCount; index++)
            {
                Transform child = parent.GetChild(index);
                if (child.name.StartsWith("FriendRequestRow", System.StringComparison.Ordinal)) rows.Add(child);
            }
        }
        if (rows.Count == 0)
        {
            for (int index = 0; index < 5; index++)
            {
                Transform row = FindSceneTransform(root, "FriendRequestRow" + index);
                if (row != null) rows.Add(row);
            }
        }
        return rows;
    }

    public static bool EnsureFriendRequestsEntry(Transform root)
    {
        if (root == null) return false;
        bool changed = false;
        Button entry = FindSceneComponent<Button>(root, "FriendsRequestsButton");
        if (entry == null)
        {
            entry = FindSceneComponent<Button>(root, "FriendsFilterOnline");
            if (entry != null)
            {
                entry.name = "FriendsRequestsButton";
                SetSceneButtonText(entry, "申请");
                changed = true;
            }
        }
        Transform oldOutgoing = FindSceneTransform(root, "FriendsFilterOutgoing");
        if (oldOutgoing != null && oldOutgoing.gameObject.activeSelf)
        {
            oldOutgoing.gameObject.SetActive(false);
            changed = true;
        }
        return changed;
    }

    public static bool EnsureFriendRequestsDialog(Transform root)
    {
        if (root == null || FindSceneTransform(root, "FriendRequestsOverlay") != null) return false;
        Image paperTemplate = FindSceneComponent<Image>(root, "FriendSearchPanel");
        Text textTemplate = FindSceneComponent<Text>(root, "FriendSearchResult");
        Button actionTemplate = FindSceneComponent<Button>(root, "FriendSearchActionButton");
        Button cancelTemplate = FindSceneComponent<Button>(root, "FriendSearchCloseButton");
        if (paperTemplate == null || textTemplate == null || actionTemplate == null || cancelTemplate == null) return false;

        Image overlay = CreateFriendDialogImage(null, root, "FriendRequestsOverlay", Vector2.zero, Vector2.zero);
        overlay.color = new Color(0f, 0f, 0f, 0.55f);
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.offsetMin = overlay.rectTransform.offsetMax = Vector2.zero;
        Image paper = CreateFriendDialogImage(paperTemplate, overlay.transform, "FriendRequestsPanel", Vector2.zero, new Vector2(1040f, 740f));
        CreateFriendDialogText(textTemplate, paper.transform, "FriendRequestsTitle", "申请", new Vector2(0f, 310f), new Vector2(540f, 46f), 28);
        CreateFriendDialogButton(cancelTemplate, paper.transform, "FriendRequestsCloseButton", "取消", new Vector2(430f, 310f), new Vector2(120f, 60f));
        CreateFriendDialogButton(actionTemplate, paper.transform, "FriendRequestsIncomingButton", "收到申请", new Vector2(-140f, 240f), new Vector2(230f, 58f));
        CreateFriendDialogButton(actionTemplate, paper.transform, "FriendRequestsOutgoingButton", "发出申请", new Vector2(140f, 240f), new Vector2(230f, 58f));
        CreateFriendDialogText(textTemplate, paper.transform, "FriendRequestsEmpty", "暂无申请", Vector2.zero, new Vector2(800f, 60f), 24);
        SetSceneObjectActive(paper.transform, "FriendRequestsEmpty", false);
        CreateFriendDialogText(textTemplate, paper.transform, "FriendRequestsStatus", "", new Vector2(0f, -273f), new Vector2(920f, 28f), 17);
        CreateFriendDialogText(textTemplate, paper.transform, "FriendRequestsPageText", "1 / 1", new Vector2(0f, -315f), new Vector2(180f, 40f), 20);
        CreateFriendDialogButton(actionTemplate, paper.transform, "FriendRequestsPreviousButton", "上一页", new Vector2(-210f, -315f), new Vector2(140f, 56f));
        CreateFriendDialogButton(actionTemplate, paper.transform, "FriendRequestsNextButton", "下一页", new Vector2(210f, -315f), new Vector2(140f, 56f));
        Image rowTemplate = FindSceneComponent<Image>(root, "FriendRow0");
        Image avatarTemplate = FindSceneComponent<Image>(root, "FriendDetailAvatarBackground");
        for (int index = 0; index < FriendsPerPage; index++)
        {
            Image row = CreateFriendDialogImage(rowTemplate, paper.transform, "FriendRequestRow" + index, new Vector2(0f, 150f - index * 92f), new Vector2(944f, 84f));
            row.raycastTarget = false;
            Image avatar = CreateFriendDialogImage(avatarTemplate, row.transform, "RequestAvatar", new Vector2(-424f, 0f), new Vector2(64f, 64f));
            avatar.raycastTarget = false;
            CreateFriendDialogText(textTemplate, row.transform, "RequestName", "玩家昵称", new Vector2(-260f, 17f), new Vector2(240f, 30f), 21);
            CreateFriendDialogText(textTemplate, row.transform, "RequestMeta", "等级 / 玩家ID", new Vector2(-260f, -18f), new Vector2(240f, 28f), 17);
            CreateFriendDialogText(textTemplate, row.transform, "RequestStatus", "申请状态 / 有效期", Vector2.zero, new Vector2(264f, 70f), 17);
            CreateFriendDialogButton(actionTemplate, row.transform, "RequestPrimaryButton", "同意", new Vector2(230f, 0f), new Vector2(140f, 58f));
            CreateFriendDialogButton(cancelTemplate, row.transform, "RequestSecondaryButton", "拒绝", new Vector2(390f, 0f), new Vector2(140f, 58f));
        }
        overlay.gameObject.SetActive(false);
        return true;
    }

    private static Image CreateFriendDialogImage(Image template, Transform parent, string name, Vector2 position, Vector2 size)
    {
        GameObject node = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        node.layer = parent.gameObject.layer;
        node.transform.SetParent(parent, false);
        Image image = node.GetComponent<Image>();
        CopyFriendDialogImage(image, template);
        SetFriendDialogRect(image.rectTransform, new Vector2(0.5f, 0.5f), position, size);
        return image;
    }

    private void RefreshFriendRequestsDialog(Transform root, bool locked)
    {
        bool visible = serverFriendPanelMode != ServerFriendPanelMode.Friends;
        SetSceneObjectActive(root, "FriendRequestsOverlay", visible);
        if (!visible) return;
        Transform overlay = FindSceneTransform(root, "FriendRequestsOverlay");
        if (overlay == null) return;
        overlay.SetAsLastSibling();
        SetSceneObjectActive(overlay, "FriendRequestsPanel", true);
        Button close = FindSceneComponent<Button>(overlay, "FriendRequestsCloseButton");
        BindSceneButton(close, () => CloseFriendRequestsDialog(root));
        if (close != null) close.interactable = !v37MutationRunning;
        Button incomingButton = FindSceneComponent<Button>(overlay, "FriendRequestsIncomingButton");
        Button outgoingButton = FindSceneComponent<Button>(overlay, "FriendRequestsOutgoingButton");
        bool incoming = serverFriendPanelMode == ServerFriendPanelMode.IncomingRequests;
        SetSceneText(overlay, "FriendRequestsTitle", "申请");
        if (incomingButton != null) incomingButton.interactable = !locked && !incoming;
        if (outgoingButton != null) outgoingButton.interactable = !locked && incoming;
        BindSceneButton(incomingButton, () => ChangeV37FriendPanelMode(root, ServerFriendPanelMode.IncomingRequests));
        BindSceneButton(outgoingButton, () => ChangeV37FriendPanelMode(root, ServerFriendPanelMode.OutgoingRequests));
        List<Transform> rows = GetFriendRequestRows(overlay);
        int rowsPerPage = Mathf.Max(1, Mathf.Min(3, rows.Count));
        List<ServerFriendRequestResponse> requests = GetFilteredV37Requests();
        int pageCount = Mathf.Max(1, Mathf.CeilToInt(requests.Count / (float)rowsPerPage));
        friendRequestPageIndex = Mathf.Clamp(friendRequestPageIndex, 0, pageCount - 1);
        SetSceneObjectActive(overlay, "FriendRequestsEmpty", requests.Count == 0);
        SetSceneText(overlay, "FriendRequestsEmpty", v37Loading ? "正在加载申请..." : v37LastLoadFailed ? "申请加载失败" : incoming ? "暂无收到的申请" : "暂无发出的申请");
        SetSceneText(overlay, "FriendRequestsStatus", v37StatusMessage);
        SetSceneText(overlay, "FriendRequestsPageText", $"{friendRequestPageIndex + 1} / {pageCount}");
        Button previous = FindSceneComponent<Button>(overlay, "FriendRequestsPreviousButton");
        Button next = FindSceneComponent<Button>(overlay, "FriendRequestsNextButton");
        if (previous != null) previous.interactable = !locked && friendRequestPageIndex > 0;
        if (next != null) next.interactable = !locked && friendRequestPageIndex < pageCount - 1;
        BindSceneButton(previous, () => { if (locked) return; friendRequestPageIndex--; RefreshServerFriendRequestPanel(root, null); });
        BindSceneButton(next, () => { if (locked) return; friendRequestPageIndex++; RefreshServerFriendRequestPanel(root, null); });
        for (int index = 0; index < rows.Count; index++)
        {
            Transform row = rows[index];
            if (row == null) continue;
            int itemIndex = index < rowsPerPage ? friendRequestPageIndex * rowsPerPage + index : -1;
            row.gameObject.SetActive(itemIndex < requests.Count);
            if (itemIndex >= requests.Count) continue;
            ServerFriendRequestResponse request = requests[itemIndex];
            int playerId = incoming ? request.requesterPlayerId : request.recipientPlayerId;
            string nickname = incoming ? request.requesterNickname : request.recipientNickname;
            SetSceneText(row, "RequestName", string.IsNullOrWhiteSpace(nickname) ? "玩家 " + playerId : nickname);
            SetSceneText(row, "RequestMeta", $"Lv.{(incoming ? request.requesterLevel : request.recipientLevel)}  ID {playerId}");
            SetSceneText(row, "RequestStatus", GetFriendRequestStatusLabel(request.status) + "\n有效期至\n" + FormatV37RequestTime(request.expireTime));
            Image avatar = FindSceneComponent<Image>(row, "RequestAvatar");
            if (avatar != null) ApplyAvatarImage(avatar, null, playerId,
                incoming ? request.requesterAvatarUrl : request.recipientAvatarUrl,
                incoming ? request.requesterAvatarCode : request.recipientAvatarCode,
                incoming ? request.requesterAvatarVersion : request.recipientAvatarVersion);
            Button primary = FindSceneComponent<Button>(row, "RequestPrimaryButton");
            Button secondary = FindSceneComponent<Button>(row, "RequestSecondaryButton");
            if (primary != null)
            {
                primary.gameObject.SetActive(incoming || IsPendingFriendRequest(request));
                primary.interactable = !locked && IsPendingFriendRequest(request) && (incoming ? request.canAccept : request.canCancel);
                SetSceneButtonText(primary, incoming ? "同意" : "取消申请");
            }
            if (secondary != null)
            {
                secondary.gameObject.SetActive(incoming);
                secondary.interactable = !locked && IsPendingFriendRequest(request) && request.canReject;
            }
            BindSceneButton(primary, () => StartCoroutine(MutateV37FriendRequest(root, request.requestId, incoming ? "accept" : "cancel")));
            BindSceneButton(secondary, () => StartCoroutine(MutateV37FriendRequest(root, request.requestId, "reject")));
        }
    }

    private void CloseFriendRequestsDialog(Transform root)
    {
        if (v37MutationRunning) return;
        v37PanelRevision++;
        v37Loading = false;
        serverFriendPanelMode = ServerFriendPanelMode.Friends;
        RefreshServerFriendRequestPanel(root, "已关闭申请窗口");
    }
}
