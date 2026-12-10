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

        public UIElement Overlay
        {
            get => (UIElement)GetValue(OverlayProperty);
            set => SetValue(OverlayProperty, value);
        }

        public static readonly DependencyProperty ScrollRequestProperty = DependencyProperty.Register(
            nameof(ScrollRequest), typeof(DiffScrollRequest), typeof(DiffView),
            new PropertyMetadata(null, (view, _) => ((DiffView)view).QueueScroll()));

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

        private object FindDisplayRow(DiffScrollRequest request)
        {
            if (request == null)
                return null;

            if (DiffList.Items.Contains(request.Line))
                return request.Line;

            return DiffList.Items.OfType<DiffComparisonRow>().FirstOrDefault(row =>
                ReferenceEquals(row.Before?.SourceLine, request.Line) ||
                ReferenceEquals(row.After?.SourceLine, request.Line));
        }
    }
}
