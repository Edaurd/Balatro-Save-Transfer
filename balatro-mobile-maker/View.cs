using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static balatro_mobile_maker.Constants;
using static balatro_mobile_maker.Program;
using static balatro_mobile_maker.Tools;

namespace balatro_mobile_maker;

/// <summary>
/// Command line UI for save transfers between Steam and Android.
/// </summary>
internal class View
{
    private const string AndroidPackageName = "com.unofficial.balatro";
    private const string TempDevicePath = "/data/local/tmp/balatro";
    private const string EndpointCacheFile = "adb-endpoint.txt";

    private static bool _cleanupDownloads;
    private bool _useWirelessAdb;
    private string _wirelessEndpoint = string.Empty;
    private string? _adbTarget;
    private string? _lastIp;
    private string? _lastPort;

    public void Begin()
    {
        Log("==== Balatro Save Transfer ====\n");

        if (!Platform.IsWindows)
        {
            Log("Save transfers are currently supported on Windows hosts only.");
            Exit();
        }

        if (!_verboseMode)
            _verboseMode = AskQuestion("Enable verbose logging?");

        _cleanupDownloads = AskQuestion("Delete downloaded Android platform tools when finished?");

        TransferDirection direction = PromptTransferDirection();
        if (direction == TransferDirection.None)
        {
            Log("No transfer selected. Exiting.");
            Cleanup();
            Exit(0);
        }

        switch (direction)
        {
            case TransferDirection.SteamToAndroid:
                TransferSteamToAndroid();
                break;
            case TransferDirection.AndroidToSteam:
                TransferAndroidToSteam();
                break;
        }

        Log("Finished!");
        Cleanup();
        Exit(0);
    }

    private TransferDirection PromptTransferDirection()
    {
        while (true)
        {
            Log("Select a transfer direction:");
            Log("1) Steam -> Android (push saves to phone)");
            Log("2) Android -> Steam (pull saves to PC)");
            Log("3) Cancel");
            string? choice = Console.ReadLine()?.Trim();

            switch (choice)
            {
                case "1":
                    return TransferDirection.SteamToAndroid;
                case "2":
                    return TransferDirection.AndroidToSteam;
                case "3":
                    return TransferDirection.None;
                default:
                    Log("Please enter 1, 2, or 3.");
                    break;
            }
        }
    }

    private void TransferSteamToAndroid()
    {
        string savePath = Platform.GetGameSaveLocation();
        if (!DirectoryExists(savePath))
        {
            Log($"Could not find Balatro saves at \"{savePath}\".");
            Exit();
        }

        PrepareAndroidPlatformTools();
        EnsureAdbConnection();

        Log("Pushing saves from Steam to Android device...");
        Log("If prompted, allow the USB Debugging connection on your Android device.");

        Adb($"shell rm -rf {TempDevicePath}");
        Adb($"shell mkdir {TempDevicePath}");
        Adb($"shell mkdir {TempDevicePath}/files");
        Adb($"shell mkdir {TempDevicePath}/files/save");
        Adb($"shell mkdir {TempDevicePath}/files/save/game");
        Adb($"push \"{savePath}\\.\" {TempDevicePath}/files/save/game");
        Adb($"shell am force-stop {AndroidPackageName}");
        Adb($"shell run-as {AndroidPackageName} cp -r {TempDevicePath}/files .");
        Adb($"shell rm -rf {TempDevicePath}");
        Adb("kill-server", useTarget: false);
    }

