using System.Windows;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper.Views
{
    public partial class CommitMessageWindow : Window
    {
        public CommitMessageWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 입력한 메시지를 확정하고 팝업을 닫습니다.
        /// </summary>
        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is CommitMessageViewModel viewModel && viewModel.CanConfirm)
                DialogResult = true;
        }
    }
}
