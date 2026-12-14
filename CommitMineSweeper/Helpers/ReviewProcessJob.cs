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

        /// <summary>
        /// 작업에 속한 리뷰 프로세스에 종료를 요청합니다.
        /// </summary>
        public void Stop()
        {
            if (!_job.IsInvalid)
                TerminateJobObject(_job, 1);
        }

        /// <summary>
        /// 취소 콜백과 Windows 작업 핸들을 정리합니다.
        /// </summary>
        public void Dispose()
        {
            _registration.Dispose();
            _job.Dispose();
        }

        /// <summary>
        /// 프로세스를 묶을 Windows 작업 개체를 생성합니다.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);

        /// <summary>
        /// 프로세스를 Windows 작업 개체에 연결합니다.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

        /// <summary>
        /// Windows 작업 개체에 속한 프로세스를 종료합니다.
        /// </summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
    }
}
