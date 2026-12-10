using System;
using System.Collections.ObjectModel;
using System.Configuration;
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

        internal static AiProviderType AiProvider { get; private set; } = AiProviderType.Codex;
        internal static ReadOnlyObservableCollection<string> RecentWorkingCopyPaths { get; } =
            new ReadOnlyObservableCollection<string>(_recentWorkingCopyPaths);
        internal static string AiProviderLoadError { get; private set; }
        internal static bool HasRecentWorkingCopyLoadError { get; private set; }

        internal static void Load()
        {
            AiProvider = AiProviderType.Codex;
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
        }

        internal static void SaveAiProvider(AiProviderType provider)
        {
            var settings = Properties.Settings.Default;
            var previous = settings.AiProvider;
            settings.AiProvider = provider.ToString();
            try
            {
                settings.Save();
                AiProvider = provider;
            }
            catch
            {
                settings.AiProvider = previous;
                throw;
            }
        }

        internal static string ResolveWorkingCopyPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            if (fullPath.Length > Path.GetPathRoot(fullPath).Length)
                fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return FindRecentWorkingCopyPath(fullPath) ?? fullPath;
        }

        internal static bool TryRememberWorkingCopy(string path)
        {
            var index = _recentWorkingCopyPaths.IndexOf(FindRecentWorkingCopyPath(path) ?? path);
            if (index == 0)
                return true;

            if (index > 0)
                _recentWorkingCopyPaths.Move(index, 0);
            else
                _recentWorkingCopyPaths.Insert(0, path);

            if (_recentWorkingCopyPaths.Count > MaxRecentWorkingCopies)
                _recentWorkingCopyPaths.RemoveAt(MaxRecentWorkingCopies);

            try
            {
                Properties.Settings.Default.RecentWorkingCopyPaths = JsonConvert.SerializeObject(RecentWorkingCopyPaths);
                Properties.Settings.Default.Save();
                return true;
            }
            catch (Exception ex) when (IsSettingsAccessError(ex))
            {
                return false;
            }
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
