using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace ZipPeel
{
    internal enum ExtractionTool { Automatic, Bandizip, SevenZip, WinRar, WindowsZip }

    internal sealed class ArchiveTools
    {
        private readonly ArchiveExtractor[] tools;

        internal ArchiveTools(params ArchiveExtractor[] tools)
        {
            this.tools = tools.Where(tool => tool != null).OrderBy(tool => tool.Tool).ToArray();
        }

        internal static ArchiveTools Discover()
        {
            return new ArchiveTools(
                Find(ExtractionTool.Bandizip, "Bandizip", "Bandizip", new[] { "Bandizip.exe", "bz.exe" }, "bz.exe", "bc.exe"),
                Find(ExtractionTool.SevenZip, "7-Zip", "7-Zip", new[] { "7zFM.exe", "7z.exe" }, "7z.exe", "7zz.exe", "7za.exe"),
                Find(ExtractionTool.WinRar, "WinRAR", "WinRAR archiver", new[] { "WinRAR.exe", "Rar.exe" }, "Rar.exe"),
                Available(ExtractionTool.WindowsZip, Path.Combine(Environment.SystemDirectory, "tar.exe")));
        }

        internal IEnumerable<ExtractionTool> Choices()
        {
            return new[] { ExtractionTool.Automatic }.Concat(tools.Select(tool => tool.Tool).Distinct());
        }

        internal ArchiveExtractor For(ExtractionTool selection, ArchiveInput input)
        {
            foreach (var tool in tools)
            {
                if ((selection == ExtractionTool.Automatic || selection == tool.Tool) && tool.Supports(input))
                    return tool;
            }

            if (input.Format == null)
                throw new NotSupportedException("未找到可尝试解压此文件的工具。");

            string format = input.Format.Substring(1).ToUpperInvariant() + (input.IsSplit ? " 分卷" : "");
            string message = selection == ExtractionTool.Automatic
                ? "未找到可解压 " + format + " 的工具。"
                : Name(selection) + " 无法解压此 " + format + "。请在「解压工具」中选择自动或其他工具。";
            throw new NotSupportedException(message);
        }

        internal static string Name(ExtractionTool tool)
        {
            switch (tool)
            {
                case ExtractionTool.Bandizip: return "Bandizip";
                case ExtractionTool.SevenZip: return "7-Zip";
                case ExtractionTool.WinRar: return "WinRAR";
                case ExtractionTool.WindowsZip: return "Windows ZIP";
                default: return "自动选择";
            }
        }

        private static ArchiveExtractor Available(ExtractionTool tool, string path)
        {
            return File.Exists(path) ? new ArchiveExtractor(tool, path) : null;
        }

        private static ArchiveExtractor Find(ExtractionTool tool, string folder, string uninstallName,
            string[] appNames, params string[] consoleNames)
        {
            var folders = new List<string> { AppDomain.CurrentDomain.BaseDirectory };
            foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA" })
            {
                string root = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrWhiteSpace(root))
                    folders.Add(Path.Combine(root, folder));
            }
            folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", folder));
            AddRegistryFolders(folders, uninstallName, appNames);
            folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));

            foreach (string name in consoleNames)
            foreach (string candidate in folders.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string absolute = candidate.Trim().Trim('"');
                if (absolute.Length < 3 || !Path.IsPathRooted(absolute) || absolute.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    continue;
                var extractor = Available(tool, Path.Combine(absolute, name));
                if (extractor != null)
                    return extractor;
            }
            return null;
        }

        private static void AddRegistryFolders(List<string> folders, string uninstallName, string[] appNames)
        {
            const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";
            const string appPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                {
                    using (var key = root.OpenSubKey(uninstall + uninstallName))
                    {
                        string location = key == null ? null : key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(location))
                            folders.Add(location);
                    }
                    foreach (string app in appNames)
                    using (var key = root.OpenSubKey(appPaths + app))
                    {
                        string path = key == null ? null : key.GetValue("") as string;
                        if (!string.IsNullOrWhiteSpace(path))
                            folders.Add(Path.GetDirectoryName(path.Trim().Trim('"')) ?? "");
                    }
                }
            }
        }
    }
}
