using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper.Views
{
    public partial class RevisionPickerWindow : Window
    {
        public RevisionPickerWindow()
        {
            InitializeComponent();
        }

        private RevisionPickerViewModel ViewModel => DataContext as RevisionPickerViewModel;

        /// <summary>
        /// 선택한 범위로 리뷰를 시작하고 팝업을 닫습니다.
        /// </summary>
        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            Confirm();
        }

        /// <summary>
        /// 커밋 행을 더블클릭하면 바로 리뷰를 시작합니다. 헤더나 빈 곳을 더블클릭한 경우는 무시합니다.
        /// </summary>
        private void RevisionList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(RevisionList, e.OriginalSource as DependencyObject) is ListViewItem)
                Confirm();
        }

        /// <summary>
        /// 업데이트 중에는 팝업을 닫지 않습니다.
        /// </summary>
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (ViewModel?.UpdateCommand.IsRunning == true)
                e.Cancel = true;
        }

        /// <summary>
        /// 선택한 범위가 있으면 확정하고 팝업을 닫습니다.
        /// </summary>
        private void Confirm()
        {
            if (ViewModel?.CanConfirm == true)
            {
                ViewModel.IsConfirmed = true;
                DialogResult = true;
            }
        }
    }
}
