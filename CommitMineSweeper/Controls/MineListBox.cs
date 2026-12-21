using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.Controls
{
    /// <summary>
    /// 앱 공용 목록입니다. 행 우클릭 메뉴의 명령 상태를 갱신하고, 필요하면 연속 범위 선택을 강제합니다.
    /// View를 지정하지 않으면 ListBox처럼, GridView를 지정하면 열이 있는 목록으로 표시됩니다.
    /// </summary>
    public class MineListBox : ListView
    {
        private bool _isSyncingSelection;

        #region Dependency Properties

        /// <summary>
        /// true이면 떨어진 항목을 골라도 사이 항목까지 선택해 항상 연속 범위가 되도록 합니다.
        /// SelectionMode를 Extended로 함께 지정해야 여러 개를 고를 수 있습니다.
        /// </summary>
        public static readonly DependencyProperty IsRangeSelectionProperty = DependencyProperty.Register(
            nameof(IsRangeSelection), typeof(bool), typeof(MineListBox), new PropertyMetadata(false));

        public bool IsRangeSelection
        {
            get => (bool)GetValue(IsRangeSelectionProperty);
            set => SetValue(IsRangeSelectionProperty, value);
        }


        /// <summary>
        /// 연속 범위로 선택된 항목입니다. 목록 순서대로 담기며 양방향으로 바인딩됩니다.
        /// ViewModel에서 값을 넣으면 그 항목들을 선택합니다.
        /// </summary>
        public static readonly DependencyProperty SelectedRangeItemsProperty = DependencyProperty.Register(
            nameof(SelectedRangeItems), typeof(IList), typeof(MineListBox),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedRangeItemsChanged));

        public IList SelectedRangeItems
        {
            get => (IList)GetValue(SelectedRangeItemsProperty);
            set => SetValue(SelectedRangeItemsProperty, value);
        }

        #endregion

        #region Range Selection

        /// <summary>
        /// 사용자가 선택을 바꾸면 연속 범위로 맞추고 바인딩된 범위 값을 갱신합니다.
        /// </summary>
        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
            base.OnSelectionChanged(e);
            if (_isSyncingSelection || !IsRangeSelection)
                return;

            var range = GetContiguousRange();
            if (range.Count != SelectedItems.Count)
                ApplySelection(range);

            _isSyncingSelection = true;
            try
            {
                SetCurrentValue(SelectedRangeItemsProperty, range);
            }
            finally
            {
                _isSyncingSelection = false;
            }
        }

        /// <summary>
        /// 항목이 늦게 채워진 경우 ViewModel이 먼저 넣어 둔 범위를 다시 선택합니다.
        /// </summary>
        protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnItemsChanged(e);
            if (IsRangeSelection && !_isSyncingSelection && SelectedItems.Count == 0 && SelectedRangeItems?.Count > 0)
                ApplySelection(SelectedRangeItems.Cast<object>().ToList());
        }

        /// <summary>
        /// ViewModel이 범위 값을 바꾸면 화면 선택에 반영합니다.
        /// </summary>
        private static void OnSelectedRangeItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var list = (MineListBox)d;
            if (list._isSyncingSelection || !list.IsRangeSelection)
                return;

            list.ApplySelection(((IList)e.NewValue)?.Cast<object>().ToList() ?? new List<object>());
        }

        /// <summary>
        /// 현재 선택된 항목 중 첫 항목과 마지막 항목 사이를 모두 포함한 범위를 목록 순서대로 구합니다.
        /// </summary>
        private List<object> GetContiguousRange()
        {
            var indexes = SelectedItems.Cast<object>().Select(item => Items.IndexOf(item)).Where(index => index >= 0).ToList();
            if (indexes.Count == 0)
                return new List<object>();

            var first = indexes.Min();
            return Enumerable.Range(first, indexes.Max() - first + 1).Select(index => Items[index]).ToList();
        }

        /// <summary>
        /// 목록에 있는 항목만 골라 화면 선택을 바꿉니다. 이 동안 발생하는 선택 변경은 범위 계산에서 제외합니다.
        /// </summary>
        private void ApplySelection(IEnumerable<object> items)
        {
            _isSyncingSelection = true;
            try
            {
                SelectedItems.Clear();
                foreach (var item in items.Where(Items.Contains))
                    SelectedItems.Add(item);
            }
            finally
            {
                _isSyncingSelection = false;
            }
        }

        #endregion

        #region Context Menu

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

        #endregion
    }
}
