using Stride.Core.Mathematics;
using VL.Fu.Core.Interaction;
using VL.Lib.IO;
using VL.Lib.Reactive;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// One item that answered a <see cref="SelectionAction.CollectItems"/> query: its node, its channel, whether it was selected
    /// and its bounds in the provider's space, if it has any.
    /// </summary>
    /// <remarks>
    /// <see cref="Parent"/> is the index of the nearest offered item above it, or -1, set by <see cref="SelectionResolver.Link"/>.
    /// </remarks>
    internal sealed record SelectionItem(object Node, IChannel<bool>? IsSelected, bool Selected, RectangleF? Bounds)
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
    /// The rules of the selection (task 10b): which items a request deselects and selects, given what its provider's items offered.
    /// Only changes are listed, so an item that keeps its state gets no write.
    /// </summary>
    internal static class SelectionResolver
    {
        /// <summary>
        /// Sets each item's <see cref="SelectionItem.Parent"/> to the nearest item above it, by walking up its node.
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
            var deselect = new List<int>();
            var select = new List<int>();
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                bool? next = action switch
                {
                    SelectionAction.Clear => false,
                    SelectionAction.Replace => IsTarget(item, target),
                    SelectionAction.Add when IsTarget(item, target) => true,
                    SelectionAction.Toggle when IsTarget(item, target) => !item.Selected,
                    _ => null,
                };

                if (next is { } value && value != item.Selected)
                    (value ? select : deselect).Add(i);
            }

            if (action == SelectionAction.Marquee)
                ResolveMarquee(modifiers, Outermost(Covered(area, items), items), items, deselect, select);

            return deselect.Count == 0 && select.Count == 0 ? SelectionWrites.None : new SelectionWrites(deselect, select);
        }

        /// <summary>
        /// Replace selects exactly <paramref name="outermost"/>; Shift selects them, Ctrl flips them, and neither touches the others.
        /// </summary>
        private static void ResolveMarquee(
            Keys modifiers,
            bool[] outermost,
            IReadOnlyList<SelectionItem> items,
            List<int> deselect,
            List<int> select
        )
        {
            var toggle = (modifiers & Keys.Control) == Keys.Control;
            var add = (modifiers & Keys.Shift) == Keys.Shift;
            for (var i = 0; i < items.Count; i++)
            {
                var selected = items[i].Selected;
                bool? next =
                    toggle ? (outermost[i] ? !selected : null)
                    : add ? (outermost[i] ? true : null)
                    : outermost[i];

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
        /// The items of <paramref name="set"/> that have no item of <paramref name="set"/> above them.
        /// </summary>
        public static bool[] Outermost(bool[] set, IReadOnlyList<SelectionItem> items)
        {
            var outermost = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                if (!set[i])
                    continue;

                outermost[i] = true;
                for (var parent = items[i].Parent; parent >= 0; parent = items[parent].Parent)
                {
                    if (set[parent])
                    {
                        outermost[i] = false;
                        break;
                    }
                }
            }

            return outermost;
        }

        private static bool IsTarget(SelectionItem item, object? target) => target is not null && ReferenceEquals(item.Node, target);
    }
}
