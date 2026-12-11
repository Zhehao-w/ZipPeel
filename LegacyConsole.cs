using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace ZipPeel
{
    // Bandizip 6 writes to a console screen buffer, so a redirected stdout pipe receives nothing.
    internal static class LegacyConsole
    {
        private const uint ExtendedStartupInfo = 0x00080000;
        private const uint UseStdHandles = 0x00000100;
        private static readonly IntPtr PseudoConsoleAttribute = new IntPtr(0x00020016);
        private static readonly Regex TerminalSequence = new Regex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\))");

        internal static int Run(string executable, string arguments, string workdir, Func<string, bool> onLine, Action<ulong> reportWritten,
            CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            SafeFileHandle inputRead, inputWrite;
            Check(CreatePipe(out inputRead, out inputWrite, IntPtr.Zero, 0));
            using (inputRead)
            using (inputWrite)
            {
                SafeFileHandle outputRead, outputWrite;
                Check(CreatePipe(out outputRead, out outputWrite, IntPtr.Zero, 0));
                using (outputRead)
                using (outputWrite)
                {
                    IntPtr console;
                    int hr = CreatePseudoConsole(new Coord { X = 240, Y = 30 }, inputRead, outputWrite, 0, out console);
                    Marshal.ThrowExceptionForHR(hr);
                    inputRead.Dispose();
                    outputWrite.Dispose();

                    ProcessInfo process = new ProcessInfo();
                    Task read = null;
                    try
                    {
                        process = Start(executable, arguments, workdir, console);
                        IntPtr processHandle = process.Process;
                        read = Task.Run(() => Read(outputRead, processHandle, onLine));
                        ExtractionProgress.WaitForExit(processHandle, reportWritten, cancellation);
                        cancellation.ThrowIfCancellationRequested();
                        uint exitCode;
                        Check(GetExitCodeProcess(processHandle, out exitCode));
                        return unchecked((int)exitCode);
                    }
                    finally
                    {
                        inputWrite.Dispose();
                        ClosePseudoConsole(console);
                        try
                        {
                            if (read != null)
                                read.GetAwaiter().GetResult();
                        }
                        finally
                        {
                            if (process.Thread != IntPtr.Zero)
                                CloseHandle(process.Thread);
                            if (process.Process != IntPtr.Zero)
                                CloseHandle(process.Process);
                        }
                    }
                }
            }
        }

        private static ProcessInfo Start(string executable, string arguments, string workdir, IntPtr console)
        {
            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            IntPtr attributes = Marshal.AllocHGlobal(size);
            try
            {
                Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
                try
                {
                    Check(UpdateProcThreadAttribute(attributes, 0, PseudoConsoleAttribute, console, new IntPtr(IntPtr.Size), IntPtr.Zero, IntPtr.Zero));
                    var startup = new StartupInfoEx
                    {
                        Attributes = attributes,
                        StartupInfo = new StartupInfo
                        {
                            Size = Marshal.SizeOf(typeof(StartupInfoEx)), Flags = UseStdHandles,
                            StdInput = new IntPtr(-1), StdOutput = new IntPtr(-1), StdError = new IntPtr(-1)
                        }
                    };
                    var command = new StringBuilder(ArchiveExtractor.QuoteArgument(executable) + " " + arguments);
                    ProcessInfo process;
                    Check(CreateProcess(executable, command, IntPtr.Zero, IntPtr.Zero, false, ExtendedStartupInfo,
                        IntPtr.Zero, workdir, ref startup, out process));
                    return process;
                }
                finally
                {
                    DeleteProcThreadAttributeList(attributes);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(attributes);
            }
        }

        private static void Read(SafeFileHandle output, IntPtr process, Func<string, bool> onLine)
        {
            // A password prompt has no newline. End this child so WinForms can own the retry.
            var pending = new StringBuilder();
            var characters = new char[2048];
            using (var stream = new FileStream(output, FileAccess.Read))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                int count;
                while ((count = reader.Read(characters, 0, characters.Length)) > 0)
                {
                    for (int i = 0; i < count; i++)
                    {
                        char c = characters[i];
                        if (c == '\r' || c == '\n')
                        {
                            if (pending.Length > 0)
                                Report(pending, process, onLine);
                            pending.Clear();
                        }
                        else
                        {
                            pending.Append(c);
                            if (pending.Length > 8192)
                                pending.Remove(0, 4096);
                        }
                    }

                    string line = TerminalSequence.Replace(pending.ToString(), "").Trim();
                    if (line.Equals("Enter password:", StringComparison.OrdinalIgnoreCase))
                    {
                        Report(pending, process, onLine);
                        pending.Clear();
                    }
                }
                if (pending.Length > 0)
                    Report(pending, process, onLine);
            }
        }

        private static void Report(StringBuilder pending, IntPtr process, Func<string, bool> onLine)
        {
            if (onLine(TerminalSequence.Replace(pending.ToString(), "")))
                TerminateProcess(process, 1);
        }

        private static void Check(bool success)
        {
            if (!success)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Coord { internal short X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            internal IntPtr Process, Thread;
            internal uint ProcessId, ThreadId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            internal int Size;
            internal IntPtr Reserved, Desktop, Title;
            internal uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
            internal ushort ShowWindow, ReservedSize;
            internal IntPtr ReservedBytes, StdInput, StdOutput, StdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfoEx { internal StartupInfo StartupInfo; internal IntPtr Attributes; }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr attributes, uint size);

        [DllImport("kernel32.dll")]
        private static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);

        [DllImport("kernel32.dll")]
        private static extern void ClosePseudoConsole(IntPtr console);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool InitializeProcThreadAttributeList(IntPtr attributes, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UpdateProcThreadAttribute(IntPtr attributes, uint flags, IntPtr attribute, IntPtr value,
            IntPtr size, IntPtr previous, IntPtr resultSize);

        [DllImport("kernel32.dll")]
        private static extern void DeleteProcThreadAttributeList(IntPtr attributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string application, StringBuilder arguments, IntPtr processAttributes,
            IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfoEx startup,
            out ProcessInfo process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
