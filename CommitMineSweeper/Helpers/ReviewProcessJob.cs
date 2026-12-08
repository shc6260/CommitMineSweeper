using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace CommitMineSweeper.Helpers
{
    internal sealed class ReviewProcessJob : IDisposable
    {
        private readonly SafeFileHandle _job;
        private readonly CancellationTokenRegistration _registration;

        // Codex can run under cmd.exe and start child processes of its own.
        public ReviewProcessJob(Process process, CancellationToken cancellationToken)
        {
            _job = CreateJobObject(IntPtr.Zero, null);
            if ((_job.IsInvalid || AssignProcessToJobObject(_job, process.Handle) == false) && process.HasExited == false)
            {
                var error = new Win32Exception();
                _job.Dispose();
                process.Kill();
                throw error;
            }

            _registration = cancellationToken.Register(Stop);
        }

        public void Stop()
        {
            if (!_job.IsInvalid)
                TerminateJobObject(_job, 1);
        }

        public void Dispose()
        {
            _registration.Dispose();
            _job.Dispose();
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
    }
}
