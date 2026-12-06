using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ZipPeel
{
    internal sealed class SourceArchiveFile
    {
        internal readonly string Path;
        private readonly FileInformation original;

        private SourceArchiveFile(string path)
        {
            Path = path;
            original = ReadInformation(path);
        }

        internal static SourceArchiveFile[] Capture(IEnumerable<string> paths)
        {
            try { return paths.Select(path => new SourceArchiveFile(path)).ToArray(); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (Win32Exception) { return null; }
        }

        internal void ConfirmUnchanged()
        {
            FileInformation current = ReadInformation(Path);
            if (current.Volume != original.Volume || current.IndexHigh != original.IndexHigh || current.IndexLow != original.IndexLow ||
                current.SizeHigh != original.SizeHigh || current.SizeLow != original.SizeLow ||
                !current.Created.Equals(original.Created) || !current.Written.Equals(original.Written))
                throw new IOException("源文件已被替换或修改。" + Environment.NewLine + Path);
        }

        private static FileInformation ReadInformation(string path)
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("无法确认是普通源文件。" + Environment.NewLine + path);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return FileInformation.Read(file.SafeFileHandle);
        }
    }

    internal static class RecycleBin
    {
        private const uint Silent = 0x0004, NoConfirmation = 0x0010, AllowUndo = 0x0040;
        private const uint NoErrorUi = 0x0400, WarnBeforePermanentDelete = 0x4000;
        private const uint RecycleOnDelete = 0x00080000, EarlyFailure = 0x00100000, AddUndoRecord = 0x20000000;

        internal static void Move(SourceArchiveFile[] sources, IntPtr owner)
        {
            foreach (var source in sources)
                source.ConfirmUnchanged();

            var operation = (IFileOperation)new ShellFileOperation();
            var progress = new RecycleProgress();
            try
            {
                operation.SetOwnerWindow(owner);
                operation.SetOperationFlags(Silent | NoConfirmation | AllowUndo | NoErrorUi | WarnBeforePermanentDelete |
                    RecycleOnDelete | EarlyFailure | AddUndoRecord);
                foreach (var source in sources)
                {
                    var shellItemId = typeof(IShellItem).GUID;
                    IShellItem item;
                    Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(source.Path, IntPtr.Zero, ref shellItemId, out item));
                    try { operation.DeleteItem(item, progress); }
                    finally { Marshal.ReleaseComObject(item); }
                }

                int result = operation.PerformOperations();
                bool aborted;
                operation.GetAnyOperationsAborted(out aborted);
                if (progress.RecycleUnavailable)
                    throw new IOException("此位置无法使用回收站，已停止删除。");
                Marshal.ThrowExceptionForHR(result);
                if (aborted || progress.RecycledCount != sources.Length || sources.Any(source => File.Exists(source.Path)))
                    throw new IOException("Windows 未能将所有源文件移到回收站。");
            }
            finally { Marshal.ReleaseComObject(operation); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId,
            out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem { }

        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
        private class ShellFileOperation { }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            // Declarations must follow the Shell interface's vtable order.
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
            void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
            void MoveItem(IntPtr item, IntPtr folder, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
            void MoveItems(IntPtr items, IntPtr folder);
            void CopyItem(IntPtr item, IntPtr folder, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
            void CopyItems(IntPtr items, IntPtr folder);
            void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name,
                [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
            [PreserveSig] int PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }

        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name);
            [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created);
            [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
            [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
            [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
            [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
            [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
            [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycled);
            [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name);
            [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created);
            [PreserveSig] int UpdateProgress(uint total, uint completed);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        private sealed class RecycleProgress : IFileOperationProgressSink
        {
            private const uint RecycleIfPossible = 0x80;
            private const int Abort = unchecked((int)0x80004004);
            internal bool RecycleUnavailable { get; private set; }
            internal int RecycledCount { get; private set; }

            public int PreDeleteItem(uint flags, IntPtr item)
            {
                RecycleUnavailable = (flags & RecycleIfPossible) == 0;
                return RecycleUnavailable ? Abort : 0;
            }

            public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycled)
            {
                if (result < 0)
                    return result;
                if (recycled == IntPtr.Zero)
                    return Abort;
                RecycledCount++;
                return 0;
            }

            public int StartOperations() { return 0; }
            public int FinishOperations(int result) { return 0; }
            public int PreRenameItem(uint flags, IntPtr item, IntPtr name) { return 0; }
            public int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created) { return 0; }
            public int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) { return 0; }
            public int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created) { return 0; }
            public int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) { return 0; }
            public int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created) { return 0; }
            public int PreNewItem(uint flags, IntPtr folder, IntPtr name) { return 0; }
            public int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created) { return 0; }
            public int UpdateProgress(uint total, uint completed) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }
    }
}
