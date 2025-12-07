using System;
using System.IO;
using System.Runtime.InteropServices;
using static balatro_mobile_maker.Tools;

namespace balatro_mobile_maker;

internal static class Platform
{
    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public static void UseAdb(string args, string? device = null)
    {
        string adbExe = ResolveAdbPath();
        string prefix = string.IsNullOrWhiteSpace(device) ? string.Empty : $"-s {device} ";
        RunCommand(adbExe, prefix + args);
    }

    public static string RunAdbCapture(string args, string? device = null, bool failOnError = true)
    {
        string adbExe = ResolveAdbPath();
        string prefix = string.IsNullOrWhiteSpace(device) ? string.Empty : $"-s {device} ";
        return RunCommandCapture(adbExe, prefix + args, failOnError);
    }

    public static byte[] RunAdbCaptureBytes(string args, string? device = null, bool failOnError = true)
    {
        string adbExe = ResolveAdbPath();
        string prefix = string.IsNullOrWhiteSpace(device) ? string.Empty : $"-s {device} ";
        return RunCommandCaptureBytes(adbExe, prefix + args, failOnError);
    }

    public static string GetGameSaveLocation()
    {
        if (IsWindows)
            return Environment.GetEnvironmentVariable("AppData") + "\\Balatro";

        return ".";
    }

    private static string ResolveAdbPath()
    {
        string[] candidates =
        [
            @"platform-tools\adb.exe",
            @"platform-tools\platform-tools\adb.exe",
            "adb"
        ];

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return "adb";
    }
}
