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

        /// <summary>
        /// 팝업 본문에 표시할 메시지입니다.
        /// </summary>
        public string Message { get; }


        /// <summary>
        /// 버튼 모드에 따라 취소 버튼을 표시할지 결정합니다.
        /// </summary>
        public Visibility CancelButtonVisibility { get; }

        /// <summary>
        /// 확인 결과를 반환하고 팝업을 닫습니다.
        /// </summary>
        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        /// <summary>
        /// 취소 결과를 반환하고 팝업을 닫습니다.
        /// </summary>
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
