using System;
using System.ComponentModel;
using System.Diagnostics;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public sealed class FileOpenViewModel : ViewModelBase
    {
        private readonly string _path;
        private readonly int? _lineNumber;

        internal FileOpenViewModel(ViewModelBase parentViewModel, string path, int? lineNumber) : base(parentViewModel)
        {
            _path = path;
            _lineNumber = lineNumber;
        }

        /// <summary>
        /// Visual Studio가 등록되어 메뉴에 표시할 수 있는지 나타냅니다.
        /// </summary>
        public bool IsVisualStudioAvailable => FileEditorService.IsAvailable(FileEditorType.VisualStudio);


        /// <summary>
        /// VS Code가 등록되어 메뉴에 표시할 수 있는지 나타냅니다.
        /// </summary>
        public bool IsVisualStudioCodeAvailable => FileEditorService.IsAvailable(FileEditorType.VisualStudioCode);


        private RelayCommand _openFileCommand;

        /// <summary>
        /// 설정한 앱으로 열고, 사용할 수 없으면 Windows 기본 앱을 사용합니다.
        /// </summary>
        public RelayCommand OpenFileCommand => _openFileCommand ??= new RelayCommand(
            () => Open(FileEditorService.PreferredEditor),
            () => FileEditorService.CanOpenFile(_path));


        private RelayCommand _openInVisualStudioCommand;

        /// <summary>
        /// 파일을 Visual Studio에서 엽니다.
        /// </summary>
        public RelayCommand OpenInVisualStudioCommand => _openInVisualStudioCommand ??= CreateEditorCommand(FileEditorType.VisualStudio);


        private RelayCommand _openInVisualStudioCodeCommand;

        /// <summary>
        /// 파일을 VS Code에서 엽니다.
        /// </summary>
        public RelayCommand OpenInVisualStudioCodeCommand => _openInVisualStudioCodeCommand ??= CreateEditorCommand(FileEditorType.VisualStudioCode);


        private RelayCommand _openInWindowsDefaultCommand;

        /// <summary>
        /// 파일을 Windows 기본 앱으로 엽니다.
        /// </summary>
        public RelayCommand OpenInWindowsDefaultCommand => _openInWindowsDefaultCommand ??= CreateEditorCommand(FileEditorType.WindowsDefault);


        private RelayCommand _openContainingFolderCommand;

        /// <summary>
        /// 파일이 있는 폴더를 탐색기에서 엽니다.
        /// </summary>
        public RelayCommand OpenContainingFolderCommand => _openContainingFolderCommand ??= new RelayCommand(
            () => Launch(FileEditorService.CreateExplorerStartInfo(_path)),
            () => FileEditorService.CreateExplorerStartInfo(_path) != null);

        /// <summary>
        /// 지정한 에디터와 파일을 현재 열 수 있는지 확인하는 명령을 만듭니다.
        /// </summary>
        private RelayCommand CreateEditorCommand(FileEditorType editor)
            => new RelayCommand(() => Open(editor), () => FileEditorService.IsAvailable(editor) && FileEditorService.CanOpenFile(_path));

        /// <summary>
        /// 에디터에 파일 경로와 줄 번호를 전달합니다.
        /// </summary>
        private void Open(FileEditorType editor)
            => RunOpenAction(() => FileEditorService.OpenFile(editor, _path, _lineNumber));

        /// <summary>
        /// 탐색기를 실행할 수 있을 때 폴더를 엽니다.
        /// </summary>
        private void Launch(ProcessStartInfo startInfo)
        {
            if (startInfo == null)
                return;

            RunOpenAction(() =>
            {
                using var process = Process.Start(startInfo);
            });
        }

        /// <summary>
        /// 항목을 여는 데 실패하면 소유 화면에 오류를 전달합니다.
        /// </summary>
        private void RunOpenAction(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                this.ShowOk("항목을 열 수 없습니다." + Environment.NewLine + ex.Message);
            }
        }
    }
}
