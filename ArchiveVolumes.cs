using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZipPeel
{
    internal sealed class ArchiveInput
    {
        internal readonly string Entry;
        internal readonly string Format;
        internal readonly string OutputStem;
        internal readonly ISet<string> Volumes;
        internal readonly string Issue;
        private readonly string correctedEntry;
        internal bool IsSplit { get { return Volumes != null; } }

        internal ArchiveInput(string entry, string format, string stem = null, ISet<string> volumes = null, string issue = null,
            string correctedEntry = null)
        {
            Entry = entry;
            Format = format;
            OutputStem = stem;
            Volumes = volumes;
            Issue = issue;
            this.correctedEntry = correctedEntry;
        }

        internal ArchiveInput RestoreFirstVolumeName()
        {
            if (correctedEntry == null)
                return this;

            if (File.Exists(correctedEntry) || Directory.Exists(correctedEntry))
                throw new IOException("首卷名称已被占用。" + correctedEntry);
            File.Move(Entry, correctedEntry);
            var renamed = new HashSet<string>(Volumes, StringComparer.OrdinalIgnoreCase);
            renamed.Remove(Entry);
            renamed.Add(correctedEntry);
            return new ArchiveInput(correctedEntry, Format, OutputStem, renamed);
        }

        internal static ArchiveInput Identify(string path, bool inferMissingFromName = true, bool includeZipContainers = false)
        {
            var split = ArchiveVolumes.Identify(path, inferMissingFromName, includeZipContainers);
            if (split != null)
                return split;

            string format = ArchiveFormat.GetExtension(path, includeZipContainers);
            if (format == null)
                return null;
            if (format == ".zip" && ArchiveVolumeHeaders.HasZipSplitMarker(path))
                return new ArchiveInput(path, format, issue: "文件带有 ZIP 分卷标记。请恢复原始卷名，并把 .zip、.z01 等分卷放在同一文件夹。");
            return new ArchiveInput(path, format);
        }
    }

    internal static class ArchiveVolumes
    {
        private static readonly Regex NumericSuffix = new Regex(
            @"^(?<stem>.+\.7z)\.(?<number>0{2,8}1)(?<added>\..+)$|^(?<stem>.+)\.(?<number>[0-9]{3,9})$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ZipSuffix = new Regex(@"^(?<stem>.+)\.z(?<number>[0-9]{2,9})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex RarSuffix = new Regex(@"^(?<stem>.+)\.part(?<number>[0-9]{1,9})\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex OldRarSuffix = new Regex(@"^(?<stem>.+)\.(?<letter>[r-z])(?<number>[0-9]{2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

        internal static bool HasAddedFirstVolumeSuffix(string name)
        {
            return NumericSuffix.Match(name).Groups["added"].Success;
        }

        internal static ArchiveInput Identify(string path, bool inferMissingFromName, bool includeZipContainers = false)
        {
            string name = Path.GetFileName(path);
            var numbered = NumericSuffix.Match(name);
            if (numbered.Success && Number(numbered) > 0)
                return IdentifyNumbered(path, numbered, inferMissingFromName, includeZipContainers);

            string extension = Path.GetExtension(name);
            var zipPart = ZipSuffix.Match(name);
            var rarPart = RarSuffix.Match(name);
            var oldRarPart = OldRarSuffix.Match(name);
            if (rarPart.Success || oldRarPart.Success || PathComparer.Equals(extension, ".rar"))
            {
                var volume = IdentifyRar(path, rarPart, oldRarPart);
                if (volume != null)
                    return volume;
            }

            if (zipPart.Success || PathComparer.Equals(extension, ".zip"))
                return IdentifyZip(path, zipPart, inferMissingFromName, includeZipContainers);
            return null;
        }

        private static ArchiveInput IdentifyZip(string path, Match selected, bool inferMissingFromName, bool includeZipContainers)
        {
            string parent = Path.GetDirectoryName(path);
            string stem = selected.Success ? selected.Groups["stem"].Value : Path.GetFileNameWithoutExtension(path);
            string entry = selected.Success ? Path.Combine(parent, stem + ".zip") : path;
            bool hasEntry = File.Exists(entry);
            int? lastDisk = hasEntry ? ArchiveVolumeHeaders.ZipLastDisk(entry) : null;
            string first = Path.Combine(parent, stem + ".z01");
            bool marked = !lastDisk.HasValue && File.Exists(first) && ArchiveVolumeHeaders.HasZipSplitMarker(first);
            bool appearsToBeAnOrphan = inferMissingFromName && selected.Success && !hasEntry && Number(selected) > 1 &&
                ArchiveFormat.GetExtension(path, includeZipContainers) == null;
            if (lastDisk.GetValueOrDefault() == 0 && !marked && !appearsToBeAnOrphan)
                return null;

            var parts = Collect(parent, stem, ZipSuffix, match => Number(match),
                (file, index) => index > 0 && (!lastDisk.HasValue || index <= lastDisk.Value));
            var members = new HashSet<string>(parts.Values, PathComparer);
            if (hasEntry)
                members.Add(entry);
            if (!members.Contains(path))
                return null;
            string issue = !hasEntry ? Missing(Path.GetFileName(entry)) :
                MissingNumber(parts, lastDisk ?? Math.Max(1, parts.Count), number => stem + ".z" + Digits(number, 2));
            return new ArchiveInput(entry, ".zip", stem, members, issue);
        }

        private static ArchiveInput IdentifyNumbered(string path, Match selected, bool inferMissingFromName, bool includeZipContainers)
        {
            if (selected.Groups["added"].Success && ArchiveFormat.GetExtension(path) != ".7z")
                return null;

            string parent = Path.GetDirectoryName(path);
            string baseName = selected.Groups["stem"].Value;
            string extension = Path.GetExtension(baseName).ToLowerInvariant();
            var parts = Collect(parent, baseName, NumericSuffix, match => Number(match), (file, index) => index > 0 &&
                (index != 1 || !HasAddedFirstVolumeSuffix(Path.GetFileName(file)) || ArchiveFormat.GetExtension(file) == ".7z"));
            string first;
            if (!parts.TryGetValue(1, out first))
            {
                if (!inferMissingFromName || (extension != ".zip" && extension != ".7z") ||
                    ArchiveFormat.GetExtension(path, includeZipContainers) != null)
                    return null;
                string expected = baseName + "." + Digits(1, selected.Groups["number"].Length);
                return new ArchiveInput(Path.Combine(parent, expected), extension, Path.GetFileNameWithoutExtension(baseName),
                    new HashSet<string>(parts.Values, PathComparer), Missing(expected));
            }

            string format = ArchiveFormat.GetExtension(first, includeZipContainers);
            if (format != ".zip" && format != ".7z")
                return null;

            decimal? requiredSize = format == ".7z" ? ArchiveVolumeHeaders.SevenZipArchiveSize(first) : null;
            bool completeZip = format == ".zip" && ArchiveVolumeHeaders.ZipLastDisk(first) == 0;
            decimal availableSize = 0;
            if (requiredSize.HasValue)
            {
                int expected = 1;
                foreach (var part in parts)
                {
                    if (part.Key != expected++)
                        break;
                    availableSize += new FileInfo(part.Value).Length;
                    if (availableSize >= requiredSize.Value)
                    {
                        KeepThrough(parts, part.Key);
                        break;
                    }
                }
            }
            else if (completeZip)
                KeepThrough(parts, 1);

            var members = new HashSet<string>(parts.Values, PathComparer);
            if (!members.Contains(path))
                return null;
            if (extension != format && parts.Count == 1 &&
                (completeZip || requiredSize.HasValue && availableSize >= requiredSize.Value))
                return null;
            var firstName = NumericSuffix.Match(Path.GetFileName(first));
            int width = firstName.Groups["number"].Length;
            string issue = MissingNumber(parts, parts.Count, number => baseName + "." + Digits(number, width));
            if (issue == null && requiredSize.HasValue && availableSize < requiredSize.Value)
                issue = "7z 分卷数据不完整，请检查是否缺卷或卷文件被截断。";
            Group added = firstName.Groups["added"];
            if (issue == null && added.Success && !requiredSize.HasValue)
                issue = "7z 首卷的文件头不完整。";
            string corrected = added.Success ? first.Substring(0, first.Length - added.Length) : null;
            string stem = extension == format ? Path.GetFileNameWithoutExtension(baseName) : baseName;
            return new ArchiveInput(first, format, stem, members, issue, corrected);
        }

        private static void KeepThrough(SortedDictionary<int, string> parts, int last)
        {
            foreach (int extra in parts.Keys.Where(index => index > last).ToArray())
                parts.Remove(extra);
        }

        private static ArchiveInput IdentifyRar(string path, Match part, Match oldPart)
        {
            RarVolumeKind selectedKind = ArchiveVolumeHeaders.ReadRarVolume(path);
            if (selectedKind == RarVolumeKind.Other || selectedKind == RarVolumeKind.Single)
                return null;

            string parent = Path.GetDirectoryName(path);
            string stem = part.Success ? part.Groups["stem"].Value : oldPart.Success ? oldPart.Groups["stem"].Value : Path.GetFileNameWithoutExtension(path);
            if (part.Success)
            {
                var parts = Collect(parent, stem, RarSuffix, match => Number(match), IsRarPart);
                string first;
                bool hasFirst = parts.TryGetValue(1, out first);
                int width = hasFirst ? RarSuffix.Match(Path.GetFileName(first)).Groups["number"].Length : part.Groups["number"].Length;
                string expected = stem + ".part" + Digits(1, width) + ".rar";
                string issue = hasFirst ? MissingNumber(parts, parts.Count, number => stem + ".part" + Digits(number, width) + ".rar") : Missing(expected);
                return new ArchiveInput(first ?? Path.Combine(parent, expected), ".rar", stem, new HashSet<string>(parts.Values, PathComparer), issue);
            }

            string entry = oldPart.Success ? Path.Combine(parent, stem + ".rar") : path;
            var legacy = Collect(parent, stem, OldRarSuffix,
                match => (char.ToLowerInvariant(match.Groups["letter"].Value[0]) - 'r') * 100 + Number(match) + 2, IsRarPart);
            if (selectedKind == RarVolumeKind.Encrypted && !oldPart.Success && legacy.Count == 0)
                return null;

            if (File.Exists(entry) && IsRarPart(entry, 1))
                legacy.Add(1, entry);
            string missing = MissingNumber(legacy, Math.Max(1, legacy.Count), number => number == 1
                ? stem + ".rar"
                : stem + "." + (char)('r' + (number - 2) / 100) + Digits((number - 2) % 100, 2));
            return new ArchiveInput(entry, ".rar", stem, new HashSet<string>(legacy.Values, PathComparer), missing);
        }

        private static bool IsRarPart(string file, int index)
        {
            if (index < 1)
                return false;
            var kind = ArchiveVolumeHeaders.ReadRarVolume(file);
            return kind == RarVolumeKind.Volume || kind == RarVolumeKind.Encrypted;
        }

        private static SortedDictionary<int, string> Collect(string directory, string stem, Regex expression,
            Func<Match, int> getIndex, Func<string, int, bool> include)
        {
            var parts = new SortedDictionary<int, string>();
            foreach (string file in Directory.EnumerateFiles(directory))
            {
                var match = expression.Match(Path.GetFileName(file));
                if (!match.Success || !PathComparer.Equals(stem, match.Groups["stem"].Value))
                    continue;
                int index = getIndex(match);
                if (!include(file, index))
                    continue;
                if (parts.ContainsKey(index))
                    throw new IOException("分卷编号重复。" + Path.GetFileName(parts[index]) + "、" + Path.GetFileName(file));
                parts.Add(index, file);
            }
            return parts;
        }

        private static string MissingNumber(SortedDictionary<int, string> parts, int minimum, Func<int, string> name)
        {
            int expected = 1;
            foreach (int index in parts.Keys)
            {
                if (index != expected)
                    return Missing(name(expected));
                expected++;
            }
            return expected <= minimum ? Missing(name(expected)) : null;
        }

        private static int Number(Match match) { return int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture); }

        private static string Digits(int number, int width) { return number.ToString("D" + width, CultureInfo.InvariantCulture); }

        private static string Missing(string name) { return "缺少分卷 " + name + "。请把同一组的所有卷放在同一文件夹。"; }
    }
}
