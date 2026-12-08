using System;
using System.Windows;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper.Views
{
    public partial class AiSettingsWindow : Window
    {
        public AiSettingsWindow()
        {
            InitializeComponent();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            if (DataContext is AiSettingsViewModel viewModel)
                viewModel.CancelConnectionTest();
        }
    }
}
