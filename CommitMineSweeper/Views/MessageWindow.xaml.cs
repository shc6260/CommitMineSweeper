using System.Windows;

namespace CommitMineSweeper.Views
{
    public enum MessageWindowButtonMode
    {
        Ok,
        OkCancel
    }

    public partial class MessageWindow : Window
    {
        public MessageWindow(string message, MessageWindowButtonMode buttonMode)
        {
            InitializeComponent();

            Message = message ?? string.Empty;
            CancelButtonVisibility = buttonMode == MessageWindowButtonMode.OkCancel
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        public string Message { get; }

        public Visibility CancelButtonVisibility { get; }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
