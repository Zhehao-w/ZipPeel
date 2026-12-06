using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ZipPeel
{
    internal static class ArchiveSizeListing
    {
        private static readonly Regex TarFile = new Regex(@"^-\S+\s+\d+\s+\S+\s+\S+\s+(?<size>\d+)\s");

        internal static long? ReadSevenZip(string executable, string archive, string password)
        {
            var args = new List<string> { "l", "-slt", "-ba", "-sccUTF-8" };
            if (!string.IsNullOrEmpty(password))
                args.Add("-p" + password);
            args.AddRange(new[] { "--", archive });
            return Read(executable, args, line => line.StartsWith("Size = ", StringComparison.Ordinal)
                ? line.Substring(7) : null);
        }

        internal static long? ReadWindowsTar(string archive)
        {
            string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tar))
                return null;
            return Read(tar, new[] { "-tv", "--numeric-owner", "-f", archive }, line =>
            {
                Match item = TarFile.Match(line);
                return item.Success ? item.Groups["size"].Value : null;
            });
        }

        private static long? Read(string executable, IEnumerable<string> args, Func<string, string> readSize)
        {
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
                    var sizes = Task.Run(() => SumSizes(process.StandardOutput, readSize));
                    var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                    // Metadata is optional. Don't hold up extraction if listing takes too long.
                    bool finished = process.WaitForExit(5000);
                    if (!finished)
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) { }
                        process.WaitForExit();
                    }
                    errors.GetAwaiter().GetResult();
                    long total = sizes.GetAwaiter().GetResult();
                    return finished && process.ExitCode == 0 && total > 0 ? (long?)total : null;
                }
            }
            catch (Win32Exception) { return null; }
            catch (IOException) { return null; }
        }

        private static long SumSizes(StreamReader reader, Func<string, string> readSize)
        {
            long total = 0;
            bool valid = true;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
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
            return valid ? total : 0;
        }
    }
}
