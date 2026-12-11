using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace ZipPeel
{
    internal static class ExtractionProgress
    {
        private const uint WaitTimeout = 258;
        private const uint Infinite = 0xFFFFFFFF;

        internal static bool WaitForExit(IntPtr process, Action<ulong> report, CancellationToken cancellation, int timeout = Timeout.Infinite)
        {
            var timer = timeout == Timeout.Infinite ? null : Stopwatch.StartNew();
            uint interval = report == null && !cancellation.CanBeCanceled ? Infinite : 150;
            while (true)
            {
                long remaining = timer == null ? Infinite : timeout - timer.ElapsedMilliseconds;
                if (cancellation.IsCancellationRequested || remaining <= 0)
                {
                    // Termination is asynchronous and can race with a normal exit. Wait before touching the output.
                    TerminateProcess(process, 1);
                    if (WaitForSingleObject(process, Infinite) != 0)
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    return false;
                }

                uint result = WaitForSingleObject(process, (uint)Math.Min(interval, remaining));
                if (result == 0)
                    return true;
                if (result != WaitTimeout)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                IoCounters counters;
                // Ignore small console writes. The counter measures writes even when the output files are preallocated.
                if (report != null && !cancellation.IsCancellationRequested && GetProcessIoCounters(process, out counters) &&
                    counters.WriteBytes >= 64 * 1024)
                {
                    // Repeated values allow the speed display to settle to zero during stalls.
                    report(counters.WriteBytes);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            internal ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr process, uint milliseconds);

        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
    }
}
