using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CompilePalX
{
    /// <summary>
    ///     A collection that also reports when a property of one of its items changes, through
    ///     <see cref="ItemPropertyChanged"/>. Item changes are deliberately not reported as collection changes:
    ///     a list bound to the collection would treat that as the item being replaced, drop its selection and
    ///     redraw the row, although the row's own bindings already follow the item.
    /// </summary>
    /// <typeparam name="T"/>
    public sealed class TrulyObservableCollection<T> : ObservableCollection<T>
        where T : INotifyPropertyChanged
    {
        public TrulyObservableCollection()
        {
        }

        public TrulyObservableCollection(IEnumerable<T> pItems) : this()
        {
            foreach (var item in pItems)
            {
                this.Add(item);
            }
        }

        /// <summary>Raised with the changed item as the sender when a property of any item in the collection changes.</summary>
        public event PropertyChangedEventHandler? ItemPropertyChanged;

        protected override void InsertItem(int index, T item)
        {
            base.InsertItem(index, item);
            item.PropertyChanged += OnItemPropertyChanged;
        }

        protected override void RemoveItem(int index)
        {
            this[index].PropertyChanged -= OnItemPropertyChanged;
            base.RemoveItem(index);
        }

        protected override void SetItem(int index, T item)
        {
            this[index].PropertyChanged -= OnItemPropertyChanged;
            base.SetItem(index, item);
            item.PropertyChanged += OnItemPropertyChanged;
        }

        protected override void ClearItems()
        {
            foreach (T item in this)
                item.PropertyChanged -= OnItemPropertyChanged;
            base.ClearItems();
        }

        private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            ItemPropertyChanged?.Invoke(sender, e);
        }
    }
}
