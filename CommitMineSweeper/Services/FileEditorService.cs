using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using CommitMineSweeper.Models.Type;
using Microsoft.Win32;

namespace CommitMineSweeper.Services
{
    internal static class FileEditorService
    {
        private const string ProjectFileExtension = ".csproj";
        private const string VisualStudioAppPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths\devenv.exe";
        private const string CodeProtocolCommand = @"Software\Classes\vscode\shell\open\command";

        private static readonly Lazy<string> VisualStudioPath = new Lazy<string>(FindVisualStudio);
        private static readonly Lazy<bool> VisualStudioCodeRegistered = new Lazy<bool>(() => FindRegistration(CodeProtocolCommand) != null);

        /// <summary>
        /// 저장된 앱을 사용할 수 없으면 Windows 기본 앱으로 대체합니다.
        /// </summary>
        internal static FileEditorType PreferredEditor
            => IsAvailable(UserSettingsStore.FileEditor) ? UserSettingsStore.FileEditor : FileEditorType.WindowsDefault;

        /// <summary>
        /// 현재 PC에서 선택한 파일 열기 앱을 사용할 수 있는지 확인합니다.
        /// </summary>
        internal static bool IsAvailable(FileEditorType editor) => editor switch
        {
            FileEditorType.WindowsDefault => true,
            FileEditorType.VisualStudio => VisualStudioPath.Value != null,
            FileEditorType.VisualStudioCode => VisualStudioCodeRegistered.Value,
            _ => false
        };

        /// <summary>
        /// 존재하는 파일만 열고 프로젝트 파일은 실행하지 않습니다.
        /// </summary>
        internal static bool CanOpenFile(string path) =>
            File.Exists(path) && !string.Equals(Path.GetExtension(path), ProjectFileExtension, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 줄 이동은 먼저 실행 중인 Visual Studio에 요청하고, 나머지는 실행 인자로 엽니다.
        /// </summary>
        internal static void OpenFile(FileEditorType editor, string path, int? line)
        {
            if (!CanOpenFile(path) || !IsAvailable(editor))
                return;

            if (editor == FileEditorType.VisualStudio && line.GetValueOrDefault() > 0 &&
                VisualStudioNavigationService.TryOpenAtLine(path, line.Value))
                return;

            var startInfo = CreateStartInfo(editor, path, line);
            if (startInfo != null)
            {
                using var process = Process.Start(startInfo);
            }
        }

        /// <summary>
        /// 작업 복사본에서 파일이 있거나 있었던 폴더를 여는 인자를 만듭니다.
        /// </summary>
        internal static ProcessStartInfo CreateExplorerStartInfo(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            var folder = Path.GetDirectoryName(path);
            if (!Directory.Exists(folder))
                return null;

            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            return new ProcessStartInfo(explorer, "\"" + folder + "\"") { UseShellExecute = false };
        }

        /// <summary>
        /// 선택한 앱에서 파일을 열고 지원되는 경우 줄 번호를 전달합니다.
        /// </summary>
        internal static ProcessStartInfo CreateStartInfo(FileEditorType editor, string path, int? line)
        {
            if (!CanOpenFile(path) || !IsAvailable(editor))
                return null;

            if (editor == FileEditorType.WindowsDefault)
                return new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" };

            var number = line.GetValueOrDefault() > 0 ? line.Value.ToString(CultureInfo.InvariantCulture) : null;
            if (editor == FileEditorType.VisualStudioCode)
            {
                var source = new Uri(Path.GetFullPath(path));
                var location = (source.IsUnc ? "/" + source.Host + "/" : string.Empty) + source.AbsolutePath.TrimStart('/');
                var uri = "vscode://file/" + location + (number == null ? string.Empty : ":" + number + ":1");
                return new ProcessStartInfo(uri) { UseShellExecute = true };
            }

            var file = "\"" + path + "\"";
            var arguments = number != null ? file + " /Command \"Edit.GoTo " + number + "\"" : "/Edit " + file;
            return new ProcessStartInfo(VisualStudioPath.Value, arguments) { UseShellExecute = false };
        }

        /// <summary>
        /// Windows에 등록된 devenv.exe 경로를 찾습니다.
        /// </summary>
        private static string FindVisualStudio() =>
            FindRegistration(VisualStudioAppPath, value =>
                File.Exists(value) && string.Equals(Path.GetFileName(value), "devenv.exe", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// 사용자와 시스템의 32비트 및 64비트 레지스트리 보기를 검사합니다.
        /// </summary>
        private static string FindRegistration(string subKey, Func<string, bool> isValid = null)
        {
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using var root = RegistryKey.OpenBaseKey(hive, view);
                        using var key = root.OpenSubKey(subKey, writable: false);
                        var value = (key?.GetValue(null) as string)?.Trim().Trim('"');
                        if (!string.IsNullOrWhiteSpace(value) && (isValid == null || isValid(value)))
                            return value;
                    }
                    catch (Exception error) when (error is SecurityException || error is UnauthorizedAccessException || error is IOException)
                    {
                        // Another registry view or hive may still provide the registration.
                    }
                }
            }
            return null;
        }
    }
}
