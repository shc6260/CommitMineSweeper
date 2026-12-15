using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CommitMineSweeper.Models;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper.Views
{
    public partial class DiffView : UserControl
    {
        public static readonly DependencyProperty OverlayProperty = DependencyProperty.Register(
            nameof(Overlay), typeof(UIElement), typeof(DiffView));

        /// <summary>
        /// 비교 화면 위에 표시할 오버레이입니다.
        /// </summary>
        public UIElement Overlay
        {
            get => (UIElement)GetValue(OverlayProperty);

            set => SetValue(OverlayProperty, value);
        }

        public static readonly DependencyProperty ScrollRequestProperty = DependencyProperty.Register(
            nameof(ScrollRequest), typeof(DiffScrollRequest), typeof(DiffView),
            new PropertyMetadata(null, (view, _) => ((DiffView)view).QueueScroll()));

        /// <summary>
        /// 비교 목록에서 처리할 줄 이동 요청입니다.
        /// </summary>
        public DiffScrollRequest ScrollRequest
        {
            get => (DiffScrollRequest)GetValue(ScrollRequestProperty);

            set => SetValue(ScrollRequestProperty, value);
        }

        private bool _scrollQueued;

        public DiffView()
        {
            InitializeComponent();
            DiffList.ItemContainerGenerator.ItemsChanged += (_, __) => QueueScroll();
        }

        /// <summary>
        /// 우클릭한 줄이나 좌우 비교 셀을 파일 열기 메뉴에 연결합니다.
        /// </summary>
        private void DiffLine_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var row = (FrameworkElement)sender;
            var line = (row.DataContext as DiffLineViewModel)?.Line;
            var fileOpen = (DataContext as DiffViewModel)?.CreateFileOpen(line);
            if (fileOpen == null)
            {
                e.Handled = true;
                return;
            }

            row.ContextMenu.DataContext = fileOpen;
        }

        /// <summary>
        /// 화면이 준비된 뒤 해당 줄을 찾아 스크롤합니다.
        /// </summary>
        private void QueueScroll()
        {
            if (_scrollQueued)
                return;

            _scrollQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                _scrollQueued = false;
                var row = FindDisplayRow(ScrollRequest);
                DiffList.SelectedItem = row;
                if (row != null)
                    DiffList.ScrollIntoView(row);
            }));
        }

        /// <summary>
        /// 비교 모드에 맞는 스크롤 대상 행을 찾습니다.
        /// </summary>
        private object FindDisplayRow(DiffScrollRequest request)
        {
            if (request == null)
                return null;

            var line = DiffList.Items.OfType<DiffLineViewModel>().FirstOrDefault(item => ReferenceEquals(item.Line, request.Line));
            if (line != null)
                return line;

            return DiffList.Items.OfType<DiffComparisonRowViewModel>().FirstOrDefault(row =>
                ReferenceEquals(row.Before?.Line, request.Line) ||
                ReferenceEquals(row.After?.Line, request.Line));
        }
    }
}
