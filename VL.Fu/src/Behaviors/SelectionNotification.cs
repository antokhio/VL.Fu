using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Fu.Core.Extensions;
using VL.Fu.Core.Interaction;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Lib.Reactive;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// What a <see cref="SelectionNotification"/> asks the items of its provider to do.
    /// </summary>
    public enum SelectionAction
    {
        /// <summary>
        /// Every item deselects.
        /// </summary>
        Clear,

        /// <summary>
        /// The target selects and every other item deselects.
        /// </summary>
        Replace,

        /// <summary>
        /// The target selects; the others keep their state.
        /// </summary>
        Add,

        /// <summary>
        /// The target flips its state; the others keep theirs.
        /// </summary>
        Toggle,

        /// <summary>
        /// The outermost items inside the marquee area select: an item inside it hides the items inside it that are below it.
        /// Shift adds them, Ctrl flips them, and without either exactly they end up selected.
        /// </summary>
        Marquee,

        /// <summary>
        /// A query: selected items include their bounds, and nothing changes.
        /// </summary>
        CollectBounds,

        /// <summary>
        /// A query: every item offers its selected state, and nothing changes. The provider sends it before every change,
        /// to decide the change and write it.
        /// </summary>
        CollectItems,
    }

    /// <summary>
    /// Sent by a <see cref="SelectionProvider"/> into its subtree to change or ask about the selection (v2 §7.1).
    /// Each item answers only when the provider is its nearest one, see <see cref="Concerns"/>, so the items of a nested provider stay out of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A change (<see cref="SelectionAction.Clear"/> to <see cref="SelectionAction.Marquee"/>) is a request: the provider decides it
    /// and writes the items' channels itself, every deselect before any select. Items don't act on it.
    /// </para>
    /// <para>
    /// A patched item takes part like <see cref="SelectableBehavior"/>: it checks <see cref="Concerns"/> with its node, calls <see cref="Offer"/>
    /// with its selected channel and kind for <see cref="SelectionAction.CollectItems"/>, and calls <see cref="IncludeBounds(RectangleF, bool)"/>
    /// with <see cref="TryGetItemArea"/> for <see cref="SelectionAction.CollectBounds"/> while selected.
    /// </para>
    /// </remarks>
    public sealed class SelectionNotification : NotificationBase
    {
        private readonly SelectionProvider _provider;
        private readonly SelectionAction _action;
        private readonly IInteractive? _target;
        private readonly RectangleF _area;
        private readonly SKMatrix? _windowToProvider;
        private readonly BoundsAccumulator? _bounds;
        private readonly ItemAccumulator? _items;

        /// <param name="provider">The provider that sends it.</param>
        /// <param name="action">What the items do.</param>
        /// <param name="target">The item node for <see cref="SelectionAction.Replace"/>, <see cref="SelectionAction.Add"/> and <see cref="SelectionAction.Toggle"/>.</param>
        /// <param name="area">The marquee area in the provider's space, for <see cref="SelectionAction.Marquee"/>.</param>
        /// <param name="windowToProvider">Maps window pixels into the space the provider collects bounds in: its node's, or its content's for <see cref="SelectionAction.CollectBounds"/>.</param>
        /// <param name="modifierKeys">The modifier keys of the input that caused it.</param>
        internal SelectionNotification(
            SelectionProvider provider,
            SelectionAction action,
            IInteractive? target,
            RectangleF area,
            SKMatrix? windowToProvider,
            Keys modifierKeys
        )
            : this(
                provider,
                action,
                target,
                area,
                windowToProvider,
                action == SelectionAction.CollectBounds ? new BoundsAccumulator() : null,
                action == SelectionAction.CollectItems ? new ItemAccumulator() : null,
                modifierKeys,
                provider
            ) { }

        private SelectionNotification(
            SelectionProvider provider,
            SelectionAction action,
            IInteractive? target,
            RectangleF area,
            SKMatrix? windowToProvider,
            BoundsAccumulator? bounds,
            ItemAccumulator? items,
            Keys modifierKeys,
            object sender
        )
            : base(sender, modifierKeys)
        {
            _provider = provider;
            _action = action;
            _target = target;
            _area = area;
            _windowToProvider = windowToProvider;
            _bounds = bounds;
            _items = items;
        }

        public SelectionProvider Provider => _provider;

        public SelectionAction Action => _action;

        /// <summary>
        /// The item node that <see cref="SelectionAction.Replace"/>, <see cref="SelectionAction.Add"/> and
        /// <see cref="SelectionAction.Toggle"/> are about. Null for the other actions.
        /// </summary>
        public IInteractive? Target => _target;

        /// <summary>
        /// The marquee area in the provider's node space. Empty for every action but <see cref="SelectionAction.Marquee"/>.
        /// </summary>
        public RectangleF Area => _area;

        /// <summary>
        /// The union of the bounds the selected items included. Null when none did.
        /// </summary>
        internal RectangleF? CollectedBounds => _bounds?.Value;

        /// <summary>
        /// Whether a selected item that included its bounds follows a group move, so a drag inside the bounds has something to move.
        /// </summary>
        internal bool CollectedMovable => _bounds?.Movable ?? false;

        /// <summary>
        /// Whether an item included or offered bounds that aren't finite or have a negative size, which were dropped.
        /// </summary>
        internal bool CollectedInvalid => _bounds?.Invalid ?? _items?.Invalid ?? false;

        /// <summary>
        /// The items that offered themselves, in the order they did: front-most first, children before their parents.
        /// Empty for every action but <see cref="SelectionAction.CollectItems"/>.
        /// </summary>
        internal IReadOnlyList<SelectionItem> CollectedItems =>
            _items?.Items ?? (IReadOnlyList<SelectionItem>)Array.Empty<SelectionItem>();

        /// <summary>
        /// Whether <see cref="Provider"/> is the nearest provider above <paramref name="item"/>, so the item should act on this notification.
        /// </summary>
        public bool Concerns(IInteractive item) =>
            SelectionProvider.TryFind(item, out var provider, out _)
            && ReferenceEquals(provider, _provider);

        /// <summary>
        /// The box of the node receiving this notification, from its top-left corner to its layout size, as axis-aligned bounds
        /// in the space the provider asks for (S8): its node's, or its content's while a canvas's new view isn't shown yet.
        /// False while the node or that space is scaled to zero.
        /// </summary>
        public bool TryGetItemBounds(out RectangleF bounds) =>
            TryGetItemBounds(
                Sender is FuNotificationSender sender
                    ? new RectangleF(0, 0, sender.Node.Layout.Width, sender.Node.Layout.Height)
                    : default,
                out bounds
            );

        /// <summary>
        /// Maps <paramref name="localBounds"/>, in the space of the node receiving this notification, into the space the provider
        /// asks for, as <see cref="TryGetItemBounds(out RectangleF)"/> maps the node's box. It goes through the node's whole chain,
        /// so it works on a node of any size, rotated or not, and while a canvas's new view isn't shown yet.
        /// </summary>
        /// <remarks>
        /// False while the node or that space is scaled to zero, and for bounds that aren't finite or have a negative size.
        /// </remarks>
        public bool TryGetItemBounds(RectangleF localBounds, out RectangleF bounds)
        {
            bounds = default;
            if (!IsValid(localBounds) || !TryGetItemToProvider(out var itemToProvider))
                return false;

            var mapped = itemToProvider.MapRect(
                SKRect.Create(localBounds.X, localBounds.Y, localBounds.Width, localBounds.Height)
            );
            bounds = new RectangleF(mapped.Left, mapped.Top, mapped.Width, mapped.Height);
            return true;
        }

        /// <summary>
        /// The bounds a selection measures the node receiving this notification by, in the space
        /// <see cref="TryGetItemBounds(out RectangleF)"/> uses: what the node's <see cref="IInteractive.AreaTest"/> gives
        /// for its <c>Layout</c> and the mapping into that space, or the node's box without one.
        /// <see cref="Offer"/> measures items by it, and an item includes it as its selection bounds.
        /// </summary>
        /// <remarks>
        /// False while the node or that space is scaled to zero, and when the area test gives no bounds: then a marquee never selects
        /// the item and it adds nothing to the selection bounds. Bounds that aren't finite or have a negative size are dropped
        /// too, and the provider warns about them.
        /// </remarks>
        public bool TryGetItemArea(out RectangleF bounds)
        {
            bounds = default;
            if (Sender is not FuNotificationSender { Node: var node })
                return false;

            if (node.AreaTest is not { } areaTest)
                return TryGetItemBounds(out bounds);

            if (!TryGetItemToProvider(out var itemToProvider))
                return false;

            var area = areaTest.GetBounds(node.Layout, itemToProvider.ToMatrix());
            if (!area.HasValue)
                return false;

            if (!IsValid(area.Value))
            {
                _bounds?.MarkInvalid();
                _items?.MarkInvalid();
                return false;
            }

            bounds = area.Value;
            return true;
        }

        private bool TryGetItemToProvider(out SKMatrix itemToProvider)
        {
            itemToProvider = default;
            if (
                Sender is not FuNotificationSender { WindowToNodeMatrix: { } windowToItem }
                || _windowToProvider is not { } windowToProvider
                || !windowToItem.TryInvert(out var itemToWindow)
            )
                return false;

            itemToProvider = itemToWindow.PostConcat(windowToProvider);
            return true;
        }

        /// <summary>
        /// Adds <paramref name="bounds"/>, in the space <see cref="TryGetItemBounds(out RectangleF)"/> uses, to the selection bounds
        /// the provider collects. <paramref name="movable"/> tells whether the item follows a group move: then a drag inside the
        /// bounds moves the selection, otherwise it draws a marquee.
        /// </summary>
        /// <remarks>
        /// Only <see cref="SelectionAction.CollectBounds"/> collects; for the other actions it does nothing. Bounds that aren't
        /// finite or have a negative size are dropped, don't count as movable, and the provider warns about them.
        /// </remarks>
        public void IncludeBounds(RectangleF bounds, bool movable = true) => _bounds?.Include(bounds, movable);

        /// <summary>
        /// Offers the node receiving this notification as an item of the provider, with the channel that holds whether it is selected
        /// and its kind (task 10c), which null matches any of. The provider may write <paramref name="isSelected"/> once it decided
        /// the change. Only <see cref="SelectionAction.CollectItems"/> collects; for the other actions, and for a node the provider
        /// doesn't concern, it does nothing.
        /// </summary>
        /// <remarks>
        /// A second offer of the same node with the same channel doesn't add an item: the item keeps the first offer's place and
        /// takes the later offer's kind. With another channel it is an item of its own (task 17 D3).
        /// A marquee measures the item by <see cref="TryGetItemArea"/>; without bounds it never selects it, while a click still can.
        /// </remarks>
        public void Offer(IChannel<bool>? isSelected, object? kind = null)
        {
            if (
                _items is null
                || Sender is not FuNotificationSender { Node: var node }
                || !Concerns(node)
            )
                return;

            var items = _items.Items;

            // A node offers after its children, all at once, so its earlier items are at the end.
            for (var i = items.Count - 1; i >= 0 && ReferenceEquals(items[i].Node, node); i--)
            {
                if (ReferenceEquals(items[i].IsSelected, isSelected))
                {
                    items[i] = items[i] with { Kind = kind };
                    return;
                }
            }

            RectangleF? bounds = TryGetItemArea(out var b) ? b : null;
            items.Add(new SelectionItem(node, isSelected, isSelected?.Value ?? false, bounds, kind));
        }

        private static bool IsValid(RectangleF bounds) =>
            float.IsFinite(bounds.X)
            && float.IsFinite(bounds.Y)
            && float.IsFinite(bounds.Width)
            && float.IsFinite(bounds.Height)
            && bounds.Width >= 0
            && bounds.Height >= 0;

        /// <summary>
        /// Whether <paramref name="outer"/> fully contains <paramref name="inner"/> (C3). Touching edges count as inside.
        /// </summary>
        internal static bool Contains(RectangleF outer, RectangleF inner) =>
            inner.Left >= outer.Left
            && inner.Top >= outer.Top
            && inner.Right <= outer.Right
            && inner.Bottom <= outer.Bottom;

        public override INotification WithSender(object sender) =>
            new SelectionNotification(
                _provider,
                _action,
                _target,
                _area,
                _windowToProvider,
                _bounds,
                _items,
                ModifierKeys,
                sender
            );

        public override INotification Transform(INotificationSpaceTransformer transformer) => this;

        /// <summary>
        /// Shared by every copy <see cref="WithSender"/> makes, so the provider reads what all items included.
        /// </summary>
        private sealed class BoundsAccumulator
        {
            private RectangleF? _value;
            private bool _movable;
            private bool _invalid;

            public RectangleF? Value => _value;

            public bool Movable => _movable;

            public bool Invalid => _invalid;

            public void MarkInvalid() => _invalid = true;

            public void Include(RectangleF bounds, bool movable)
            {
                if (!IsValid(bounds))
                {
                    _invalid = true;
                    return;
                }

                _movable |= movable;

                if (_value is not { } current)
                {
                    _value = bounds;
                    return;
                }

                var left = MathF.Min(current.Left, bounds.Left);
                var top = MathF.Min(current.Top, bounds.Top);
                var right = MathF.Max(current.Right, bounds.Right);
                var bottom = MathF.Max(current.Bottom, bounds.Bottom);
                _value = new RectangleF(left, top, right - left, bottom - top);
            }
        }

        /// <summary>
        /// Shared by every copy <see cref="WithSender"/> makes, so the provider reads every offer.
        /// </summary>
        private sealed class ItemAccumulator
        {
            private bool _invalid;

            public List<SelectionItem> Items { get; } = new();

            public bool Invalid => _invalid;

            public void MarkInvalid() => _invalid = true;
        }
    }
}