    private void TransferAndroidToSteam()
    {
        string savePath = Platform.GetGameSaveLocation();
        PrepareAndroidPlatformTools();
        EnsureAdbConnection();

        Log("Pulling saves from Android device to Steam...");
        Log("If prompted, allow the USB Debugging connection on your Android device.");

        if (AskQuestion("Backup existing Steam saves before overwriting?") && DirectoryExists(savePath))
        {
            string backupRoot = Path.Combine(savePath, "backup");
            EnsureDirectory(backupRoot);
            string backupPath = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMddHHmmss"));
            Log($"Backing up existing saves to \"{backupPath}\"...");
            CopyDirectory(savePath, backupPath, relativePath =>
            {
                // Skip copying any existing backups to avoid recursive bloat.
                string normalized = relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
                return normalized.StartsWith("backup" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            });
        }

        EnsureDirectory(savePath);

        // Remove only the save slots and settings file to avoid deleting mods/other files.
        TryDelete(Path.Combine(savePath, "settings.jkr"));
        foreach (int slot in new[] { 1, 2, 3 })
            TryDelete(Path.Combine(savePath, slot.ToString()));

        Adb($"shell am force-stop {AndroidPackageName}");

        string fileList = AdbCapture($"shell \"run-as {AndroidPackageName} sh -c 'cd files/save/game && find . -type f'\"");
        var relativeFiles = ParseFileList(fileList);
        if (relativeFiles.Count == 0)
        {
            Log("No save files found on device.");
            Exit();
        }

        foreach (string relative in relativeFiles)
        {
            string devicePath = $"files/save/game/{relative}";
            string localPath = Path.Combine(savePath, relative.Replace('/', Path.DirectorySeparatorChar));

            string? localDir = Path.GetDirectoryName(localPath);
            if (!string.IsNullOrEmpty(localDir))
                EnsureDirectory(localDir);

            byte[] data = AdbCaptureBytes($"exec-out run-as {AndroidPackageName} cat {EscapeShellPath(devicePath)}");
            File.WriteAllBytes(localPath, data);
        }

        Adb("kill-server", useTarget: false);
    }

    public static void Cleanup()
    {
        if (_cleanupDownloads)
        {
            Log("Deleting downloaded files...");
            TryDelete("platform-tools.zip");
            TryDelete("platform-tools");
        }
    }

    private void PrepareAndroidPlatformTools()
    {
        bool adbExists = FileExists(Path.Combine("platform-tools", "adb.exe")) ||
                         FileExists(Path.Combine("platform-tools", "platform-tools", "adb.exe"));

        if (!adbExists)
        {
            Log("Android platform-tools not found...");

            if (!FileExists("platform-tools.zip"))
                TryDownloadFile("platform-tools", PlatformToolsLink, "platform-tools.zip");

            Log("Extracting platform-tools...");
            ExtractZip("platform-tools.zip", ".");
        }

        LoadLastEndpoint();
        _useWirelessAdb = !AskQuestion("Use USB connection? (Y = USB, N = Wi-Fi ADB)");

        if (_useWirelessAdb)
        {
            string defaultIp = _lastIp ?? "";
            string defaultPort = _lastPort ?? "5555";

            Log($"Enter device IP [{defaultIp}]:");
            string ipInput = Console.ReadLine()?.Trim() ?? string.Empty;
            string ip = string.IsNullOrWhiteSpace(ipInput) ? defaultIp : ipInput;

            Log($"Enter device port [{defaultPort}]:");
            string portInput = Console.ReadLine()?.Trim() ?? string.Empty;
            string port = string.IsNullOrWhiteSpace(portInput) ? defaultPort : portInput;

            if (!string.IsNullOrWhiteSpace(ip) && !string.IsNullOrWhiteSpace(port))
            {
                _wirelessEndpoint = $"{ip}:{port}";
                SaveEndpoint(ip, port);
            }
            else
            {
                Log("No endpoint entered. Falling back to USB.");
                _useWirelessAdb = false;
            }
        }

        if (!_useWirelessAdb)
        {
            while (!AskQuestion("Is your Android device connected to the host with USB Debugging enabled?"))
                Log("Please enable USB Debugging on your Android device, and connect it to the host.");
        }
    }

    private void EnsureAdbConnection()
    {
        if (_useWirelessAdb && !string.IsNullOrWhiteSpace(_wirelessEndpoint))
        {
            Log($"Connecting to Android device at {_wirelessEndpoint} via ADB...");
            Platform.UseAdb($"connect {_wirelessEndpoint}");
        }

        SelectTargetDevice();
    }

    private void LoadLastEndpoint()
    {
        if (!FileExists(EndpointCacheFile))
            return;

        try
        {
            string content = File.ReadAllText(EndpointCacheFile).Trim();
            if (string.IsNullOrWhiteSpace(content))
                return;

            var parts = content.Split(':');
            if (parts.Length == 2)
            {
                _lastIp = parts[0];
                _lastPort = parts[1];
            }
        }
        catch
        {
            // Ignore cache read errors.
        }
    }

    private void SaveEndpoint(string ip, string port)
    {
        try
        {
            File.WriteAllText(EndpointCacheFile, $"{ip}:{port}");
        }
        catch
        {
            // Ignore cache write errors.
        }
    }

    private enum TransferDirection
    {
        None,
        SteamToAndroid,
        AndroidToSteam
    }

    private void Adb(string args, bool useTarget = true)
    {
        Platform.UseAdb(args, useTarget ? _adbTarget : null);
    }

    private string AdbCapture(string args, bool useTarget = true)
    {
        return Platform.RunAdbCapture(args, useTarget ? _adbTarget : null);
    }

    private byte[] AdbCaptureBytes(string args, bool useTarget = true)
    {
        return Platform.RunAdbCaptureBytes(args, useTarget ? _adbTarget : null);
    }

    private void SelectTargetDevice()
    {
        while (true)
        {
            var devices = GetConnectedDevices();
            var ready = devices.Where(d => d.State.Equals("device", StringComparison.OrdinalIgnoreCase)).ToList();
            var notReady = devices.Where(d => !d.State.Equals("device", StringComparison.OrdinalIgnoreCase)).ToList();

            foreach (var dev in notReady)
                Log($"Device {dev.Serial} is '{dev.State}'. Authorize it or enable USB debugging.");

            if (ready.Count == 0)
            {
                Log("No authorized devices detected. Connect/authorize a device, then press Enter to retry.");
                Console.ReadLine();
                continue;
            }

            if (ready.Count == 1)
            {
                _adbTarget = ready[0].Serial;
                Log($"Using device {_adbTarget}.");
                return;
            }

            Log("Multiple devices detected. Choose one:");
            for (int i = 0; i < ready.Count; i++)
            {
                string details = string.IsNullOrWhiteSpace(ready[i].Details) ? string.Empty : $" ({ready[i].Details})";
                Log($"{i + 1}) {ready[i].Serial}{details}");
            }

            string? choice = Console.ReadLine()?.Trim();
            if (int.TryParse(choice, out int index) && index >= 1 && index <= ready.Count)
            {
                _adbTarget = ready[index - 1].Serial;
                Log($"Using device {_adbTarget}.");
                return;
            }

            Log("Invalid selection. Try again.");
        }
    }

    private record AdbDevice(string Serial, string State, string Details);

    private static string EscapeShellPath(string path) => path.Replace(" ", "\\ ");

    private List<string> ParseFileList(string output)
    {
        List<string> files = new();
        if (string.IsNullOrWhiteSpace(output))
            return files;

        foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string entry = raw.Trim().TrimStart('.', '/');
            if (string.IsNullOrWhiteSpace(entry))
                continue;

            files.Add(entry.Replace('\\', '/'));
        }

        return files;
    }

    private static List<AdbDevice> GetConnectedDevices()
    {
        string output = Platform.RunAdbCapture("devices -l", failOnError: false);
        List<AdbDevice> devices = new();

        if (string.IsNullOrWhiteSpace(output))
            return devices;

        string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.StartsWith("List of devices"))
                continue;

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;

            string serial = parts[0];
            string state = parts[1];
            string details = string.Join(' ', parts.Skip(2));
            devices.Add(new AdbDevice(serial, state, details));
        }

        return devices;
    }
}
