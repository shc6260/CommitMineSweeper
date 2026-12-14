using System;
using System.Windows;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper.Views
{
    public partial class SettingsWindow : Window
    {
        public SettingsWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 설정 창을 닫으면 진행 중인 연결 테스트를 취소합니다.
        /// </summary>
        private void Window_Closed(object sender, EventArgs e)
        {
            if (DataContext is SettingsViewModel viewModel)
                viewModel.CancelConnectionTest();
        }
    }
}
