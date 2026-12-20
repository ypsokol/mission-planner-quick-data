namespace QuickData.Core
{
    /// <summary>Fixed-size first-in first-out buffer: full, it drops the oldest item; it never grows or allocates.</summary>
    internal sealed class Ring<T>
    {
        private readonly T[] _items;
        private int _start;

        public Ring(int capacity) => _items = new T[capacity];

        public int Count { get; private set; }

        /// <summary>Item <paramref name="i"/>, 0 = the oldest.</summary>
        public T this[int i] => _items[(_start + i) % _items.Length];

        public T Oldest => this[0];

        public T Newest => this[Count - 1];

        public void Clear()
        {
            _start = 0;
            Count = 0;
        }

        public void Add(T item)
        {
            if (Count == _items.Length)
            {
                DropOldest();
            }

            _items[(_start + Count) % _items.Length] = item;
            Count++;
        }

        public void DropOldest()
        {
            _start = (_start + 1) % _items.Length;
            Count--;
        }
    }
}
