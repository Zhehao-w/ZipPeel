using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace ZipPeel
{
    internal static class Peeler
    {
        internal static string Run(string input, string password, ref string lastSuccessfulPassword, Action<PeelUpdate> report,
            Action<ulong, long?> reportProgress, Func<int, string, bool, string> requestPassword, ArchiveTools tools, ExtractionTool selection)
        {
            string archive = Path.GetFullPath(input);
            string result = null;
            SourceArchiveFile[] sourceFiles = null;
            int layer = 1;
            report(new PeelUpdate(0, archive, PeelStage.Recognizing, result));
            try
            {
                ArchiveInput inputArchive = ArchiveInput.Identify(archive, includeZipContainers: true) ?? new ArchiveInput(archive, null);

                while (true)
                {
                    archive = inputArchive.Entry;
                    if (inputArchive.Issue != null)
                        throw new IOException(inputArchive.Issue);
                    inputArchive = inputArchive.RestoreFirstVolumeName();
                    archive = inputArchive.Entry;
                    if (!inputArchive.IsSplit && inputArchive.Format != null)
                        archive = Rename(archive, inputArchive.Format);
                    var extractor = tools.For(selection, inputArchive);

                    string previousOutput = result;
                    bool passwordRequired = false;
                    using (var source = File.OpenRead(archive))
                    {
                        if (layer == 1)
                            sourceFiles = SourceArchiveFile.Capture(inputArchive.IsSplit ? (IEnumerable<string>)inputArchive.Volumes : new[] { archive });
                        long? expectedBytes = GetExpectedBytes(inputArchive, archive, source, extractor, password);
                        while (true)
                        {
                            result = CreateOutputDirectory(archive, inputArchive.OutputStem);
                            report(new PeelUpdate(layer, archive, PeelStage.Extracting, result,
                                Path.GetFileName(archive) + " · " + extractor.Name));
                            ExtractionResult extraction;
                            try
                            {
                                if (expectedBytes.GetValueOrDefault() > 0)
                                    reportProgress(0, expectedBytes);
                                extraction = extractor.Extract(archive, result, password, bytes => reportProgress(bytes, expectedBytes));
                            }
                            catch (Exception ex)
                            {
                                RemoveFailedOutput(result, ex.Message);
                                result = previousOutput;
                                throw;
                            }
                            if (extraction.Success)
                            {
                                if (!string.IsNullOrEmpty(password) && password != lastSuccessfulPassword &&
                                    (passwordRequired || UsedPassword(inputArchive, archive, source, extractor)))
                                    lastSuccessfulPassword = password;
                                break;
                            }

                            string reason = extraction.Describe();
                            RemoveFailedOutput(result, reason);
                            result = previousOutput;
                            bool ambiguous = !extraction.WrongPassword;
                            if (ambiguous)
                            {
                                // Bandizip also returns this error for damaged or unsupported archives.
                                if (!extraction.AmbiguousOpenFailure || (!passwordRequired &&
                                    (string.IsNullOrEmpty(password) || !extractor.ConfirmsPasswordRequired(archive))))
                                    throw new IOException(reason);
                            }

                            passwordRequired = true;
                            report(new PeelUpdate(layer, archive, PeelStage.AwaitingPassword, result, ambiguous ? reason : null));
                            string attemptedPassword = password;
                            password = requestPassword(layer, archive, ambiguous);
                            if (password == null)
                            {
                                report(new PeelUpdate(layer, archive, PeelStage.Cancelled, result));
                                return null;
                            }
                            if (!expectedBytes.HasValue && inputArchive.Format == ".7z" &&
                                extractor.Tool == ExtractionTool.SevenZip && password != attemptedPassword)
                                expectedBytes = extractor.GetSevenZipUncompressedSize(archive, password, inputArchive.IsSplit);
                        }
                    }

                    if (previousOutput != null)
                        GeneratedFiles.DeleteIntermediate(inputArchive, archive, previousOutput);
                    report(new PeelUpdate(layer, archive, PeelStage.Extracted, result,
                        previousOutput == null ? extractor.Name : extractor.Name + " · 已永久删除这一层的中间压缩包。"));
                    inputArchive = FindInnerArchive(result);
                    if (inputArchive == null)
                    {
                        report(new PeelUpdate(layer, archive, PeelStage.Finished, result, sourceFiles: sourceFiles));
                        return result;
                    }

                    layer++;
                }
            }
            catch (Exception ex)
            {
                report(new PeelUpdate(layer, archive, PeelStage.Failed, result, ex.Message));
                return null;
            }
        }

        private static long? GetExpectedBytes(ArchiveInput input, string archive, Stream source, ArchiveExtractor extractor, string password)
        {
            if (input.Format == ".zip" && !input.IsSplit)
                return ArchiveFormat.GetZipUncompressedSize(source, extractor.Tool == ExtractionTool.WindowsZip);
            if (input.Format == ".rar")
                return ArchiveVolumeHeaders.GetRarUncompressedSize(input, source);
            if (input.Format == ".7z")
                return extractor.GetSevenZipUncompressedSize(archive, password, input.IsSplit);
            return null;
        }

        private static bool UsedPassword(ArchiveInput input, string archive, Stream source, ArchiveExtractor extractor)
        {
            try
            {
                bool? encrypted = !input.IsSplit && (input.Format == ".zip" || input.Format == null)
                    ? ArchiveVolumeHeaders.ZipRequiresPassword(source) : null;
                return encrypted ?? extractor.ConfirmsPasswordRequired(archive);
            }
            catch (IOException) { return false; }
            catch (Win32Exception) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static void RemoveFailedOutput(string output, string reason)
        {
            try { GeneratedFiles.DeleteFailedOutput(output); }
            catch (Exception ex)
            {
                throw new IOException(reason + Environment.NewLine + "无法清理这次尝试的输出目录。" + ex.Message, ex);
            }
        }

        private static string Rename(string archive, string extension)
        {
            if (string.Equals(extension, Path.GetExtension(archive), StringComparison.OrdinalIgnoreCase))
                return archive;

            string parent = Path.GetDirectoryName(archive);
            string stem = GetStem(archive);
            for (int number = 1; ; number++)
            {
                string candidate = Path.Combine(parent, Numbered(stem, number) + extension);
                try
                {
                    File.Move(archive, candidate);
                    return candidate;
                }
                catch (IOException ex)
                {
                    int error = ex.HResult & 0xFFFF;
                    if (error != 80 && error != 183 && !Directory.Exists(candidate))
                        throw;
                }
                catch (UnauthorizedAccessException)
                {
                    // Windows can return access denied when the destination is a directory.
                    if (!Directory.Exists(candidate))
                        throw;
                }
            }
        }

        private static string CreateOutputDirectory(string archive, string splitStem)
        {
            string parent = Path.GetDirectoryName(archive);
            string stem = splitStem == null ? GetStem(archive) : CleanStem(splitStem);
            for (int number = 1; ; number++)
            {
                string candidate = Path.Combine(parent, Numbered(stem, number));
                if (CreateDirectory(candidate, IntPtr.Zero))
                    return candidate;

                int error = Marshal.GetLastWin32Error();
                if (error != 80 && error != 183)
                    throw new IOException("无法创建结果文件夹 " + candidate + "。" + new Win32Exception(error).Message);
            }
        }

        private static string GetStem(string archive)
        {
            return CleanStem(Path.GetFileNameWithoutExtension(archive));
        }

        private static string CleanStem(string value)
        {
            string stem = value.TrimEnd(' ', '.');
            return stem.Length == 0 ? "压缩包" : stem;
        }

        private static string Numbered(string stem, int number)
        {
            return number == 1 ? stem : stem + " (" + number + ")";
        }

        private static ArchiveInput FindInnerArchive(string result)
        {
            string first = null;
            string firstArchiveCandidate = null;
            ArchiveInput split = null;
            int fileCount = 0;
            int archiveCandidateCount = 0;
            var directories = new Stack<DirectoryInfo>();
            directories.Push(new DirectoryInfo(result));
            while (directories.Count > 0)
            {
                foreach (var item in directories.Pop().EnumerateFileSystemInfos())
                {
                    var attributes = item.Attributes;
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        return null;
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        directories.Push((DirectoryInfo)item);
                        continue;
                    }

                    fileCount++;
                    if (fileCount == 1)
                        first = item.FullName;

                    string extension = item.Extension;
                    if ((string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)) &&
                        !ArchiveVolumes.HasAddedFirstVolumeSuffix(item.Name))
                        continue;

                    archiveCandidateCount++;
                    if (archiveCandidateCount == 1)
                    {
                        firstArchiveCandidate = item.FullName;
                        continue;
                    }
                    if (archiveCandidateCount == 2)
                    {
                        split = ArchiveVolumes.Identify(firstArchiveCandidate, inferMissingFromName: false);
                        if (split == null || !split.Volumes.Contains(firstArchiveCandidate))
                            return null;
                    }
                    if (!split.Volumes.Contains(item.FullName))
                        return null;
                }
            }
            if (fileCount < 2)
                return first == null ? null : ArchiveInput.Identify(first, inferMissingFromName: false);
            return split != null && split.Volumes.Count == archiveCandidateCount ? split : null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateDirectory(string path, IntPtr securityAttributes);
    }

    internal enum PeelStage
    {
        Recognizing, AwaitingPassword, Cancelled, Extracting, Extracted, Finished, Failed
    }

    internal sealed class PeelUpdate
    {
        internal readonly int Layer;
        internal readonly string Archive;
        internal readonly PeelStage Stage;
        internal readonly string ResultPath;
        internal readonly string Detail;
        internal readonly SourceArchiveFile[] SourceFiles;

        internal PeelUpdate(int layer, string archive, PeelStage stage, string resultPath, string detail = null, SourceArchiveFile[] sourceFiles = null)
        {
            Layer = layer;
            Archive = archive;
            Stage = stage;
            ResultPath = resultPath;
            Detail = detail;
            SourceFiles = sourceFiles;
        }
    }
}
