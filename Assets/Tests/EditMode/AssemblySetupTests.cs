using NUnit.Framework;

/// <summary>
/// 게임 코드가 ThreeRailCoop 어셈블리로 분리되어 EditMode 테스트에서 참조되는지 확인한다.
/// </summary>
public class AssemblySetupTests
{
    [Test]
    public void GameScripts_CompileIntoGameAssembly()
    {
        Assert.AreEqual("ThreeRailCoop", typeof(SteamAvatarUtility).Assembly.GetName().Name);
    }

    [Test]
    public void AutoTestScripts_CompileIntoSeparateAssembly()
    {
        // 2PC 자동 테스트 코드는 별도 어셈블리라, 게임 코드가 자동 테스트 타입에 기대면 컴파일되지 않는다.
        Assert.AreEqual("ThreeRailCoop.AutoTest", typeof(AutoTestRunner).Assembly.GetName().Name);
    }
}
