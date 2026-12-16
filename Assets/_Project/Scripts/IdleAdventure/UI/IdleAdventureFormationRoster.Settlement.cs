using UnityEngine;
using UnityEngine.UI;

public sealed partial class IdleAdventureFormationRoster
{
    private float nextSettlementRefresh;
    private GameObject settlementOverlay;
    private RectTransform settlementHelpTarget;
    private long viewedSettledNpc;

    public RectTransform SettlementHelpTarget => settlementOverlay != null && settlementOverlay.activeInHierarchy ? settlementHelpTarget : null;

    private void Update()
    {
        if (Time.unscaledTime < nextSettlementRefresh) return;
        nextSettlementRefresh = Time.unscaledTime + .5f;
        BackendGameService service = BackendGameService.Instance;
        IdleAdventureSettledNpcResponse[] residents = service != null && service.IsAuthenticated ? service.IdleAdventureSettledNpcs : null;
        bool stillResident = false;
        foreach (Card card in cards)
        {
            long definition = card.DefinitionIndex >= 0 && card.DefinitionIndex < characters.Length
                ? characters[card.DefinitionIndex]?.ResolvedDefinitionId ?? 0 : 0;
            IdleAdventureSettledNpcResponse resident = residents == null ? null
                : System.Array.Find(residents, entry => entry != null && entry.definition_id == definition && entry.player_building_id > 0);
            if (resident != null && resident.player_npc_id == viewedSettledNpc) stillResident = true;
            if (card.Settlement == null && resident != null)
            {
                Image image = Picture("ViewSettledBuilding", card.Button.transform, "LevelPaper", 35f, 66f, 64f, 28f);
                card.Settlement = MakeButton(image);
                var label = Text("Label", image.transform, "查看建筑", 12f, 2f, 0f, 60f, 26f);
                label.color = Color.white;
            }
            if (card.Settlement == null) continue;
            card.Settlement.gameObject.SetActive(resident != null);
            card.Settlement.interactable = interactable;
            card.Settlement.onClick.RemoveAllListeners();
            if (resident != null) card.Settlement.onClick.AddListener(() => ShowSettledBuilding(resident));
        }
        if (!stillResident) CloseSettledBuilding();
    }

    private void ShowSettledBuilding(IdleAdventureSettledNpcResponse resident)
    {
        CloseSettledBuilding();
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null || resident == null) return;
        Image shade = Picture("SettledBuildingOverlay", canvas.rootCanvas.transform, null, 0, 0, 0, 0);
        settlementOverlay = shade.gameObject;
        shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one;
        shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
        shade.raycastTarget = true; shade.color = new Color(0, 0, 0, .55f);
        Image paper = Picture("SettledBuildingPaper", shade.transform, null, 0, 0, 620, 390);
        paper.sprite = GameContent.Load<Sprite>("UI/ApprovedUi/Panels/PaperPanel");
        paper.color = Color.white; paper.raycastTarget = true;
        paper.rectTransform.anchorMin = paper.rectTransform.anchorMax = paper.rectTransform.pivot = new Vector2(.5f, .5f);
        paper.rectTransform.anchoredPosition = Vector2.zero;
        Rect bounds = ((RectTransform)canvas.rootCanvas.transform).rect;
        paper.transform.localScale = Vector3.one * Mathf.Min(1f, Mathf.Min((bounds.width - 48f) / 620f, (bounds.height - 48f) / 390f));
        Text("Title", paper.transform, "伙伴入驻", 30, 58, 35, 504, 48);
        var details = Text("Details", paper.transform,
            resident.name + " · " + resident.building_name + "\n\n已入驻的伙伴可直接上阵，编队不会解除入驻。\n需要调整生产安排时，再到经营地图打开这座建筑。\n解除入驻会失去该伙伴的生产加成。", 23, 65, 100, 490, 190);
        details.richText = false;
        details.enableWordWrapping = true;
        settlementHelpTarget = details.rectTransform;
        Button close = MakeButton(Picture("CloseButton", paper.transform, "TabNormal", 231, 310, 158, 48));
        Text("Label", close.transform, "返回编队", 22, 8, 4, 142, 40);
        close.onClick.AddListener(CloseSettledBuilding);
        viewedSettledNpc = resident.player_npc_id;
    }

    private void CloseSettledBuilding()
    {
        if (settlementOverlay != null) { settlementOverlay.SetActive(false); Destroy(settlementOverlay); }
        settlementOverlay = null;
        settlementHelpTarget = null;
        viewedSettledNpc = 0;
    }

    private void OnDisable() => CloseSettledBuilding();
}
