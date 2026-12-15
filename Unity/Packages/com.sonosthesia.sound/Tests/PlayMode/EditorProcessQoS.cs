// SPDX-License-Identifier: MIT
//
// Windows power throttling of the Editor process (phase 3 plan, M1, §5.1): reads, and for a
// measurement sets, the process's own PROCESS_POWER_THROTTLING_STATE through
// Get/SetProcessInformation (kernel32, documented in the Windows SDK, processthreadsapi.h).
// A process may opt itself out of execution-speed throttling (EcoQoS) and of the Windows 11
// rule that ignores the timer resolution of processes whose windows are hidden; no
// administrator right is needed.

using System;
using System.Runtime.InteropServices;

namespace Sonosthesia.Sound.PlayTests
{
    public static class EditorProcessQoS
    {
        const int ProcessPowerThrottling = 4;
        const uint ExecutionSpeed = 0x1;
        const uint IgnoreTimerResolution = 0x4;

        [StructLayout(LayoutKind.Sequential)]
        struct PowerThrottlingState
        {
            public uint version;
            public uint controlMask;
            public uint stateMask;
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

        /// <summary>The process's throttling state, as "control 0x.. state 0x..", or the error.</summary>
        public static string Describe()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return "not Windows";
            try
            {
                var s = new PowerThrottlingState { version = 1 };
                if (!GetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref s, Marshal.SizeOf<PowerThrottlingState>()))
                    return $"unreadable (error {Marshal.GetLastWin32Error()})";
                return $"control 0x{s.controlMask:X} state 0x{s.stateMask:X}";
            }
            catch (Exception e) { return "unreadable (" + e.GetType().Name + ")"; }
        }

        /// <summary>
        /// Opts the process out of execution-speed throttling and of timer-resolution throttling
        /// (<paramref name="optOut"/>), or hands both back to Windows. True on success.
        /// </summary>
        public static bool SetOptOut(bool optOut)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            var s = new PowerThrottlingState
            {
                version = 1,
                controlMask = optOut ? ExecutionSpeed | IgnoreTimerResolution : 0u,
                stateMask = 0u,
            };
            return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref s, Marshal.SizeOf<PowerThrottlingState>());
        }

        const uint EsContinuous = 0x80000000;
        const uint EsSystemRequired = 0x1;
        const uint EsDisplayRequired = 0x2;

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);

        /// <summary>
        /// Phase 3, M4: asks Windows to keep the display and the system on while the calling thread
        /// lives (<paramref name="on"/>), or withdraws the request. A request of this process only,
        /// as a video player makes; no power setting changes, and it ends with the process. Call it
        /// from the main thread. True when Windows accepted it.
        /// </summary>
        public static bool KeepDisplayOn(bool on)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            uint flags = on ? EsContinuous | EsSystemRequired | EsDisplayRequired : EsContinuous;
            return SetThreadExecutionState(flags) != 0;
        }
    }
}
