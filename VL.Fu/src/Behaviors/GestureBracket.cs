using System.Reactive;
using VL.Lib.Reactive;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// The start, end and cancel signals of one gesture, written to the channels a behavior connects (N10a).
    /// Opening writes true and the start bang; closing writes false and the end or cancel bang.
    /// </summary>
    /// <remarks>
    /// It closes on the channels it opened on, so connecting other channels in between never leaves true on the old one.
    /// The caller writes its values before it closes the bracket, so the order is value, false, bang.
    /// </remarks>
    internal sealed class GestureBracket
    {
        private IChannel<bool>? _running = null;
        private IChannel<Unit>? _end = null;
        private IChannel<Unit>? _cancel = null;
        private object? _owner = null;

        /// <summary>
        /// Whether the bracket is open, from <see cref="Open"/> until <see cref="End"/> or <see cref="Cancel"/>.
        /// </summary>
        public bool IsOpen => _owner is not null;

        /// <summary>
        /// What the bracket was opened for, such as a group transaction; null while it is closed.
        /// </summary>
        public object? Owner => _owner;

        /// <summary>
        /// Writes true to <paramref name="running"/>, then fires <paramref name="start"/>, and remembers the channels to close on.
        /// Does nothing while open.
        /// </summary>
        public void Open(
            object owner,
            IChannel<bool>? running,
            IChannel<Unit>? start,
            IChannel<Unit>? end,
            IChannel<Unit>? cancel
        )
        {
            if (IsOpen)
                return;

            _owner = owner;
            _running = running;
            _end = end;
            _cancel = cancel;
            running?.EnsureValue(true);
            start?.EnsureValue(Unit.Default, force: true);
        }

        /// <summary>
        /// Writes false and fires the end bang it opened with. Does nothing while closed.
        /// </summary>
        public void End() => Close(_end);

        /// <summary>
        /// Writes false and fires the cancel bang it opened with. Does nothing while closed.
        /// </summary>
        public void Cancel() => Close(_cancel);

        private void Close(IChannel<Unit>? bang)
        {
            if (!IsOpen)
                return;

            var running = _running;
            _owner = null;
            _running = null;
            _end = null;
            _cancel = null;
            running?.EnsureValue(false);
            bang?.EnsureValue(Unit.Default, force: true);
        }
    }
}
