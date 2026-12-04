using NUnit.Framework;

/// <summary>
/// 인게임 씬을 불러온 순간의 상대 끊김 판단 (S-702, D-027). 복귀 시점·팝업은 <see cref="LobbyReturnStateTests"/>, 로비 화면 선택은 <see cref="LobbyScreenRulesTests"/>가 확인한다.
/// </summary>
public class LobbyReturnRulesTests
{
    [Test]
    public void PeerGoneOnLoad_NetworkStopped()
    {
        // 게스트: 호스트의 불러오기 이벤트를 받은 뒤 씬이 들어오기 전에 NGO가 멈췄다.
        Assert.IsTrue(LobbyReturnRules.IsPeerGoneOnLoad(false, false, 0));
    }

    [Test]
    public void PeerGoneOnLoad_HostWithoutGuest()
    {
        Assert.IsTrue(LobbyReturnRules.IsPeerGoneOnLoad(true, true, 1));
        Assert.IsFalse(LobbyReturnRules.IsPeerGoneOnLoad(true, true, 2));
    }

    [Test]
    public void PeerGoneOnLoad_ConnectedGuest_NotGone()
    {
        Assert.IsFalse(LobbyReturnRules.IsPeerGoneOnLoad(true, false, 0));
    }
}
