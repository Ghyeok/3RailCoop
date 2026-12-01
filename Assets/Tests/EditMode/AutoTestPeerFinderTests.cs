using NUnit.Framework;

/// <summary>
/// 자동 테스트 상대를 Steam 친구 표시 이름으로 찾는다 (S-801).
/// </summary>
public class AutoTestPeerFinderTests
{
    [Test]
    public void OneMatch_Found()
    {
        var friends = new[] { new AutoTestFriend(1, "Alice"), new AutoTestFriend(2, "Konyaku") };

        Assert.IsTrue(AutoTestPeerFinder.TryFind(friends, "Konyaku", out ulong id, out string reason));
        Assert.AreEqual(2UL, id);
        Assert.IsNull(reason);
    }

    [Test]
    public void NoMatch_NotFound()
    {
        var friends = new[] { new AutoTestFriend(1, "Alice") };

        Assert.IsFalse(AutoTestPeerFinder.TryFind(friends, "Konyaku", out ulong id, out string reason));
        Assert.AreEqual(0UL, id);
        Assert.AreEqual(AutoTestPeerFinder.NOT_FOUND, reason);
    }

    [Test]
    public void EmptyFriendList_NotFound()
    {
        Assert.IsFalse(AutoTestPeerFinder.TryFind(new AutoTestFriend[0], "Konyaku", out _, out string reason));
        Assert.AreEqual(AutoTestPeerFinder.NOT_FOUND, reason);
    }

    [Test]
    public void SeveralMatches_Ambiguous()
    {
        var friends = new[] { new AutoTestFriend(1, "Konyaku"), new AutoTestFriend(2, "Konyaku"), new AutoTestFriend(3, "Bob") };

        Assert.IsFalse(AutoTestPeerFinder.TryFind(friends, "Konyaku", out ulong id, out string reason));
        Assert.AreEqual(0UL, id);
        Assert.AreEqual($"{AutoTestPeerFinder.AMBIGUOUS} count=2", reason);
    }

    [Test]
    public void NameDiffersInCase_NotFound()
    {
        var friends = new[] { new AutoTestFriend(1, "konyaku") };

        Assert.IsFalse(AutoTestPeerFinder.TryFind(friends, "Konyaku", out _, out string reason));
        Assert.AreEqual(AutoTestPeerFinder.NOT_FOUND, reason);
    }
}
