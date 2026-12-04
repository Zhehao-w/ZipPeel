using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ZipPeel
{
    internal static class ExtractionProgress
    {
        private const uint WaitTimeout = 258;
        private const uint Infinite = 0xFFFFFFFF;

        internal static void WaitForExit(IntPtr process, Action<ulong> report)
        {
            ulong lastWritten = 0;
            uint result;
            while ((result = WaitForSingleObject(process, report == null ? Infinite : 150)) == WaitTimeout)
            {
                IoCounters counters;
                // Ignore small console writes. The counter measures writes even when the output files are preallocated.
                if (GetProcessIoCounters(process, out counters) && counters.WriteBytes >= 64 * 1024 && counters.WriteBytes > lastWritten)
                {
                    lastWritten = counters.WriteBytes;
                    report(lastWritten);
                }
            }
            if (result != 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            internal ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr process, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
    }
}
