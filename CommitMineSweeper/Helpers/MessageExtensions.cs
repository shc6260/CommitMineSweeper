using System.Linq;
using System.Windows;
using CommitMineSweeper.ViewModels;
using CommitMineSweeper.Views;

namespace CommitMineSweeper.Helpers
{
    public static class MessageExtensions
    {
        /// <summary>
        /// 확인 버튼만 있는 메시지 창을 엽니다.
        /// </summary>
        public static bool ShowOk(this ViewModelBase viewModel, string message)
        {
            return Show(viewModel, message, MessageWindowButtonMode.Ok);
        }

        /// <summary>
        /// 확인과 취소 버튼이 있는 메시지 창을 엽니다.
        /// </summary>
        public static bool ShowConfirm(this ViewModelBase viewModel, string message)
        {
            return Show(viewModel, message, MessageWindowButtonMode.OkCancel);
        }

        /// <summary>
        /// 호출한 ViewModel의 소유 창에 메시지 팝업을 표시합니다.
        /// </summary>
        private static bool Show(ViewModelBase viewModel, string message, MessageWindowButtonMode buttonMode)
        {
            var owner = viewModel.FindOwner();
            var dialog = new MessageWindow(message, buttonMode);

            if (owner != null)
                dialog.Owner = owner;

            return dialog.ShowDialog() == true;
        }
    }
}
