using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public sealed class CommitFileItemViewModel : ViewModelBase
    {
        private readonly Action<string> _showError;

        internal CommitFileItemViewModel(string path, Action<string> showError)
        {
            Path = path;
            _showError = showError;
        }

        /// <summary>
        /// 이 변경 파일의 경로입니다.
        /// </summary>
        public string Path { get; }


        private bool _isSelectedForCommit;

        /// <summary>
        /// 이 파일이 리뷰와 커밋 대상으로 체크되었는지 나타냅니다.
        /// </summary>
        public bool IsSelectedForCommit
        {
            get => _isSelectedForCommit;

            set => SetProperty(ref _isSelectedForCommit, value);
        }


        private RelayCommand _openFileCommand;

        /// <summary>
        /// 이 파일을 Windows 기본 앱으로 엽니다.
        /// </summary>
        public RelayCommand OpenFileCommand => _openFileCommand ??= new RelayCommand(OpenFile, CanOpenFile);

        /// <summary>
        /// 파일이 존재하고 프로젝트 파일이 아닌지 확인합니다.
        /// </summary>
        private bool CanOpenFile() => File.Exists(Path) && !IsProjectFile;

        /// <summary>
        /// 파일 확장자가 .csproj인지 확인합니다.
        /// </summary>
        private bool IsProjectFile => Path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Windows 파일 연결로 파일을 열고 실패하면 오류를 표시합니다.
        /// </summary>
        private void OpenFile()
        {
            if (IsProjectFile)
                return;

            if (!File.Exists(Path))
            {
                _showError("작업 복사본에서 파일을 찾을 수 없습니다." + Environment.NewLine + Path);
                return;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = Path,
                    UseShellExecute = true,
                    Verb = "open"
                });
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                _showError("기본 앱으로 파일을 열 수 없습니다." + Environment.NewLine + ex.Message);
            }
        }
    }
}
