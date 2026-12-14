using System;
using System.Collections.ObjectModel;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CommitMineSweeper.Models.Type;
using Newtonsoft.Json;

namespace CommitMineSweeper.Services
{
    internal static class UserSettingsStore
    {
        private const int MaxRecentWorkingCopies = 10;
        private static readonly ObservableCollection<string> _recentWorkingCopyPaths = new ObservableCollection<string>();
        private static bool _isLoaded;

        /// <summary>
        /// 현재 선택된 AI 제공자 설정입니다.
        /// </summary>
        internal static AiProviderType AiProvider { get; set; } = AiProviderType.Codex;


        /// <summary>
        /// 마지막으로 선택한 좌우 비교 모드입니다.
        /// </summary>
        internal static bool IsSideBySideDiff { get; set; }


        /// <summary>
        /// 파일을 열 때 기본으로 사용하는 앱입니다.
        /// </summary>
        internal static FileEditorType FileEditor { get; set; } = FileEditorType.WindowsDefault;


        /// <summary>
        /// 화면에 제공하는 읽기 전용 최근 작업 복사본 목록입니다.
        /// </summary>
        internal static ReadOnlyObservableCollection<string> RecentWorkingCopyPaths { get; } =
            new ReadOnlyObservableCollection<string>(_recentWorkingCopyPaths);


        /// <summary>
        /// AI 제공자 설정을 읽지 못한 경우의 오류 메시지입니다.
        /// </summary>
        internal static string AiProviderLoadError { get; private set; }


        /// <summary>
        /// 최근 작업 복사본 목록을 읽지 못했는지 나타냅니다.
        /// </summary>
        internal static bool HasRecentWorkingCopyLoadError { get; private set; }

        /// <summary>
        /// 저장된 사용자 설정을 메모리에 불러옵니다.
        /// </summary>
        internal static void Load()
        {
            AiProvider = AiProviderType.Codex;
            IsSideBySideDiff = false;
            FileEditor = FileEditorType.WindowsDefault;
            _recentWorkingCopyPaths.Clear();
            AiProviderLoadError = null;
            HasRecentWorkingCopyLoadError = false;

            try
            {
                if (Enum.TryParse(Properties.Settings.Default.AiProvider, out AiProviderType provider) &&
                    Enum.IsDefined(typeof(AiProviderType), provider))
                    AiProvider = provider;
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                AiProviderLoadError = ex.Message;
            }

            try
            {
                var json = Properties.Settings.Default.RecentWorkingCopyPaths;
                var paths = string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<string[]>(json);
                foreach (var path in (paths ?? Array.Empty<string>()).Where(path => !string.IsNullOrWhiteSpace(path))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecentWorkingCopies))
                    _recentWorkingCopyPaths.Add(path);
            }
            catch (Exception ex) when (ex is JsonException || IsSettingsAccessError(ex))
            {
                HasRecentWorkingCopyLoadError = true;
            }

            try
            {
                IsSideBySideDiff = Properties.Settings.Default.IsSideBySideDiff;
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                Trace.TraceWarning("Could not load the diff view mode: {0}", ex.Message);
            }

            try
            {
                if (Enum.TryParse(Properties.Settings.Default.FileEditor, out FileEditorType editor) &&
                    Enum.IsDefined(typeof(FileEditorType), editor))
                    FileEditor = editor;
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                Trace.TraceWarning("Could not load the file editor: {0}", ex.Message);
            }

            _isLoaded = true;
        }

        /// <summary>
        /// 현재 메모리의 사용자 설정을 디스크에 저장합니다.
        /// </summary>
        internal static void Save()
        {
            if (!_isLoaded)
                return;

            try
            {
                var settings = Properties.Settings.Default;
                settings.AiProvider = AiProvider.ToString();
                settings.RecentWorkingCopyPaths = JsonConvert.SerializeObject(RecentWorkingCopyPaths);
                settings.IsSideBySideDiff = IsSideBySideDiff;
                settings.FileEditor = FileEditor.ToString();
                settings.Save();
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                Trace.TraceWarning("Could not save user settings: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 작업 복사본 경로를 비교하고 저장할 수 있는 형식으로 정리합니다.
        /// </summary>
        internal static string ResolveWorkingCopyPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            if (fullPath.Length > Path.GetPathRoot(fullPath).Length)
                fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return FindRecentWorkingCopyPath(fullPath) ?? fullPath;
        }

        /// <summary>
        /// 선택한 폴더를 최근 목록 맨 앞에 두고 최대 개수를 유지합니다.
        /// </summary>
        internal static void RememberWorkingCopy(string path)
        {
            var index = _recentWorkingCopyPaths.IndexOf(FindRecentWorkingCopyPath(path) ?? path);
            if (index == 0)
                return;

            if (index > 0)
                _recentWorkingCopyPaths.Move(index, 0);
            else
                _recentWorkingCopyPaths.Insert(0, path);

            if (_recentWorkingCopyPaths.Count > MaxRecentWorkingCopies)
                _recentWorkingCopyPaths.RemoveAt(MaxRecentWorkingCopies);
        }

        /// <summary>
        /// 사용자 설정을 읽거나 저장할 때 처리할 예외인지 확인합니다.
        /// </summary>
        private static bool IsSettingsAccessError(Exception exception)
        {
            return exception is ConfigurationErrorsException || exception is IOException || exception is UnauthorizedAccessException;
        }

        /// <summary>
        /// 대소문자를 무시하고 최근 목록에서 같은 경로를 찾습니다.
        /// </summary>
        private static string FindRecentWorkingCopyPath(string path)
        {
            return _recentWorkingCopyPaths.FirstOrDefault(recent => string.Equals(recent, path, StringComparison.OrdinalIgnoreCase));
        }
    }
}
