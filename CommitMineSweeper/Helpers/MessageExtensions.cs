using System.Linq;
using System.Windows;
using CommitMineSweeper.ViewModels;
using CommitMineSweeper.Views;

namespace CommitMineSweeper.Helpers
{
    public static class MessageExtensions
    {
        public static bool ShowOk(this ViewModelBase viewModel, string message)
        {
            return Show(viewModel, message, MessageWindowButtonMode.Ok);
        }

        public static bool ShowConfirm(this ViewModelBase viewModel, string message)
        {
            return Show(viewModel, message, MessageWindowButtonMode.OkCancel);
        }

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
