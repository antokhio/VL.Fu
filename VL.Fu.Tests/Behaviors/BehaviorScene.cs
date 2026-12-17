using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Core.Interaction;
using VL.Lib.Collections;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Lib.Reactive;
using VL.Skia;
using YogaSharp;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// A 100 × 100 root with Back at (10, 10) and Front at (30, 30), both 40 × 40, and Child at Front's top-left corner, 10 × 10,
    /// so (35, 35) hits Child, (60, 60) hits Front and (15, 15) hits Back. Nothing is transformed, so window pixels,
    /// the root's space and every parent space only differ by the nodes' positions, and offsets equal window distances.
    /// </summary>
    /// <remarks>
    /// Notifications run through the root's dispatcher like in a patch, so claims are requested, resolved, granted and cancelled for real.
    /// </remarks>
    internal sealed unsafe class BehaviorScene : IDisposable
    {
        internal sealed class Node : Interactive<Node>
        {
            public Node()
                : base(null!) { }

            public YGNode* Native => Handle;

            public SKMatrix Local => LocalTransformation;

            /// <summary>
            /// Runs what a root does when it starts rendering, without drawing: the sweep, then the frame pass.
            /// </summary>
            public void StartRendering() => OnRenderingAsRoot(CallerInfo.Default);
        }

        private static readonly Vector2 Area = new(100, 100);

        public BehaviorScene()
        {
            Root.Native->SetWidth(100);
            Root.Native->SetHeight(100);
            Place(Back, 10, 10, 40);
            Place(Front, 30, 30, 40);
            Place(Child, 0, 0, 10);
            Front.SetChildren(Spread.Create(new[] { Child }));
            Root.SetChildren(Spread.Create(new[] { Back, Front }));
            Root.CalculateLayout();
        }

        public Node Root { get; } = new();
        public Node Back { get; } = new();
        public Node Front { get; } = new();
        public Node Child { get; } = new();

        public PointerClaims Claims => Root.Dispatcher.Claims;

        public void Attach(Node node, params IBehavior[] behaviors) => node.SetBehaviors(Spread.Create(behaviors));

        /// <summary>
        /// Gives <paramref name="node"/> a new size and lays the scene out again.
        /// </summary>
        public void Resize(Node node, float width, float height)
        {
            node.Native->SetWidth(width);
            node.Native->SetHeight(height);
            Root.CalculateLayout();
        }

        /// <summary>
        /// Puts a new node as the only child of <paramref name="parent"/>, at (<paramref name="left"/>, <paramref name="top"/>)
        /// in it, and lays the scene out again. The scene disposes it.
        /// </summary>
        public Node AddChild(Node parent, float left, float top, float width, float height)
        {
            var node = new Node();
            _extra.Add(node);
            Place(node, left, top, width, height);
            parent.SetChildren(Spread.Create(new[] { node }));
            Root.CalculateLayout();
            return node;
        }

        /// <summary>
        /// Puts new nodes as the children of <paramref name="parent"/>, one per box in its space, back to front,
        /// and lays the scene out again. The scene disposes them.
        /// </summary>
        public Node[] AddChildren(Node parent, params RectangleF[] boxes)
        {
            var nodes = new Node[boxes.Length];
            for (var i = 0; i < boxes.Length; i++)
            {
                nodes[i] = new Node();
                _extra.Add(nodes[i]);
                Place(nodes[i], boxes[i].X, boxes[i].Y, boxes[i].Width, boxes[i].Height);
            }

            parent.SetChildren(Spread.Create(nodes));
            Root.CalculateLayout();
            return nodes;
        }

        /// <summary>
        /// Puts a new node at <paramref name="box"/>, in the space of <paramref name="parent"/>, in place of its child at
        /// <paramref name="index"/>, keeps the other children, and lays the scene out again. The scene disposes it.
        /// </summary>
        public Node ReplaceChild(Node parent, int index, RectangleF box)
        {
            var node = new Node();
            _extra.Add(node);
            Place(node, box.X, box.Y, box.Width, box.Height);
            var children = parent.Children.ToArray();
            children[index] = node;
            parent.SetChildren(Spread.Create(children));
            Root.CalculateLayout();
            return node;
        }

        /// <summary>
        /// Hides what overflows <paramref name="node"/> and gives it a border on every edge, then lays the scene out again.
        /// </summary>
        public void Clip(Node node, float border)
        {
            node.Native->SetOverflow(YGOverflow.Hidden);
            node.Native->SetBorder(YGEdge.All, border);
            Root.CalculateLayout();
        }

        /// <summary>
        /// Places <paramref name="node"/> at <paramref name="position"/> in its parent, as a patch applies a <c>Movable</c>'s position,
        /// and lays the scene out again.
        /// </summary>
        public void MoveTo(Node node, Vector2 position)
        {
            node.Native->SetPosition(YGEdge.Left, position.X);
            node.Native->SetPosition(YGEdge.Top, position.Y);
            Root.CalculateLayout();
        }

        /// <summary>
        /// Where <paramref name="point"/>, in the space of <paramref name="node"/>, is in the window: through the node's and every
        /// ancestor's position and transformation.
        /// </summary>
        public static Vector2 ToWindow(Node node, Vector2 point)
        {
            var mapped = new SKPoint(point.X, point.Y);
            for (Node? current = node; current is not null; current = current.Parent)
                mapped = current.Local.MapPoint(mapped);

            return new Vector2(mapped.X, mapped.Y);
        }

        public bool Notify(INotification notification) => Root.Notify(notification, CallerInfo.Default);

        /// <summary>
        /// Lays the scene out again and starts rendering the root, as the renderer does once per frame after the patch
        /// applied its values: owed cancels are swept, then every behavior that wants a frame gets one.
        /// </summary>
        public void Frame()
        {
            Root.CalculateLayout();
            Root.StartRendering();
        }

        public bool Down(float x, float y, MouseButtons button = MouseButtons.Left, Keys modifiers = Keys.None) =>
            Notify(new MouseDownNotification(new Vector2(x, y), Area, button, modifiers, null!));

        public bool Up(float x, float y, MouseButtons button = MouseButtons.Left, Keys modifiers = Keys.None) =>
            Notify(new MouseUpNotification(new Vector2(x, y), Area, button, modifiers, null!));

        public bool Move(float x, float y, Keys modifiers = Keys.None) =>
            Notify(new MouseMoveNotification(new Vector2(x, y), Area, modifiers, null!));

        public bool Wheel(float x, float y, float notches, Keys modifiers = Keys.None) =>
            Notify(new MouseWheelNotification(new Vector2(x, y), Area, (int)(notches * PointerInput.WheelUnitsPerNotch), modifiers, null!));

        public bool HorizontalWheel(float x, float y, float notches) =>
            Notify(
                new MouseHorizontalWheelNotification(new Vector2(x, y), Area, (int)(notches * PointerInput.WheelUnitsPerNotch), Keys.None, null!)
            );

        public bool Escape() => Notify(new KeyDownNotification(Keys.Escape, Keys.None, null!));

        public bool TouchDown(int id, float x, float y) => Touch(TouchNotificationKind.TouchDown, id, x, y);

        public bool TouchMove(int id, float x, float y) => Touch(TouchNotificationKind.TouchMove, id, x, y);

        public bool TouchUp(int id, float x, float y) => Touch(TouchNotificationKind.TouchUp, id, x, y);

        public void Dispose()
        {
            foreach (var node in _extra)
                node.Dispose();

            Child.Dispose();
            Front.Dispose();
            Back.Dispose();
            Root.Dispose();
        }

        // A touch pressed while no other one is down is the primary one until it lifts, as Windows reports it.
        private bool Touch(TouchNotificationKind kind, int id, float x, float y)
        {
            if (kind == TouchNotificationKind.TouchDown && _primaryTouch is null)
                _primaryTouch = id;

            var primary = _primaryTouch == id;
            if (kind == TouchNotificationKind.TouchUp && primary)
                _primaryTouch = null;

            return Notify(new TouchNotification(kind, new Vector2(x, y), Area, id, primary, Vector2.Zero, 0, Keys.None, null!));
        }

        private int? _primaryTouch;

        private readonly List<Node> _extra = new();

        private static void Place(Node node, float left, float top, float size) => Place(node, left, top, size, size);

        private static void Place(Node node, float left, float top, float width, float height)
        {
            node.Native->SetPositionType(YGPositionType.Absolute);
            node.Native->SetPosition(YGEdge.Left, left);
            node.Native->SetPosition(YGEdge.Top, top);
            node.Native->SetWidth(width);
            node.Native->SetHeight(height);
        }
    }

    /// <summary>
    /// A real VL channel and every value written into it since it was created, in order.
    /// Equal values written with <see cref="ChannelHelpers.EnsureValue{T}"/> don't show up twice; fired events do.
    /// </summary>
    internal sealed class Recorder<T> : IDisposable
    {
        private readonly IDisposable _subscription;

        public Recorder(T initial)
        {
            Channel = VL.Lib.Reactive.Channel.Create(initial);
            _subscription = Channel.Subscribe(v => Values.Add(v!));
        }

        public IChannel<T> Channel { get; }

        public List<T> Values { get; } = new();

        public T? Value => Channel.Value;

        public void Dispose()
        {
            _subscription.Dispose();
            Channel.Dispose();
        }
    }

    /// <summary>
    /// Real VL channels whose writes all go into one list, in the order they happen, for checking the order across channels.
    /// An entry is the channel's name, followed by the value unless it is a bang.
    /// </summary>
    internal sealed class ChannelLog : IDisposable
    {
        private readonly List<IDisposable> _owned = new();

        public List<string> Entries { get; } = new();

        /// <summary>
        /// A channel that logs every value written into it as "<paramref name="name"/> value".
        /// </summary>
        public IChannel<T> Watch<T>(string name, T initial, Func<T, string>? format = null)
        {
            var channel = VL.Lib.Reactive.Channel.Create(initial);
            _owned.Add(channel);
            _owned.Add(channel.Subscribe(v => Entries.Add($"{name} {(format is null ? v?.ToString() : format(v))}")));
            return channel;
        }

        /// <summary>
        /// A channel that logs "<paramref name="name"/>" every time it fires.
        /// </summary>
        public IChannel<System.Reactive.Unit> Bang(string name)
        {
            var channel = VL.Lib.Reactive.Channel.Create(System.Reactive.Unit.Default);
            _owned.Add(channel);
            _owned.Add(channel.Subscribe(_ => Entries.Add(name)));
            return channel;
        }

        public static string Format(Vector2 v) => $"{v.X:0.##},{v.Y:0.##}";

        public void Dispose()
        {
            for (var i = _owned.Count - 1; i >= 0; i--)
                _owned[i].Dispose();
        }
    }

    /// <summary>
    /// A behavior made of one function, for the parts of a scene that only need to request, process or watch.
    /// </summary>
    internal sealed class Probe(Func<Probe, INotification, bool> notify) : IBehavior
    {
        public List<INotification> Received { get; } = new();

        public bool Notify(INotification notification, CallerInfo caller)
        {
            Received.Add(notification);
            return notify(this, notification);
        }
    }
}
