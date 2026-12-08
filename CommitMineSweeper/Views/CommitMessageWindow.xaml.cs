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

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is CommitMessageViewModel viewModel && viewModel.CanConfirm)
                DialogResult = true;
        }
    }
}
