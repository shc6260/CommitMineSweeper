using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 앱이 만든 AI CLI 세션을 기억했다가 지웁니다.
    /// 세션이 생기는 즉시 사용자 설정에 저장하므로, 강제 종료로 지우지 못한 세션은 다음 실행에서 정리합니다.
    /// </summary>
    internal static class AiSessionStore
    {
        private static readonly object Gate = new object();

        /// <summary>
        /// 새로 만든 세션을 지울 목록에 추가하고 바로 저장합니다.
        /// </summary>
        internal static void Remember(AiSessionRecord record)
        {
            if (record == null || !Guid.TryParse(record.SessionId, out _))
                return;

            lock (Gate)
            {
                var pending = UserSettingsStore.PendingAiSessions;
                if (pending.Contains(record))
                    return;

                UserSettingsStore.PendingAiSessions = pending.Concat(new[] { record }).ToArray();
                UserSettingsStore.Save();
            }
        }

        /// <summary>
        /// 지정한 세션을 백그라운드에서 지웁니다. 지우지 못한 세션은 목록에 남겨 다음 실행에 다시 지웁니다.
        /// </summary>
        internal static Task DeleteAsync(IEnumerable<AiSessionRecord> records)
        {
            var targets = records?.Where(record => record != null).Distinct().ToArray() ?? Array.Empty<AiSessionRecord>();
            return targets.Length == 0 ? Task.CompletedTask : Task.Run(() => Delete(targets));
        }

        /// <summary>
        /// 지난 실행에서 지우지 못한 세션을 포함해, 목록에 남은 모든 세션을 지웁니다.
        /// </summary>
        internal static Task DeletePendingAsync() => DeleteAsync(UserSettingsStore.PendingAiSessions);

        /// <summary>
        /// 앱을 종료할 때 남은 세션을 지웁니다. 시간 안에 끝나지 않으면 다음 실행에서 정리합니다.
        /// </summary>
        internal static void DeletePending(TimeSpan timeout)
        {
            try
            {
                DeletePendingAsync().Wait(timeout);
            }
            catch (AggregateException ex)
            {
                Trace.TraceWarning("Could not delete AI sessions: {0}", ex.InnerException?.Message);
            }
        }

        /// <summary>
        /// CLI별 방식으로 세션을 지우고, 지운 세션을 목록에서 뺍니다.
        /// </summary>
        private static void Delete(IEnumerable<AiSessionRecord> records)
        {
            // Codex는 세션마다 CLI를 실행하므로 종료가 늦어지지 않게 동시에 지웁니다.
            var deleted = new ConcurrentBag<AiSessionRecord>();
            Parallel.ForEach(records, new ParallelOptions { MaxDegreeOfParallelism = 4 }, record =>
            {
                try
                {
                    var removed = record.Provider == AiProviderType.Claude
                        ? ClaudeReviewService.DeleteSession(record.SessionId)
                        : CodexReviewService.DeleteSession(record.SessionId);
                    if (removed)
                        deleted.Add(record);
                }
                catch (Exception ex)
                {
                    // 한 세션을 지우지 못해도 나머지는 계속 지웁니다.
                    Trace.TraceWarning("Could not delete AI session {0}: {1}", record.SessionId, ex.Message);
                }
            });

            if (deleted.Count == 0)
                return;

            lock (Gate)
            {
                UserSettingsStore.PendingAiSessions = UserSettingsStore.PendingAiSessions.Except(deleted).ToArray();
                UserSettingsStore.Save();
            }
        }
    }
}
