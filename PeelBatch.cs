using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace ZipPeel
{
    internal static class PeelBatch
    {
        internal static string[] CollectInputs(string[] paths, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (paths.Length < 2)
                return paths;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var inputs = new List<string>();
            foreach (string path in paths)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!seen.Add(path))
                    continue;
                inputs.Add(path);
                if (!File.Exists(path))
                    continue;

                ArchiveInput split = null;
                try { split = ArchiveVolumes.Identify(path, inferMissingFromName: true, includeZipContainers: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                // The normal extraction path handles missing or unreadable files when their turn comes.
                // A missing entry can group unrelated files by name alone.
                if (split != null && split.IsSplit && split.Issue == null)
                    seen.UnionWith(split.Volumes);
            }
            return inputs.ToArray();
        }

        internal static void Run(string[] paths, string initialPassword, PasswordMemory passwords,
            Action<int, PeelUpdate> report, Action<int, ulong, long?> reportProgress,
            Func<int, int, string, string, string> requestPassword, ArchiveTools tools, ExtractionTool selection, CancellationToken cancellation)
        {
            int index = 0;
            for (; index < paths.Length && !cancellation.IsCancellationRequested; index++)
            {
                string path = paths[index];
                try
                {
                    if (!File.Exists(path))
                        throw new IOException("请选择或拖入一个可读取的文件。");
                    Peeler.Run(path, initialPassword, index == 0 ? initialPassword : null,
                        passwords, update => report(index, update),
                        (bytes, total) => reportProgress(index, bytes, total),
                        (layer, archive, hint) => requestPassword(index, layer, archive, hint), tools, selection, cancellation);
                }
                catch (Exception ex)
                {
                    report(index, new PeelUpdate(0, path, PeelStage.Failed, null, ex.Message));
                }
            }
            for (; index < paths.Length; index++)
                report(index, new PeelUpdate(0, paths[index], PeelStage.NotStarted, null));
        }
    }
}
