using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZipPeel
{
    internal sealed class ArchiveExtractor
    {
        internal readonly ExtractionTool Tool;
        private readonly string executable;
        private readonly bool legacyBandizip;

        internal string Name { get { return ArchiveTools.Name(Tool); } }

        internal ArchiveExtractor(ExtractionTool tool, string executable)
        {
            Tool = tool;
            this.executable = executable;
            legacyBandizip = tool == ExtractionTool.Bandizip &&
                string.Equals(Path.GetFileName(executable), "bc.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal bool Supports(ArchiveInput input)
        {
            if (input.Format == null)
                return true;
            if (Tool == ExtractionTool.WindowsZip)
                return input.Format == ".zip" && !input.IsSplit;
            if (Tool == ExtractionTool.WinRar)
                return input.Format == ".rar";
            if (Tool == ExtractionTool.SevenZip && string.Equals(Path.GetFileName(executable), "7za.exe", StringComparison.OrdinalIgnoreCase))
                return input.Format != ".rar";
            return true;
        }

        internal ExtractionResult Extract(string archive, string destination, string password, Action<ulong> reportWritten,
            CancellationToken cancellation)
        {
            return Run(archive, password, Arguments(archive, destination, password), reportWritten, cancellation);
        }

        internal ArchiveListing ReadSevenZipListing(string archive, string password, bool split, CancellationToken cancellation)
        {
            if (Tool == ExtractionTool.SevenZip)
                return ArchiveSizeListing.ReadSevenZip(executable, archive, password, cancellation);
            return split ? default(ArchiveListing) : ArchiveSizeListing.ReadWindowsTar(archive, cancellation);
        }

        internal bool CheckSplitEncryption(string archive, CancellationToken cancellation)
        {
            if (Tool != ExtractionTool.Bandizip)
                return false;

            // With no readable listing, look for a password prompt. Bound the cost
            // for unencrypted volumes and never fail a completed extraction on probe errors.
            using (var probe = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                probe.CancelAfter(1500);
                try { return ConfirmsPasswordRequired(archive, probe.Token); }
                catch (OperationCanceledException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    return false;
                }
                catch (System.ComponentModel.Win32Exception) { return false; }
                catch (IOException) { return false; }
            }
        }

        internal bool ConfirmsPasswordRequired(string archive, CancellationToken cancellation)
        {
            if (Tool != ExtractionTool.Bandizip)
                return false;
            var arguments = new List<string> { "t", "-y", "-p:" };
            if (!legacyBandizip)
                arguments.Add("-consolemode:utf8");
            arguments.AddRange(new[] { "-", archive });
            return Run(archive, null, arguments, null, cancellation).WrongPassword;
        }

        private ExtractionResult Run(string archive, string password, IEnumerable<string> arguments, Action<ulong> reportWritten,
            CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            string commandLine = string.Join(" ", arguments.Select(QuoteArgument));
            string workingDirectory = Path.GetDirectoryName(executable);
            var result = new ExtractionResult(Tool, Path.GetFileName(executable), archive, password);
            if (legacyBandizip)
            {
                result.ExitCode = LegacyConsole.Run(executable, commandLine, workingDirectory, result.ReadLine, reportWritten, cancellation);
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
            // bsdtar reads options from TAR_OPTIONS on some builds. Keep extraction options under our control.
            if (Tool == ExtractionTool.WindowsZip)
                start.EnvironmentVariables.Remove("TAR_OPTIONS");

            using (var process = Process.Start(start))
            {
                process.StandardInput.Close();
                var stdout = Task.Run(() => ReadOutput(process.StandardOutput, result));
                var stderr = Task.Run(() => ReadOutput(process.StandardError, result));
                ExtractionProgress.WaitForExit(process.Handle, reportWritten, cancellation);
                Task.WaitAll(stdout, stderr);
                cancellation.ThrowIfCancellationRequested();
                result.ExitCode = process.ExitCode;
            }
            return result;
        }

        private IEnumerable<string> Arguments(string archive, string destination, string password)
        {
            switch (Tool)
            {
                case ExtractionTool.Bandizip:
                    var bandizip = new List<string> { "x", "-y", "-p:" + password, "-aou", "-o:" + destination };
                    if (!legacyBandizip)
                        bandizip.Add("-consolemode:utf8");
                    bandizip.AddRange(new[] { "-", archive });
                    return bandizip;

                case ExtractionTool.SevenZip:
                    var sevenZip = new List<string> { "x", "-y", "-aou", "-sccUTF-8", "-o" + destination };
                    if (!string.IsNullOrEmpty(password))
                        sevenZip.Add("-p" + password);
                    sevenZip.AddRange(new[] { "--", archive });
                    return sevenZip;

                case ExtractionTool.WinRar:
                    return new[] { "x", "-cfg-", "-y", "-or", "-scfc", string.IsNullOrEmpty(password) ? "-p-" : "-p" + password,
                        "--", archive, destination + Path.DirectorySeparatorChar };

                case ExtractionTool.WindowsZip:
                    var windows = new List<string> { "-x", "-k", "-f", archive, "-C", destination };
                    if (!string.IsNullOrEmpty(password))
                        windows.AddRange(new[] { "--passphrase", password });
                    return windows;

                default:
                    throw new InvalidOperationException("No extraction backend selected.");
            }
        }

        private static void ReadOutput(StreamReader stream, ExtractionResult result)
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

    internal sealed class ExtractionResult
    {
        private const string BandizipPasswordReason = @"(?:Invalid password|Wrong password|Password (?:is )?(?:incorrect|invalid|needed|required))\.?";
        private static readonly Regex BandizipMemberError = new Regex(
            @"^Error\s*-\s*.+\((?:0x(?<code>[0-9a-f]{8}):[^\r\n]*|(?<password>" + BandizipPasswordReason + @")\s*)\)\s*$",
            RegexOptions.IgnoreCase);
        private static readonly Regex BandizipPasswordError = new Regex(@"^ERROR:\s*" + BandizipPasswordReason + "$", RegexOptions.IgnoreCase);
        private static readonly Regex BandizipPasswordOrDamage = new Regex(
            @"^Error\s*-\s*.+\(The password is invalid or the file is broken\.?\s*\)$", RegexOptions.IgnoreCase);
        private static readonly Regex BandizipUncodedMemberError = new Regex(@"^Error\s*-\s*.+\s+\([^\r\n]+\)$", RegexOptions.IgnoreCase);
        private static readonly Regex BandizipOpenError = new Regex(@"^(?:Enter password:\s*)?ERROR:\s*Can't open archive\s*\(0xa0000003\)\.?$", RegexOptions.IgnoreCase);
        private static readonly Regex SevenZipPasswordOrDamage = new Regex(
            @"^(?:ERROR:\s*)?(?:(?:CRC Failed|Data Error) in encrypted file\. Wrong password\?(?:\s*:\s*.+)?|" +
            @"(?:Headers Error in encrypted archive|(?:.+\s+:\s+)?Can\s*not open encrypted archive)\. Wrong password\?)$",
            RegexOptions.IgnoreCase);
        private readonly List<string> errors = new List<string>();
        private readonly Queue<string> tail = new Queue<string>();
        private readonly ExtractionTool tool;
        private readonly string executable;
        private readonly string archive;
        private readonly string password;
        private bool passwordError;
        private bool otherError;
        private bool bandizipOpenError;
        private bool bandizipPasswordOrDamage;
        private bool bandizipUncodedMemberError;
        private bool sevenZipPasswordOrDamage;

        internal int ExitCode { get; set; }
        private bool HardFailure { get { return otherError || bandizipUncodedMemberError; } }
        // Legacy Bandizip can print bare filenames indistinguishable from diagnostics.
        internal bool Success { get { return ExitCode == 0 && (tool == ExtractionTool.Bandizip ||
            (!passwordError && !HardFailure && !sevenZipPasswordOrDamage)); } }
        internal bool WrongPassword { get { return !Success && ((passwordError && !HardFailure) || (tool == ExtractionTool.WinRar && ExitCode == 11)); } }
        internal bool AmbiguousOpenFailure { get { return ExitCode == 1 && bandizipOpenError && !HardFailure; } }
        internal bool BandizipEncryptedMemberFailure { get { return ExitCode != 0 && bandizipPasswordOrDamage && !HardFailure; } }
        internal bool EncryptedArchiveFailure { get { return ExitCode != 0 && sevenZipPasswordOrDamage && !HardFailure; } }

        internal ExtractionResult(ExtractionTool tool, string executable, string archive, string password)
        {
            this.tool = tool;
            this.executable = executable;
            this.archive = archive;
            this.password = password;
        }

        internal bool ReadLine(string line)
        {
            line = line.Trim().TrimStart('\uFEFF');
            if (line.Length == 0)
                return false;

            bool prompt = tool == ExtractionTool.Bandizip && line.Equals("Enter password:", StringComparison.OrdinalIgnoreCase);
            bool openError = tool == ExtractionTool.Bandizip && BandizipOpenError.IsMatch(line);
            bool passwordOrDamage = tool == ExtractionTool.Bandizip && BandizipPasswordOrDamage.IsMatch(line);
            bool encryptedArchiveFailure = tool == ExtractionTool.SevenZip && SevenZipPasswordOrDamage.IsMatch(line);
            bool definitePassword;
            bool definiteOther;
            Classify(line, prompt, out definitePassword, out definiteOther);
            bool uncodedMemberError = tool == ExtractionTool.Bandizip && !definitePassword && !definiteOther &&
                !passwordOrDamage && BandizipUncodedMemberError.IsMatch(line);
            lock (errors)
            {
                passwordError |= definitePassword;
                bandizipOpenError |= openError;
                bandizipPasswordOrDamage |= passwordOrDamage;
                bandizipUncodedMemberError |= uncodedMemberError;
                sevenZipPasswordOrDamage |= encryptedArchiveFailure;
                otherError |= definiteOther && !openError && !passwordOrDamage && !encryptedArchiveFailure;
                if (!string.IsNullOrEmpty(password))
                    line = line.Replace("-p:" + password, "-p:***").Replace("-p" + password, "-p***")
                        .Replace("--passphrase " + password, "--passphrase ***");
                string safe = line.Length > 320 ? line.Substring(0, 320) + "…" : line;
                if ((definitePassword || definiteOther || passwordOrDamage || encryptedArchiveFailure || uncodedMemberError) &&
                    errors.Count < 5 && !errors.Contains(safe))
                    errors.Add(safe);
                if (tail.Count == 4)
                    tail.Dequeue();
                tail.Enqueue(safe);
            }
            return prompt;
        }

        private void Classify(string line, bool prompt, out bool wrong, out bool other)
        {
            const StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
            bool error;
            switch (tool)
            {
                case ExtractionTool.Bandizip:
                    if (line.StartsWith("Enter password:ERROR:", ignoreCase))
                        line = line.Substring("Enter password:".Length);
                    var member = BandizipMemberError.Match(line);
                    string code = member.Groups["code"].Value.ToLowerInvariant();
                    wrong = prompt || BandizipPasswordError.IsMatch(line) || member.Groups["password"].Success ||
                        code == "a0000020" || code == "a0000021";
                    error = member.Success || line.StartsWith("ERROR:", ignoreCase);
                    break;

                case ExtractionTool.SevenZip:
                    wrong = line.StartsWith("Enter password (will not be echoed):", ignoreCase) ||
                        line.Equals("Enter password:", ignoreCase) || line.Equals("ERROR: Wrong password", ignoreCase) ||
                        line.StartsWith("ERROR: Wrong password :", ignoreCase) || line.StartsWith("ERROR: Wrong password:", ignoreCase);
                    string detail = line.StartsWith("ERROR:", ignoreCase) ? line.Substring(6).Trim() : string.Empty;
                    error = detail.Length > 0 && !detail.Equals(archive, ignoreCase);
                    break;

                case ExtractionTool.WinRar:
                    wrong = line.StartsWith("Incorrect password for ", ignoreCase);
                    error = line.IndexOf("checksum error", ignoreCase) >= 0 || line.IndexOf("Unexpected end of archive", ignoreCase) >= 0;
                    break;

                default:
                    wrong = line.IndexOf(": Incorrect passphrase:", ignoreCase) >= 0 ||
                        line.IndexOf(": Couldn't read passphrase:", ignoreCase) >= 0 ||
                        line.IndexOf(": Passphrase required:", ignoreCase) >= 0;
                    error = !line.EndsWith("Error exit delayed from previous errors", ignoreCase);
                    break;
            }
            other = error && !wrong;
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
