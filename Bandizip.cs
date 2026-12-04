using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ZipPeel
{
    internal sealed class Bandizip
    {
        private readonly string executable;
        private readonly bool legacy;

        internal Bandizip(string executable)
        {
            this.executable = executable;
            legacy = string.Equals(Path.GetFileName(executable), "bc.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal static Bandizip Find()
        {
            var folders = new List<string> { AppDomain.CurrentDomain.BaseDirectory };
            foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA" })
            {
                string folder = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrWhiteSpace(folder))
                    folders.Add(Path.Combine(folder, "Bandizip"));
            }
            folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Bandizip"));
            const string appPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
            const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Bandizip";
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                {
                    AddRegistryFolder(folders, root, appPaths + "Bandizip.exe", "", true);
                    AddRegistryFolder(folders, root, appPaths + "bz.exe", "", true);
                    AddRegistryFolder(folders, root, uninstall, "InstallLocation", false);
                }
            }

            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            folders.AddRange(path.Split(Path.PathSeparator));
            foreach (string name in new[] { "bz.exe", "bc.exe" })
            foreach (string folder in folders)
            {
                string absolute = folder.Trim().Trim('"');
                if (absolute.Length < 3 || !Path.IsPathRooted(absolute))
                    continue;
                string candidate = Path.Combine(absolute, name);
                if (File.Exists(candidate))
                    return new Bandizip(candidate);
            }

            throw new FileNotFoundException("找不到 Bandizip 命令行程序。请安装桌面版 Bandizip，或把包含 bz.exe 的目录加入 PATH。");
        }

        private static void AddRegistryFolder(List<string> folders, RegistryKey root, string subkey, string value, bool isExecutable)
        {
            using (var key = root.OpenSubKey(subkey))
            {
                string path = key == null ? null : key.GetValue(value) as string;
                if (!string.IsNullOrWhiteSpace(path))
                    folders.Add(isExecutable ? Path.GetDirectoryName(path.Trim('"')) ?? "" : path);
            }
        }

        internal BandizipResult Extract(string archive, string destination, string password, Action<ulong> reportWritten)
        {
            var arguments = new List<string> { "x", "-y", "-p:" + password, "-aou", "-o:" + destination };
            if (!legacy)
                arguments.Add("-consolemode:utf8");
            arguments.Add("-");
            arguments.Add(archive);
            string commandLine = string.Join(" ", arguments.Select(QuoteArgument));
            string workingDirectory = Path.GetDirectoryName(executable);
            var result = new BandizipResult(Path.GetFileName(executable), password);
            if (legacy)
            {
                result.ExitCode = LegacyConsole.Run(executable, commandLine, workingDirectory, result.ReadLine, reportWritten);
                return result;
            }

            var start = new ProcessStartInfo(executable, commandLine)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(start))
            {
                process.StandardInput.Close();
                var stdout = Task.Run(() => ReadOutput(process.StandardOutput, result));
                var stderr = Task.Run(() => ReadOutput(process.StandardError, result));
                ExtractionProgress.WaitForExit(process.Handle, reportWritten);
                Task.WaitAll(stdout, stderr);
                result.ExitCode = process.ExitCode;
            }
            return result;
        }

        private static void ReadOutput(StreamReader stream, BandizipResult result)
        {
            string line;
            while ((line = stream.ReadLine()) != null)
                result.ReadLine(line);
        }

        internal static string QuoteArgument(string value)
        {
            var quoted = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                quoted.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes);
                quoted.Append(character);
                backslashes = 0;
            }
            return quoted.Append('\\', backslashes * 2).Append('"').ToString();
        }
    }

    internal sealed class BandizipResult
    {
        private static readonly Regex MemberError = new Regex(@"^Error\s*-\s*.+\(0x(?<code>[0-9a-f]{8}):[^\r\n]*\)\s*$", RegexOptions.IgnoreCase);
        private static readonly Regex DirectPasswordError = new Regex(@"^ERROR:\s*(?:Invalid password|Wrong password|Password (?:is )?(?:incorrect|invalid|needed|required))\.?$", RegexOptions.IgnoreCase);
        private readonly List<string> errors = new List<string>();
        private readonly Queue<string> tail = new Queue<string>();
        private readonly string executable;
        private readonly string password;
        private bool passwordError;
        private bool otherError;
        internal int ExitCode { get; set; }
        internal bool Success { get { return ExitCode == 0 && !passwordError && !otherError; } }
        internal bool WrongPassword { get { return !Success && passwordError && !otherError; } }

        internal BandizipResult(string executable, string password)
        {
            this.executable = executable;
            this.password = password;
        }

        internal bool ReadLine(string line)
        {
            line = line.Trim().TrimStart('\uFEFF');
            if (line.Length == 0)
                return false;

            lock (errors)
            {
                bool prompt = line.Equals("Enter password:", StringComparison.OrdinalIgnoreCase);
                if (line.StartsWith("Enter password:ERROR:", StringComparison.OrdinalIgnoreCase))
                    line = line.Substring("Enter password:".Length);

                Match member = MemberError.Match(line);
                string code = member.Groups["code"].Value.ToLowerInvariant();
                bool definitePassword = prompt || DirectPasswordError.IsMatch(line) || code == "a0000020" || code == "a0000021";
                bool definiteOther = !definitePassword && (member.Success || line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Error - ", StringComparison.OrdinalIgnoreCase));
                passwordError |= definitePassword;
                otherError |= definiteOther;

                string safe = line.Length > 320 ? line.Substring(0, 320) + "…" : line;
                if (!string.IsNullOrEmpty(password))
                    safe = safe.Replace("-p:" + password, "-p:***");
                if ((definitePassword || definiteOther) && errors.Count < 5 && !errors.Contains(safe))
                    errors.Add(safe);
                if (tail.Count == 4)
                    tail.Dequeue();
                tail.Enqueue(safe);
                return prompt;
            }
        }

        internal string Describe()
        {
            string code = executable + " 退出码 " + ExitCode;
            return errors.Count > 0
                ? string.Join(Environment.NewLine, errors) + Environment.NewLine + code
                : code + Environment.NewLine + string.Join(Environment.NewLine, tail);
        }
    }
}
