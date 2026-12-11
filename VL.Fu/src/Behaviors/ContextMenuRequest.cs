using Stride.Core.Mathematics;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// Where a context menu was asked for, as <see cref="ContextMenuProvider"/> reports it.
    /// </summary>
    /// <remarks>
    /// An overlay that lives in the same window, such as VL.Avalonia, takes <see cref="PositionInWindow"/> as it is.
    /// What the menu acts on comes from the patch, for example from its selection.
    /// </remarks>
    /// <param name="PositionInWindow">
    /// The pointer in window pixels, the space notifications carry positions in.
    /// </param>
    /// <param name="Position">
    /// The pointer in the space of the node the provider is attached to.
    /// </param>
    /// <param name="Scaling">
    /// Window pixels per DIP, so <see cref="PositionInWindow"/> divided by it is the position in DIP.
    /// </param>
    public readonly record struct ContextMenuRequest(Vector2 PositionInWindow, Vector2 Position, float Scaling);
}
