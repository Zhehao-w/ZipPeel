using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZipPeel
{
    internal struct ArchiveListing
    {
        internal long? Size;
        internal bool Encrypted;
    }

    internal static class ArchiveSizeListing
    {
        private static readonly Regex TarFile = new Regex(@"^-\S+\s+\d+\s+\S+\s+\S+\s+(?<size>\d+)\s");

        internal static ArchiveListing ReadSevenZip(string executable, string archive, string password, CancellationToken cancellation)
        {
            var args = new List<string> { "l", "-slt", "-ba", "-sccUTF-8" };
            if (!string.IsNullOrEmpty(password))
                args.Add("-p" + password);
            args.AddRange(new[] { "--", archive });
            return Read(executable, args, cancellation, line => line.StartsWith("Size = ", StringComparison.Ordinal)
                ? line.Substring(7) : null, line => line.Equals("Encrypted = +", StringComparison.Ordinal));
        }

        internal static ArchiveListing ReadWindowsTar(string archive, CancellationToken cancellation)
        {
            string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tar))
                return default(ArchiveListing);
            return Read(tar, new[] { "-tv", "--numeric-owner", "-f", archive }, cancellation, line =>
            {
                Match item = TarFile.Match(line);
                return item.Success ? item.Groups["size"].Value : null;
            }, encryptedHeader: line => line.IndexOf("The archive header is encrypted", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static ArchiveListing Read(string executable, IEnumerable<string> args, CancellationToken cancellation, Func<string, string> readSize,
            Func<string, bool> encryptedEntry = null, Func<string, bool> encryptedHeader = null)
        {
            cancellation.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(executable, string.Join(" ", args.Select(ArchiveExtractor.QuoteArgument)))
            {
                WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables.Remove("TAR_OPTIONS");
            try
            {
                using (var process = Process.Start(start))
                {
                    process.StandardInput.Close();
                    var entries = Task.Run(() => ReadEntries(process.StandardOutput, readSize, encryptedEntry));
                    var encrypted = Task.Run(() => ReadEncryptionError(process.StandardError, encryptedHeader));
                    // Metadata is optional. Don't hold up extraction if listing takes too long.
                    bool finished = ExtractionProgress.WaitForExit(process.Handle, null, cancellation, 5000);
                    bool headersEncrypted = encrypted.GetAwaiter().GetResult();
                    ArchiveListing listing = entries.GetAwaiter().GetResult();
                    cancellation.ThrowIfCancellationRequested();
                    if (!finished)
                        return default(ArchiveListing);
                    if (process.ExitCode != 0)
                        return new ArchiveListing { Encrypted = headersEncrypted };
                    return listing;
                }
            }
            catch (Win32Exception) { return default(ArchiveListing); }
            catch (IOException) { return default(ArchiveListing); }
        }

        private static ArchiveListing ReadEntries(StreamReader reader, Func<string, string> readSize, Func<string, bool> encryptedEntry)
        {
            long total = 0;
            bool valid = true;
            bool encrypted = false;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (!encrypted && encryptedEntry != null)
                    encrypted = encryptedEntry(line);
                if (!valid)
                    continue;
                string value = readSize(line);
                if (value == null)
                    continue;
                long size;
                valid = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size) && size <= long.MaxValue - total;
                if (valid)
                    total += size;
            }
            return new ArchiveListing { Size = valid && total > 0 ? (long?)total : null, Encrypted = encrypted };
        }

        private static bool ReadEncryptionError(StreamReader reader, Func<string, bool> encryptedHeader)
        {
            if (encryptedHeader == null)
            {
                reader.BaseStream.CopyTo(Stream.Null);
                return false;
            }
            bool found = false;
            string line;
            while ((line = reader.ReadLine()) != null)
                found = found || encryptedHeader(line);
            return found;
        }
    }
}
