```
private static bool Contains(RectangleF area, SKPoint point) =>
    point.X >= area.X && point.X < area.X + area.Width && point.Y >= area.Y && point.Y < area.Y + area.Height;
```

Generally we want to provide hitest method via IHitTest maybe?

```
        [Fragment(Order = PinOrder.Behavior)]
        public void SetBehaviors(
            [Pin(PinGroupKind = PinGroupKind.Collection, PinGroupDefaultCount = 1)]
                Spread<IBehavior> behaviors
        )
        {
            base.SetBehaviors(behaviors);
        }
```

We expect to provide IReadOnlyList<IBehaviour> without pin group here.

Shell we change the base class order e.g. Interactive : Renderable instead of Rendereble : Interactable? and move notifications handling there?
