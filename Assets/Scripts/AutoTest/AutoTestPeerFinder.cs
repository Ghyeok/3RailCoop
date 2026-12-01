using System;
using System.Collections.Generic;

/// <summary>Steam 친구 목록의 한 사람 (S-801).</summary>
public readonly struct AutoTestFriend
{
    public readonly ulong Id;
    public readonly string Name;

    public AutoTestFriend(ulong id, string name)
    {
        Id = id;
        Name = name;
    }
}

/// <summary>
/// 자동 테스트의 상대를 Steam 친구 표시 이름으로 찾는다 (S-801).
/// 이름이 대소문자까지 같은 친구가 정확히 한 명일 때만 찾은 것으로 본다.
/// </summary>
public static class AutoTestPeerFinder
{
    public const string NOT_FOUND = "not-found";
    public const string AMBIGUOUS = "ambiguous";

    /// <summary>
    /// 찾으면 true와 친구 ID를, 못 찾으면 false와 실패 사유(<see cref="NOT_FOUND"/> 또는 <see cref="AMBIGUOUS"/> count=n)를 준다.
    /// </summary>
    public static bool TryFind(IEnumerable<AutoTestFriend> friends, string peerName, out ulong peerId, out string failReason)
    {
        peerId = 0;
        failReason = null;
        int matches = 0;

        foreach (AutoTestFriend friend in friends)
        {
            if (!string.Equals(friend.Name, peerName, StringComparison.Ordinal))
                continue;

            matches++;
            peerId = friend.Id;
        }

        if (matches == 1)
            return true;

        peerId = 0;
        failReason = matches == 0 ? NOT_FOUND : $"{AMBIGUOUS} count={matches}";
        return false;
    }
}
