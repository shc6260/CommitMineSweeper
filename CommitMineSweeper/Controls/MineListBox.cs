using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.Controls
{
    /// <summary>
    /// Requeries row context menu commands after their parameters are bound.
    /// </summary>
    public class MineListBox : ListBox
    {
        /// <summary>
        /// 우클릭 메뉴를 열 때 대상 행의 명령 실행 가능 여부를 다시 확인합니다.
        /// </summary>
        protected override void OnContextMenuOpening(ContextMenuEventArgs e)
        {
            base.OnContextMenuOpening(e);
            if (e.Handled || !(e.OriginalSource is DependencyObject source))
                return;

            var row = ContainerFromElement(this, source) as ListBoxItem;
            var menu = row?.ContextMenu;
            if (menu == null)
                return;

            Dispatcher.InvokeAsync(() =>
            {
                if (!menu.IsOpen || !ReferenceEquals(menu.PlacementTarget, row))
                    return;

                RefreshMenuCommands(menu);
            }, DispatcherPriority.Loaded);
        }

        /// <summary>
        /// 하위 메뉴를 포함해 목록의 파일 열기 명령을 다시 평가합니다.
        /// </summary>
        private static void RefreshMenuCommands(ItemsControl menu)
        {
            foreach (var item in menu.Items)
            {
                if (!(item is MenuItem entry))
                    continue;

                if (entry.Command is IRelayCommand command)
                    command.NotifyCanExecuteChanged();

                RefreshMenuCommands(entry);
            }
        }
    }
}
