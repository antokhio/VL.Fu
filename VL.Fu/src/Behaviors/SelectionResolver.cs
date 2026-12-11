using Stride.Core.Mathematics;
using VL.Fu.Core.Interaction;
using VL.Lib.IO;
using VL.Lib.Reactive;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// One item that answered a <see cref="SelectionAction.CollectItems"/> query: its node, its channel, whether it was selected,
    /// its bounds in the provider's space, if it has any, and its kind.
    /// </summary>
    /// <remarks>
    /// <see cref="Parent"/> is the index of the nearest offered item above it, or -1, set by <see cref="SelectionResolver.Link"/>.
    /// </remarks>
    internal sealed record SelectionItem(
        object Node,
        IChannel<bool>? IsSelected,
        bool Selected,
        RectangleF? Bounds,
        object? Kind = null
    )
    {
        public int Parent { get; set; } = -1;
    }

    /// <summary>
    /// The channel writes a change of the selection makes, as indices into the items, in the order of the items.
    /// The provider writes every one of <see cref="Deselect"/> before any of <see cref="Select"/>.
    /// </summary>
    internal readonly record struct SelectionWrites(IReadOnlyList<int> Deselect, IReadOnlyList<int> Select)
    {
        public static SelectionWrites None { get; } = new(Array.Empty<int>(), Array.Empty<int>());
    }

    /// <summary>
    /// The rules of the selection (tasks 10b and 10c): which items a request deselects and selects, given what its provider's
    /// items offered. Only changes are listed, so an item that keeps its state gets no write.
    /// </summary>
    /// <remarks>
    /// A selection holds one kind. Two kinds match when either is null or they are equal. Shift and Ctrl don't select an item
    /// that doesn't match the current kind, see <see cref="CurrentKind"/>; a plain click or marquee replaces it.
    /// </remarks>
    internal static class SelectionResolver
    {
        /// <summary>
        /// Sets each item's <see cref="SelectionItem.Parent"/> to the first item of the nearest node above it that offered, by
        /// walking up its node. Items of one node are peers: they get the same parent and none is the parent of another.
        /// Items whose node isn't an <see cref="IInteractive"/> keep theirs.
        /// </summary>
        public static void Link(IReadOnlyList<SelectionItem> items)
        {
            var indices = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < items.Count; i++)
                indices.TryAdd(items[i].Node, i);

            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Node is not IInteractive node)
                    continue;

                items[i].Parent = -1;
                for (var current = node.Parent; current is not null; current = current.Parent)
                {
                    if (indices.TryGetValue(current, out var parent))
                    {
                        items[i].Parent = parent;
                        break;
                    }
                }
            }
        }

        public static SelectionWrites Resolve(
            SelectionAction action,
            Keys modifiers,
            object? target,
            RectangleF area,
            IReadOnlyList<SelectionItem> items
        )
        {
            var kind = CurrentKind(items);
            var replaceKind = action == SelectionAction.Replace ? TargetKind(target, items) : null;
            var deselect = new List<int>();
            var select = new List<int>();
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var allowed = item.Selected || Matches(item.Kind, kind);
                bool? next = action switch
                {
                    SelectionAction.Clear => false,
                    SelectionAction.Replace => Keeps(item, target, replaceKind),
                    SelectionAction.Add when IsTarget(item, target) && allowed => true,
                    SelectionAction.Toggle when IsTarget(item, target) && allowed => !item.Selected,
                    _ => null,
                };

                if (next is { } value && value != item.Selected)
                    (value ? select : deselect).Add(i);
            }

            if (action == SelectionAction.Marquee)
                ResolveMarquee(modifiers, Marqueed(modifiers, kind, area, items), items, deselect, select);

            return deselect.Count == 0 && select.Count == 0 ? SelectionWrites.None : new SelectionWrites(deselect, select);
        }

        /// <summary>
        /// Replace selects exactly <paramref name="marqueed"/>; Shift selects them, Ctrl flips them, and neither touches the others.
        /// </summary>
        private static void ResolveMarquee(
            Keys modifiers,
            bool[] marqueed,
            IReadOnlyList<SelectionItem> items,
            List<int> deselect,
            List<int> select
        )
        {
            var toggle = Has(modifiers, Keys.Control);
            var add = Has(modifiers, Keys.Shift);
            for (var i = 0; i < items.Count; i++)
            {
                var selected = items[i].Selected;
                bool? next =
                    toggle ? (marqueed[i] ? !selected : null)
                    : add ? (marqueed[i] ? true : null)
                    : marqueed[i];

                if (next is { } value && value != selected)
                    (value ? select : deselect).Add(i);
            }
        }

        /// <summary>
        /// Whether each item's bounds lie fully inside <paramref name="area"/>. Items without bounds aren't covered.
        /// </summary>
        public static bool[] Covered(RectangleF area, IReadOnlyList<SelectionItem> items)
        {
            var covered = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
                covered[i] = items[i].Bounds is { } bounds && SelectionNotification.Contains(area, bounds);

            return covered;
        }

        /// <summary>
        /// The items of <paramref name="set"/> that have no item of <paramref name="set"/> above them. A node above counts as in
        /// the set when any of its items is, whichever one <see cref="SelectionItem.Parent"/> points to.
        /// </summary>
        public static bool[] Outermost(bool[] set, IReadOnlyList<SelectionItem> items)
        {
            var first = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            var node = new int[items.Count];
            var nodeInSet = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                if (!first.TryGetValue(items[i].Node, out node[i]))
                    first.Add(items[i].Node, node[i] = i);

                nodeInSet[node[i]] |= set[i];
            }

            var outermost = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                if (!set[i])
                    continue;

                outermost[i] = true;
                for (var parent = items[i].Parent; parent >= 0; parent = items[parent].Parent)
                {
                    if (nodeInSet[node[parent]])
                    {
                        outermost[i] = false;
                        break;
                    }
                }
            }

            return outermost;
        }

        /// <summary>
        /// The items a marquee over <paramref name="area"/> acts on (task 10c §5). The outermost covered items that match
        /// <paramref name="currentKind"/>, if there are any. Otherwise the outermost covered items that match the kind of the
        /// shallowest of them, see <see cref="ShallowestKind"/>; but with Shift or Ctrl and a current kind, none.
        /// </summary>
        public static bool[] Marqueed(Keys modifiers, object? currentKind, RectangleF area, IReadOnlyList<SelectionItem> items)
        {
            var covered = Covered(area, items);
            if (currentKind is not null)
            {
                var ofKind = OfKind(covered, currentKind, items);
                if (Array.IndexOf(ofKind, true) >= 0)
                    return Outermost(ofKind, items);

                if (Has(modifiers, Keys.Shift) || Has(modifiers, Keys.Control))
                    return new bool[items.Count];
            }

            var outermost = Outermost(covered, items);
            return ShallowestKind(outermost, items) is { } kind ? OfKind(outermost, kind, items) : outermost;
        }

        /// <summary>
        /// The kind of the selection: the kind of the front-most selected item that has one, or null when no selected item has one.
        /// With mixed kinds, which only the patch can select, the front-most decides.
        /// </summary>
        public static object? CurrentKind(IReadOnlyList<SelectionItem> items)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is { Selected: true, Kind: { } kind })
                    return kind;
            }

            return null;
        }

        /// <summary>
        /// The kind of the item of <paramref name="set"/> with the fewest offered items above it, the front-most among equals.
        /// Items without a kind are skipped, so null only when none of the set has a kind.
        /// </summary>
        public static object? ShallowestKind(bool[] set, IReadOnlyList<SelectionItem> items)
        {
            object? kind = null;
            var shallowest = int.MaxValue;
            for (var i = 0; i < items.Count; i++)
            {
                if (!set[i] || items[i].Kind is null)
                    continue;

                var depth = Depth(i, items);
                if (depth < shallowest)
                {
                    shallowest = depth;
                    kind = items[i].Kind;
                }
            }

            return kind;
        }

        /// <summary>
        /// Whether two kinds match: either is null, or they are equal.
        /// </summary>
        public static bool Matches(object? a, object? b) => a is null || b is null || a.Equals(b);

        private static bool[] OfKind(bool[] set, object kind, IReadOnlyList<SelectionItem> items)
        {
            var ofKind = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
                ofKind[i] = set[i] && Matches(items[i].Kind, kind);

            return ofKind;
        }

        private static int Depth(int index, IReadOnlyList<SelectionItem> items)
        {
            var depth = 0;
            for (var parent = items[index].Parent; parent >= 0; parent = items[parent].Parent)
                depth++;

            return depth;
        }

        /// <summary>
        /// The kind a plain click on <paramref name="target"/> selects (task 17 D5): that of the target's first item, in traversal
        /// order, that has one. Null when none has, so every item of the target matches.
        /// </summary>
        private static object? TargetKind(object? target, IReadOnlyList<SelectionItem> items)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (IsTarget(items[i], target) && items[i].Kind is { } kind)
                    return kind;
            }

            return null;
        }

        /// <summary>
        /// The items a Replace about <paramref name="target"/> leaves selected, in the order they offered: the target's items that
        /// match <see cref="TargetKind"/>. <see cref="Resolve"/> selects exactly these and deselects every other item.
        /// </summary>
        public static IReadOnlyList<int> Kept(object? target, IReadOnlyList<SelectionItem> items)
        {
            var kind = TargetKind(target, items);
            List<int>? kept = null;
            for (var i = 0; i < items.Count; i++)
            {
                if (Keeps(items[i], target, kind))
                    (kept ??= new List<int>()).Add(i);
            }

            return kept ?? (IReadOnlyList<int>)Array.Empty<int>();
        }

        private static bool Keeps(SelectionItem item, object? target, object? replaceKind) =>
            IsTarget(item, target) && Matches(item.Kind, replaceKind);

        private static bool IsTarget(SelectionItem item, object? target) => target is not null && ReferenceEquals(item.Node, target);

        private static bool Has(Keys modifiers, Keys key) => (modifiers & key) == key;
    }
}
