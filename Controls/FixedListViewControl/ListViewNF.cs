using System.Collections;
using Timer = System.Windows.Forms.Timer;

namespace CustomFormControl
{
    public partial class ListViewNF : ListView
    {
        public class ListViewColumnSorter : IComparer
        {
            private int _columnToSort;

            private SortOrder _orderOfSort;

            private readonly CaseInsensitiveComparer _objectCompare;

            public ListViewColumnSorter()
            {
                // Initialize the column to '0'
                _columnToSort = 0;

                // Initialize the sort order to 'none'
                _orderOfSort = SortOrder.None;

                // Initialize the CaseInsensitiveComparer object
                _objectCompare = new CaseInsensitiveComparer();
            }

            public int Compare(object x, object y)
            {
                // Cast the objects to be compared to ListViewItem objects
                ListViewItem listviewX = (ListViewItem)x;
                ListViewItem listviewY = (ListViewItem)y;

                // Compare the two items
                int compareResult = _objectCompare.Compare(listviewX.SubItems[_columnToSort].Text, listviewY.SubItems[_columnToSort].Text);

                // Calculate correct return value based on object comparison
                if (_orderOfSort == SortOrder.Ascending)
                {
                    // Ascending sort is selected, return normal result of compare operation
                    return compareResult;
                }
                if (_orderOfSort == SortOrder.Descending)
                {
                    // Descending sort is selected, return negative result of compare operation
                    return (-compareResult);
                }
                // Return '0' to indicate they are equal
                return 0;
            }

            public int SortColumn
            {
                set => _columnToSort = value;
                get => _columnToSort;
            }

            public SortOrder Order
            {
                set => _orderOfSort = value;
                get => _orderOfSort;
            }

        }
        private readonly Timer _itemSelectionChangedTimer = new();
        private readonly Timer _selectedIndexChangedTimer = new();

        private ListViewItemSelectionChangedEventArgs? _itemSelectionChangedEventArgs;
        private EventArgs? _selectedIndexChangedEventArgs;
        private ListViewItem? _changedItem, _pendingIndexItem;
        private bool _handleReady;
        private readonly ListViewColumnSorter _sorter;

        public ListViewNF()
        {
            _itemSelectionChangedTimer.Interval = 1;
            _selectedIndexChangedTimer.Interval = 1;

            _itemSelectionChangedTimer.Tick += (_, _) => NotifyItem();
            _selectedIndexChangedTimer.Tick += (_, _) => NotifyIndex();

            //Activate double buffering
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            //Enable the OnNotifyMessage event so we get a chance to filter out 
            // Windows messages before they get to the form's WndProc
            SetStyle(ControlStyles.EnableNotifyMessage, true);

            _sorter = new ListViewColumnSorter();
            ListViewItemSorter = _sorter;
            ColumnClick += ListViewNF_ColumnClick;
        }

        void ListViewNF_ColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (e.Column == _sorter.SortColumn)
            {
                _sorter.Order = _sorter.Order == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            }
            else
            {
                _sorter.SortColumn = e.Column;
                _sorter.Order = SortOrder.Ascending;
            }
            Sort();
        }

        protected override void OnNotifyMessage(Message m)
        {
            //Filter out the WM_ERASEBKGND message
            if (m.Msg != 0x14)
            {
                base.OnNotifyMessage(m);
            }
        }



        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _handleReady = true;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            CancelSelection();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelSelection();
                _itemSelectionChangedTimer.Dispose();
                _selectedIndexChangedTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private bool CanNotify => _handleReady && IsHandleCreated && !Disposing && !IsDisposed;

        private void CancelSelection()
        {
            if (!_handleReady) return;
            _handleReady = false;
            _itemSelectionChangedTimer.Stop();
            _selectedIndexChangedTimer.Stop();
            _itemSelectionChangedEventArgs = null;
            _selectedIndexChangedEventArgs = null;
            _changedItem = _pendingIndexItem = null;
        }

        // 排序后同一行的下标可能变了。原行已移除时，不能把通知交给占用旧下标的新行。
        private int CurrentIndex(ListViewItem? item)
        {
            if (!CanNotify || item?.ListView != this) return -1;
            int index = item.Index;
            return index >= 0 && index < Items.Count && Items[index] == item ? index : -1;
        }

        // 保持原来的节奏：单次选行延迟通知，连续两次只立即通知后一次。
        protected override void OnItemSelectionChanged(ListViewItemSelectionChangedEventArgs e)
        {
            if (!CanNotify) return;
            _changedItem = e.Item;
            _itemSelectionChangedEventArgs = e;
            if (_itemSelectionChangedTimer.Enabled) NotifyItem();
            else _itemSelectionChangedTimer.Start();
        }

        private void NotifyItem()
        {
            _itemSelectionChangedTimer.Stop();
            var change = _itemSelectionChangedEventArgs;
            _itemSelectionChangedEventArgs = null;
            if (change == null) return;
            int index = CurrentIndex(change.Item);
            if (index < 0) return;
            base.OnItemSelectionChanged(index == change.ItemIndex ? change :
                new ListViewItemSelectionChangedEventArgs(change.Item, index, change.IsSelected));
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            if (!CanNotify) return;
            _pendingIndexItem = _changedItem;
            _changedItem = null;
            _selectedIndexChangedEventArgs = e;
            if (_selectedIndexChangedTimer.Enabled) NotifyIndex();
            else _selectedIndexChangedTimer.Start();
        }

        private void NotifyIndex()
        {
            _selectedIndexChangedTimer.Stop();
            var change = _selectedIndexChangedEventArgs;
            var item = _pendingIndexItem;
            _selectedIndexChangedEventArgs = null;
            _pendingIndexItem = null;
            if (change == null || !CanNotify || Items.Count == 0) return;
            if (item != null && CurrentIndex(item) < 0) return;
            base.OnSelectedIndexChanged(change);
        }
    }
}
