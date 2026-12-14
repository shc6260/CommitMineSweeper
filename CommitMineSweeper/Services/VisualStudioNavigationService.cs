using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.CSharp.RuntimeBinder;

namespace CommitMineSweeper.Services
{
    internal static class VisualStudioNavigationService
    {
        private const string ProcessName = "devenv";
        private const string DteMonikerPrefix = "!VisualStudio.DTE.";
        private const string TextViewKind = "{7651A703-06E5-11D1-8EBD-00A0C90F26EA}";

        /// <summary>
        /// 실행 중인 Visual Studio에서 파일을 열고 지정한 줄로 이동합니다.
        /// 현재 세션에 Visual Studio가 없을 때만 false를 반환합니다.
        /// </summary>
        internal static bool TryOpenAtLine(string path, int line)
        {
            var processIds = GetRunningProcessIds();
            if (processIds.Count == 0)
                return false;

            try
            {
                dynamic studio = FindRunningStudio(processIds, path);
                if (studio == null)
                    throw new InvalidOperationException("실행 중인 Visual Studio에 연결하지 못했습니다. 실행 권한이 같은지 확인하세요.");

                dynamic window = studio.ItemOperations.OpenFile(path, TextViewKind);
                window.Activate();
                dynamic selection = window.Document.Selection;
                dynamic end = selection.ActivePoint.CreateEditPoint();
                end.EndOfDocument();
                selection.GotoLine(Math.Min(line, (int)end.Line), false);
                return true;
            }
            catch (Exception ex) when (ex is COMException || ex is RuntimeBinderException)
            {
                throw new InvalidOperationException("실행 중인 Visual Studio에서 줄을 열지 못했습니다. 열린 대화 상자를 닫고 다시 시도하세요.", ex);
            }
        }

        /// <summary>
        /// 현재 Windows 세션에서 실행 중인 Visual Studio의 프로세스 ID를 찾습니다.
        /// </summary>
        private static HashSet<int> GetRunningProcessIds()
        {
            using var current = Process.GetCurrentProcess();
            var sessionId = current.SessionId;
            var ids = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName(ProcessName))
            {
                using (process)
                {
                    if (!process.HasExited && process.SessionId == sessionId)
                        ids.Add(process.Id);
                }
            }
            return ids;
        }

        /// <summary>
        /// 실행 중인 DTE를 찾고, 대상 파일이 속한 솔루션의 인스턴스를 우선합니다.
        /// </summary>
        private static object FindRunningStudio(HashSet<int> processIds, string path)
        {
            IBindCtx bindContext = null;
            IRunningObjectTable table = null;
            IEnumMoniker entries = null;
            try
            {
                Marshal.ThrowExceptionForHR(CreateBindCtx(0, out bindContext));
                bindContext.GetRunningObjectTable(out table);
                table.EnumRunning(out entries);
                var monikers = new IMoniker[1];
                object fallback = null;
                while (entries.Next(1, monikers, IntPtr.Zero) == 0)
                {
                    var moniker = monikers[0];
                    try
                    {
                        moniker.GetDisplayName(bindContext, null, out var name);
                        if (!name.StartsWith(DteMonikerPrefix, StringComparison.OrdinalIgnoreCase) ||
                            !int.TryParse(name.Substring(name.LastIndexOf(':') + 1), out var pid) ||
                            !processIds.Contains(pid) ||
                            table.GetObject(moniker, out var studio) != 0)
                            continue;

                        if (processIds.Count == 1 || IsInSolutionDirectory(studio, path))
                            return studio;

                        fallback ??= studio;
                    }
                    catch (COMException)
                    {
                        // A process may leave the table while it is being enumerated.
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(moniker);
                    }
                }
                return fallback;
            }
            finally
            {
                if (entries != null)
                    Marshal.ReleaseComObject(entries);
                if (table != null)
                    Marshal.ReleaseComObject(table);
                if (bindContext != null)
                    Marshal.ReleaseComObject(bindContext);
            }
        }

        /// <summary>
        /// 비교할 파일이 열린 솔루션의 디렉터리 아래에 있는지 확인합니다.
        /// </summary>
        private static bool IsInSolutionDirectory(dynamic studio, string path)
        {
            try
            {
                var solution = (string)studio.Solution.FullName;
                if (string.IsNullOrEmpty(solution))
                    return false;

                var directory = Path.GetDirectoryName(solution);
                return !string.IsNullOrEmpty(directory) &&
                    path.StartsWith(directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is COMException || ex is RuntimeBinderException)
            {
                return false;
            }
        }

        [DllImport("ole32.dll")]
        private static extern int CreateBindCtx(uint reserved, out IBindCtx bindContext);
    }
}
