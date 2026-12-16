using System;
using System.Collections.Generic;
using UnityEngine;

public static class AdventureDropHistory
{
    [Serializable] private sealed class History { public List<long> ids = new List<long>(); }
    public static List<IdleAdventureRewardItemResponse> TakeNew(int player,string session,IdleAdventureRewardItemResponse[] drops)
    {
        var fresh=new List<IdleAdventureRewardItemResponse>();
        if(player<=0||string.IsNullOrEmpty(session)) return fresh;
        string key="adventure.shownDrops."+player+"."+session;
        History history=null;
        try { history=JsonUtility.FromJson<History>(PlayerPrefs.GetString(key,"")); } catch { }
        if(history==null) history=new History();
        if(history.ids==null) history.ids=new List<long>();
        var seen=new HashSet<long>(history.ids ?? new List<long>());
        foreach(var drop in drops ?? Array.Empty<IdleAdventureRewardItemResponse>())
            if(drop!=null&&drop.drop_result_id>0&&seen.Add(drop.drop_result_id)) {fresh.Add(drop);history.ids.Add(drop.drop_result_id);}
        if(fresh.Count>0) { PlayerPrefs.SetString(key,JsonUtility.ToJson(history)); PlayerPrefs.Save(); }
        return fresh;
    }
}
