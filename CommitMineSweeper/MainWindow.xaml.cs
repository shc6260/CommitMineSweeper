using System.ComponentModel;
using System.Windows;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper
{
    /// <summary>
    /// MainWindow.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 커밋 중에는 닫기를 막고, 그 외에는 연결 테스트를 취소합니다.
        /// </summary>
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (DataContext is MainViewModel viewModel && viewModel.IsCommitting)
                e.Cancel = true;
            if (!e.Cancel && DataContext is MainViewModel closingViewModel)
            {
                closingViewModel.Settings.CancelConnectionTest();
                closingViewModel.CancelAiRequests();
            }
        }
    }
}
