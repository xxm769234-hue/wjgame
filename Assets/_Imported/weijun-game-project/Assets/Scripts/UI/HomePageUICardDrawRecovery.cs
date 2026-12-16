using System;
using UnityEngine;

public partial class HomePageUI
{
    private static bool IsRejectedCardDraw(long httpStatus, int code)
    {
        return (httpStatus == 200 || httpStatus >= 400 && httpStatus < 500)
            && httpStatus != 408 && httpStatus != 429 && code >= 6301 && code <= 6304;
    }

    private static bool IsConfirmedCardDraw(CardDrawData data, string option)
    {
        return data != null && data.drawBatchId > 0 && data.optionCode == option && data.drawCount > 0
            && data.results != null && data.results.Length == data.drawCount
            && Array.TrueForAll(data.results, result => result != null && result.drawResultId > 0);
    }

    private static string CardDrawFailureText(bool rejected, string reason)
    {
        return rejected ? "召唤未完成：" + reason
            : "本次结果待确认：" + reason + "。请点击重试，核对同一次召唤结果";
    }

    private static string CardDrawDiagnosticValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "none";
        string safe = value.Replace('\r', ' ').Replace('\n', ' ');
        return safe.Length > 180 ? safe.Substring(0, 180) : safe;
    }

    private int pendingCardDrawPlayerId;
    private string pendingCardDrawJson;
    private string pendingCardDrawPath;
    private bool cardDrawPersistenceBlocked;

    private void RestoreCardDrawIntent()
    {
        if (pendingCardDrawPlayerId == GameSession.PlayerId && !string.IsNullOrEmpty(pendingCardDrawKey)) return;
        pendingCardDrawPlayerId = GameSession.PlayerId;
        pendingCardDrawKey = string.Empty;
        pendingCardDrawOption = string.Empty;
        pendingCardDrawJson = string.Empty;
        cardDrawPersistenceBlocked = false;
        string stored = PlayerPrefs.GetString(CardDrawStorageKey(pendingCardDrawPlayerId), string.Empty);
        if (string.IsNullOrEmpty(stored)) return;
        CardDrawIntent intent = ParseJson<CardDrawIntent>(stored);
        CardDrawRequest body = intent != null ? ParseJson<CardDrawRequest>(intent.json) : null;
        if (intent == null || intent.playerId != pendingCardDrawPlayerId || !Guid.TryParse(intent.key, out _)
            || !IsSummonDrawPath(intent.path) || body == null || body.optionCode != intent.option
            || (intent.option != "SINGLE" && intent.option != "FIVE" && intent.option != "TEN"))
        {
            cardDrawPersistenceBlocked = true;
            serverLotteryStatus = "上次召唤记录暂时无法读取，请稍后重试或联系客服";
            return;
        }
        pendingCardDrawKey = intent.key;
        pendingCardDrawPath = intent.path;
        pendingCardDrawOption = intent.option;
        pendingCardDrawJson = intent.json;
    }

    private bool SaveCardDrawIntent(string option)
    {
        string key = Guid.NewGuid().ToString();
        string json = JsonUtility.ToJson(new CardDrawRequest { optionCode = option });
        try
        {
            PlayerPrefs.SetString(CardDrawStorageKey(GameSession.PlayerId), JsonUtility.ToJson(new CardDrawIntent
            {
                playerId = GameSession.PlayerId, key = key, path = currentDrawPath, option = option, json = json
            }));
            PlayerPrefs.Save();
        }
        catch (Exception)
        {
            serverLotteryStatus = "无法保存本次召唤记录，请检查存储空间后重试";
            cardDrawPersistenceBlocked = true;
            return false;
        }
        pendingCardDrawPlayerId = GameSession.PlayerId;
        pendingCardDrawKey = key;
        pendingCardDrawPath = currentDrawPath;
        pendingCardDrawOption = option;
        pendingCardDrawJson = json;
        return true;
    }

    private void ClearCardDrawIntent(int playerId)
    {
        try
        {
            PlayerPrefs.DeleteKey(CardDrawStorageKey(playerId));
            PlayerPrefs.Save();
        }
        catch (Exception)
        {
            cardDrawPersistenceBlocked = true;
            serverLotteryStatus = "召唤已完成，请稍后查看记录";
            return;
        }
        if (pendingCardDrawPlayerId != playerId) return;
        pendingCardDrawKey = string.Empty;
        pendingCardDrawOption = string.Empty;
        pendingCardDrawJson = string.Empty;
    }

    private static string CardDrawStorageKey(int playerId)
    {
        return "weijun.cardDraw.pending." + playerId;
    }

    [Serializable]
    private sealed class CardDrawIntent
    {
        public int playerId;
        public string key;
        public string path;
        public string option;
        public string json;
    }
}
