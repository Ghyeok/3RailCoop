using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// <summary>
/// Steam 클라이언트 설치 확인과 실행 (S-403, D-010).
/// 개발 빌드(앱 ID 480, steam_appid.txt)에서는 RestartAppIfNecessary가 동작하지 않아 steam:// URL로 실행한다.
/// </summary>
public static class SteamClientApp
{
    private const string LAUNCH_URL = "steam://open/main";

    /// <summary>
    /// Windows에서는 Steam 설치 프로그램이 컴퓨터 전체에 등록하는 steam:// 실행 명령
    /// (HKCR\steam\Shell\Open\Command, 예: "C:\...\steam.exe" -- "%1")의 실행 파일이 있는지 본다.
    /// 실행에 쓰는 것과 같은 등록이라, 이 PC의 다른 Windows 계정이 설치한 Steam도 설치된 것으로 본다.
    /// 다른 플랫폼은 확인하지 않고 설치된 것으로 본다.
    /// </summary>
    public static bool IsInstalled()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        string command = ReadClassesRootString(@"steam\Shell\Open\Command");
        string steamExe = GetExecutablePath(command);
        return !string.IsNullOrEmpty(steamExe) && File.Exists(steamExe);
#else
        return true;
#endif
    }

    /// <summary>
    /// Steam 클라이언트를 실행한다. 이미 실행 중이면 Steam 창을 띄운다.
    /// </summary>
    public static void Launch()
    {
        Application.OpenURL(LAUNCH_URL);
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    // Microsoft.Win32.Registry는 .NET Standard 2.1 빌드에서 쓸 수 없어 Windows API를 직접 부른다.
    private static readonly IntPtr HKEY_CLASSES_ROOT = new IntPtr(unchecked((int)0x80000000));
    private const uint RRF_RT_REG_SZ = 0x00000002;
    private const int ERROR_SUCCESS = 0;
    private const int MAX_VALUE_CHARS = 1024;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegGetValueW(IntPtr hkey, string subKey, string valueName, uint flags,
        IntPtr type, StringBuilder data, ref uint dataBytes);

    /// <summary>
    /// 키의 기본 값을 읽는다. 없으면 null이다.
    /// </summary>
    private static string ReadClassesRootString(string subKey)
    {
        var buffer = new StringBuilder(MAX_VALUE_CHARS);
        uint dataBytes = MAX_VALUE_CHARS * sizeof(char);
        int result = RegGetValueW(HKEY_CLASSES_ROOT, subKey, null, RRF_RT_REG_SZ, IntPtr.Zero, buffer, ref dataBytes);
        return result == ERROR_SUCCESS ? buffer.ToString() : null;
    }

    /// <summary>
    /// 실행 명령의 첫 토큰(따옴표로 감싼 경로 또는 공백 앞까지)을 돌려준다.
    /// </summary>
    private static string GetExecutablePath(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return null;

        command = command.Trim();
        if (command[0] == '"')
        {
            int end = command.IndexOf('"', 1);
            return end > 1 ? command.Substring(1, end - 1) : null;
        }

        int space = command.IndexOf(' ');
        return space < 0 ? command : command.Substring(0, space);
    }
#endif
}
