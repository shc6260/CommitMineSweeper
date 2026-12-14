namespace CommitMineSweeper.ViewModels
{
    public sealed class CommitFileItemViewModel : ViewModelBase
    {
        internal CommitFileItemViewModel(ViewModelBase parentViewModel, string path) : base(parentViewModel)
        {
            Path = path;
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


        private FileOpenViewModel _fileOpen;

        /// <summary>
        /// 이 행의 경로를 대상으로 하는 파일 열기 명령입니다.
        /// </summary>
        public FileOpenViewModel FileOpen => _fileOpen ??= new FileOpenViewModel(this, Path, null);
    }
}
