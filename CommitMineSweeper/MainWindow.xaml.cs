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

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (DataContext is MainViewModel viewModel && viewModel.IsCommitting)
                e.Cancel = true;
            if (!e.Cancel && DataContext is MainViewModel closingViewModel)
                closingViewModel.AiSettings.CancelConnectionTest();
        }
    }
}
