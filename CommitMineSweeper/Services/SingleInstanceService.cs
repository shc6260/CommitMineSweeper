using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace CommitMineSweeper.Services
{
    /// <summary>같은 Windows 사용자와 로그인 세션에서 창 열기 요청을 첫 프로세스에 전달합니다.</summary>
    internal sealed class SingleInstanceService : IDisposable
    {
        private const int TimeoutMilliseconds = 10000;
        private const string Success = "OK";
        private readonly Mutex _mutex;
        private readonly string _pipeName;
        private readonly PipeSecurity _security = new PipeSecurity();
        private NamedPipeServerStream _listener;

        internal SingleInstanceService()
        {
            using var identity = WindowsIdentity.GetCurrent();
            using var process = Process.GetCurrentProcess();
            _pipeName = $"CommitMineSweeper.{identity.User.Value}.{process.SessionId}";
            _security.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            _mutex = new Mutex(true, @"Local\" + _pipeName, out var created);
            IsPrimary = created;
        }

        /// <summary>이 프로세스가 창과 사용자 설정을 관리하는지 나타냅니다.</summary>
        internal bool IsPrimary { get; }

        /// <summary>새 창이 열린 것을 확인한 후 호출 프로세스로 돌아갑니다.</summary>
        internal async Task SendAsync(string request)
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await client.ConnectAsync(TimeoutMilliseconds);
            using var timeout = new CancellationTokenSource(TimeoutMilliseconds);
            using var registration = timeout.Token.Register(client.Dispose);
            using var reader = new StreamReader(client);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            // 여러 줄의 리뷰도 파이프에서는 한 줄로 전달합니다. null은 일반 실행입니다.
            await writer.WriteLineAsync(JsonConvert.SerializeObject(request));
            var response = await reader.ReadLineAsync();
            if (response != Success)
                throw new IOException(response ?? "기존 프로그램이 응답하지 않았습니다.");
        }

        /// <summary>UI 스레드에서 시작해 요청을 받을 때마다 독립적인 창을 엽니다.</summary>
        internal async Task ListenAsync(Action<string> openWindow)
        {
            while (true)
            {
                using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, _security);
                _listener = server;
                try
                {
                    await server.WaitForConnectionAsync();
                    using var timeout = new CancellationTokenSource(TimeoutMilliseconds);
                    using var registration = timeout.Token.Register(server.Dispose);
                    using var reader = new StreamReader(server);
                    using var writer = new StreamWriter(server) { AutoFlush = true };
                    var request = await reader.ReadLineAsync();
                    if (request == null)
                        continue;

                    var response = Success;
                    try
                    {
                        openWindow(JsonConvert.DeserializeObject<string>(request));
                    }
                    catch (Exception ex)
                    {
                        response = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
                    }
                    await writer.WriteLineAsync(response);
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
                {
                    if (_listener == null)
                        return;

                    Trace.TraceWarning("창 열기 요청이 끊어졌습니다: {0}", ex.Message);
                }
            }
        }

        public void Dispose()
        {
            var server = _listener;
            _listener = null;
            server?.Dispose();
            if (IsPrimary)
                _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }
}
