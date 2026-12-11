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

        internal static AiProviderType AiProvider { get; set; } = AiProviderType.Codex;
        internal static bool IsSideBySideDiff { get; set; }
        internal static ReadOnlyObservableCollection<string> RecentWorkingCopyPaths { get; } =
            new ReadOnlyObservableCollection<string>(_recentWorkingCopyPaths);
        internal static string AiProviderLoadError { get; private set; }
        internal static bool HasRecentWorkingCopyLoadError { get; private set; }

        internal static void Load()
        {
            AiProvider = AiProviderType.Codex;
            IsSideBySideDiff = false;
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

            _isLoaded = true;
        }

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
                settings.Save();
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                Trace.TraceWarning("Could not save user settings: {0}", ex.Message);
            }
        }

        internal static string ResolveWorkingCopyPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            if (fullPath.Length > Path.GetPathRoot(fullPath).Length)
                fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return FindRecentWorkingCopyPath(fullPath) ?? fullPath;
        }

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

        private static bool IsSettingsAccessError(Exception exception)
        {
            return exception is ConfigurationErrorsException || exception is IOException || exception is UnauthorizedAccessException;
        }

        private static string FindRecentWorkingCopyPath(string path)
        {
            return _recentWorkingCopyPaths.FirstOrDefault(recent => string.Equals(recent, path, StringComparison.OrdinalIgnoreCase));
        }
    }
}
