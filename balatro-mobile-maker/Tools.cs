using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using static balatro_mobile_maker.Program;

namespace balatro_mobile_maker;

internal static class Tools
{

    public static bool DirectoryExists(string path) => Directory.Exists(path);

    public static bool FileExists(string path) => File.Exists(path);

    public static void EnsureDirectory(string path)
    {
        if (!Directory.Exists(path))
            Directory.CreateDirectory(path);
    }

    public static void TryDelete(string target)
    {
        if (Directory.Exists(target))
        {
            if (_verboseMode)
                Log($"Deleting \"{target}/\"...");
            Directory.Delete(target, true);
        }
        else if (File.Exists(target))
        {
            if (_verboseMode)
                Log($"Deleting \"{target}\"...");
            File.Delete(target);
        }
    }

    public static void TryDownloadFile(string name, string link, string fileName)
    {
        if (FileExists(fileName))
        {
            Log($"{fileName} already exists.");
            return;
        }

        Log($"Downloading {name}...");
        using var client = new WebClient();
        try
        {
            client.DownloadFile(link, fileName);
            Log($"{name} downloaded successfully.");
        }
        catch (Exception ex)
        {
            Log($"Failed to download {name}: {ex.Message}");
            Exit();
        }
    }

    public static void ExtractZip(string file, string directory)
    {
        try
        {
            ZipFile.ExtractToDirectory(file, directory, true);
        }
        catch (Exception ex)
        {
            Log($"Failed to extract {file}: {ex.Message}");
            Exit();
        }
    }

    public static void CopyDirectory(string sourceDir, string destinationDir, Func<string, bool>? excludeRelativePath = null)
    {
        if (!Directory.Exists(sourceDir))
            return;

        EnsureDirectory(destinationDir);

        foreach (string file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string relativePath = Path.GetRelativePath(sourceDir, file);
            if (excludeRelativePath != null && excludeRelativePath(relativePath))
                continue;

            string destPath = Path.Combine(destinationDir, relativePath);
            string? destDirectory = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDirectory))
                EnsureDirectory(destDirectory);

            File.Copy(file, destPath, true);
        }
    }

    public static void Log(string text) => Console.WriteLine(text);

    public static void Exit(int exitCode = 1)
    {
        View.Cleanup();
        Log("Press any key to exit...");
        Console.ReadKey();
        Environment.Exit(exitCode);
    }

    public static Process RunCommand(string command, string args)
    {
        List<string> outputBuffer = new();

        void HandleOutput(object sender, DataReceivedEventArgs e)
        {
            string? data = e.Data;
            if (string.IsNullOrWhiteSpace(data))
                return;

            string line;
            try
            {
                line = "[" + ((Process)sender).ProcessName + "]: " + data;
            }
            catch
            {
                line = data;
            }

            lock (outputBuffer)
            {
                outputBuffer.Add(line);
            }

            if (_verboseMode)
                Log(line);
        }

        Process commandLineProcess = new Process();
        commandLineProcess.StartInfo.FileName = command;
        commandLineProcess.StartInfo.CreateNoWindow = true;
        commandLineProcess.StartInfo.UseShellExecute = false;
        commandLineProcess.StartInfo.RedirectStandardOutput = true;
        commandLineProcess.StartInfo.RedirectStandardError = true;
        commandLineProcess.OutputDataReceived += HandleOutput;
        commandLineProcess.ErrorDataReceived += HandleOutput;
        commandLineProcess.StartInfo.Arguments = args;

        try
        {
            commandLineProcess.Start();
        }
        catch (Exception ex)
        {
            Log($"Failed to start command '{command} {args}': {ex.Message}");
            Exit();
        }

        commandLineProcess.BeginOutputReadLine();
        commandLineProcess.BeginErrorReadLine();
        commandLineProcess.WaitForExit();

        if (commandLineProcess.ExitCode != 0)
        {
            if (!_verboseMode && outputBuffer.Count > 0)
            {
                Log("Command output:");
                foreach (string line in outputBuffer)
                    Log(line);
            }

            Log($"Command '{command} {args}' failed with exit code {commandLineProcess.ExitCode}.");
            if (!_verboseMode)
                Log("Re-run with --verbose to see full output.");
            Exit();
        }

        return commandLineProcess;
    }

    public static string RunCommandCapture(string command, string args, bool failOnError = true)
    {
        ProcessStartInfo psi = new ProcessStartInfo
        {
            FileName = command,
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using Process? process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            Log($"Failed to start command '{command} {args}': {ex.Message}");
            Exit();
        }

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (failOnError && process.ExitCode != 0)
        {
            if (!string.IsNullOrWhiteSpace(stdout))
                Log(stdout);
            if (!string.IsNullOrWhiteSpace(stderr))
                Log(stderr);

            Log($"Command '{command} {args}' failed with exit code {process.ExitCode}.");
            if (!_verboseMode)
                Log("Re-run with --verbose to see full output.");
            Exit();
        }

        if (_verboseMode)
        {
            if (!string.IsNullOrWhiteSpace(stdout))
                Log(stdout);
            if (!string.IsNullOrWhiteSpace(stderr))
                Log(stderr);
        }

        return string.Join(Environment.NewLine, new[] { stdout.TrimEnd(), stderr.TrimEnd() }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    public static byte[] RunCommandCaptureBytes(string command, string args, bool failOnError = true)
    {
        ProcessStartInfo psi = new ProcessStartInfo
        {
            FileName = command,
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using Process? process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            Log($"Failed to start command '{command} {args}': {ex.Message}");
            Exit();
        }

        using MemoryStream ms = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(ms);
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (failOnError && process.ExitCode != 0)
        {
            if (!string.IsNullOrWhiteSpace(stderr))
                Log(stderr);

            Log($"Command '{command} {args}' failed with exit code {process.ExitCode}.");
            if (!_verboseMode)
                Log("Re-run with --verbose to see full output.");
            Exit();
        }

        if (_verboseMode && !string.IsNullOrWhiteSpace(stderr))
            Log(stderr);

        return ms.ToArray();
    }

    public static bool AskQuestion(string question)
    {
        string input = null;
        do
        {
            if (input != null)
                Log("Enter either 'Y' or 'N'!");
            Log(question + " (y/n):");
            input = Console.ReadLine()?.ToLower();
        } while (input != "y" && input != "n");

        return input == "y";
    }
}
