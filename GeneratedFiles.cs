using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using FileTime = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace ZipPeel
{
    internal static class GeneratedFiles
    {
        internal static void DeleteIntermediate(ArchiveInput input, string archive, string previousOutput)
        {
            IEnumerable<string> files = input.IsSplit ? (IEnumerable<string>)input.Volumes : new[] { archive };
            foreach (string file in files)
                EnsureGeneratedFile(previousOutput, file);

            foreach (string file in files)
            {
                try { DeleteFile(file); }
                catch (Exception ex)
                {
                    throw new IOException("已解压，但无法永久删除中间包 " + file + "。" + ex.Message, ex);
                }
            }
        }

        private static void EnsureGeneratedFile(string previousOutput, string path)
        {
            string root = Path.GetFullPath(previousOutput).TrimEnd(Path.DirectorySeparatorChar);
            string file = Path.GetFullPath(path);
            if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("无法确认中间包位于本次结果目录内。" + path);

            // Check the enclosing directories as well, so a junction is never followed for deletion.
            for (string parent = Path.GetDirectoryName(file); parent != null; parent = Path.GetDirectoryName(parent))
            {
                if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("中间包所在目录是链接。" + parent);
                if (string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            throw new IOException("无法确认中间包位于本次结果目录内。" + path);
        }

        internal static void DeleteFailedOutput(string output)
        {
            var root = new DirectoryInfo(Path.GetFullPath(output));
            FileAttributes rootAttributes;
            try { rootAttributes = File.GetAttributes(root.FullName); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            if ((rootAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("解压目录已被替换。" + output);

            var pending = new Stack<DirectoryInfo>();
            var visited = new Stack<DirectoryInfo>();
            pending.Push(root);
            while (pending.Count != 0)
            {
                var directory = pending.Pop();
                visited.Push(directory);
                if ((File.GetAttributes(directory.FullName) & FileAttributes.ReparsePoint) != 0)
                    continue;

                foreach (var item in directory.EnumerateFileSystemInfos())
                {
                    var folder = item as DirectoryInfo;
                    if (folder != null)
                        pending.Push(folder);
                    else
                        DeleteFile(item.FullName);
                }
            }

            while (visited.Count != 0)
                visited.Pop().Delete();
        }

        private static void DeleteFile(string path)
        {
            try { File.Delete(path); }
            catch (UnauthorizedAccessException)
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != FileAttributes.ReadOnly)
                    throw;

                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (FileInformation.Read(file.SafeFileHandle).LinkCount != 1)
                        throw;

                    // Clearing read-only changes the file's attributes for every hard link.
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                    try { File.Delete(path); }
                    catch
                    {
                        if (File.Exists(path))
                            File.SetAttributes(path, attributes);
                        throw;
                    }
                }
            }
        }

    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FileInformation
    {
        internal uint Attributes;
        internal FileTime Created, Accessed, Written;
        internal uint Volume, SizeHigh, SizeLow, LinkCount, IndexHigh, IndexLow;

        internal static FileInformation Read(SafeFileHandle file)
        {
            FileInformation information;
            if (!GetFileInformationByHandle(file, out information))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return information;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
    }
}
