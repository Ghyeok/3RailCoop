using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// 개발 빌드에만 자동 테스트 시나리오(프로젝트 루트 AutoTest/*.json)를 exe 옆 AutoTest/로 복사한다 (S-801).
/// 출시용(개발 빌드가 아닌) 빌드에는 넣지 않는다.
/// </summary>
public class AutoTestBuildCopy : IPostprocessBuildWithReport
{
    private const string FOLDER = "AutoTest";

    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        if ((report.summary.options & BuildOptions.Development) == 0)
            return;

        string source = Path.Combine(Directory.GetCurrentDirectory(), FOLDER);
        string buildFolder = Path.GetDirectoryName(report.summary.outputPath);
        if (!Directory.Exists(source) || string.IsNullOrEmpty(buildFolder))
            return;

        string target = Path.Combine(buildFolder, FOLDER);
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source, "*.json"))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
    }
}
