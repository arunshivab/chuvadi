using System;
using System.Collections.Generic;

namespace Chuvadi.Markup.Html
{
    /// <summary>
    /// The tree builder's stack of open elements, with a count per local name of the HTML-namespace elements on it
    /// (D-429, T4d). The counts let a scope check answer "no such element on the stack" at once instead of walking the
    /// whole stack, which made thousands of nested block elements cost time proportional to depth on every start tag.
    /// Behaviour is unchanged: every answer is the one the full walk gives.
    /// </summary>
    internal sealed class OpenElementStack
    {
        private readonly List<HtmlElement> _items = new List<HtmlElement>();
        private readonly Dictionary<string, int> _htmlCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        public int Count => _items.Count;

        public HtmlElement this[int index]
        {
            get => _items[index];
            set
            {
                Forget(_items[index]);
                _items[index] = value;
                Note(value);
            }
        }

        public void Add(HtmlElement element)
        {
            _items.Add(element);
            Note(element);
        }

        public void Insert(int index, HtmlElement element)
        {
            _items.Insert(index, element);
            Note(element);
        }

        public bool Remove(HtmlElement element)
        {
            int i = _items.IndexOf(element);
            if (i < 0) return false;
            RemoveAt(i);
            return true;
        }

        public void RemoveAt(int index)
        {
            Forget(_items[index]);
            _items.RemoveAt(index);
        }

        public int LastIndexOf(HtmlElement element) => _items.LastIndexOf(element);

        /// <summary>True if an HTML-namespace element with this local name is on the stack (anywhere).</summary>
        public bool ContainsHtml(string localName) => _htmlCounts.TryGetValue(localName, out int n) && n > 0;

        /// <summary>True if an HTML-namespace element with any of these local names is on the stack (anywhere).</summary>
        public bool ContainsAnyHtml(HashSet<string> localNames)
        {
            if (localNames.Count <= _htmlCounts.Count)
            {
                foreach (var name in localNames)
                    if (ContainsHtml(name)) return true;
                return false;
            }
            foreach (var kv in _htmlCounts)
                if (kv.Value > 0 && localNames.Contains(kv.Key)) return true;
            return false;
        }

        public List<HtmlElement>.Enumerator GetEnumerator() => _items.GetEnumerator();

        private void Note(HtmlElement e)
        {
            if (e.Namespace != HtmlNamespace.Html) return;
            _htmlCounts.TryGetValue(e.LocalName, out int n);
            _htmlCounts[e.LocalName] = n + 1;
        }

        private void Forget(HtmlElement e)
        {
            if (e.Namespace != HtmlNamespace.Html) return;
            int n = _htmlCounts[e.LocalName] - 1;
            if (n == 0) _htmlCounts.Remove(e.LocalName);
            else _htmlCounts[e.LocalName] = n;
        }
    }
}
