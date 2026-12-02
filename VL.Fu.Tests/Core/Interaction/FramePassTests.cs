using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Core.Interaction;
using VL.Fu.Tests.Behaviors;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Skia;
using YogaSharp;

namespace VL.Fu.Tests.Core.Interaction
{
    /// <summary>
    /// The frame pass (task 14 §1): once per root render, every behavior of the displayed tree that is an
    /// <see cref="IFrameReceiver"/> and wants a frame gets one <see cref="FrameNotification"/>, alone, in its node's space.
    /// </summary>
    [TestClass]
    public sealed unsafe class FramePassTests
    {
        private sealed class Receiver : IBehavior, IFrameReceiver
        {
            public bool WantsFrame { get; set; } = true;

            public Action<INotification>? OnFrame { get; set; }

            public List<INotification> Frames { get; } = new();

            public List<INotification> Others { get; } = new();

            public bool Notify(INotification notification, CallerInfo caller)
            {
                if (notification is FrameNotification)
                {
                    Frames.Add(notification);
                    OnFrame?.Invoke(notification);
                }
                else
                {
                    Others.Add(notification);
                }

                return false;
            }
        }

        private sealed class Ping(object from) : NotificationBase(from, Keys.None)
        {
            public override INotification WithSender(object sender) => new Ping(sender);

            public override INotification Transform(INotificationSpaceTransformer transformer) => this;
        }

        [TestMethod]
        public void Receiver_GetsOneFramePerRender()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver();
            scene.Attach(scene.Front, receiver);

            Assert.AreEqual(0, receiver.Frames.Count);

            scene.Frame();
            Assert.AreEqual(1, receiver.Frames.Count);

            scene.Frame();
            Assert.AreEqual(2, receiver.Frames.Count);
        }

        [TestMethod]
        public void Frame_IsInTheSpaceOfTheReceiversNode()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver();
            scene.Attach(scene.Child, receiver);

            scene.Frame();

            var sender = (FuNotificationSender)receiver.Frames.Single().Sender;
            Assert.AreSame(scene.Child, sender.Node);
            var corner = Vector2.Transform(new Vector2(30, 30), sender.WindowToNode.Value);
            Assert.AreEqual(0f, corner.X, 1e-5f);
            Assert.AreEqual(0f, corner.Y, 1e-5f);
        }

        [TestMethod]
        public void Receiver_ThatDoesntWantAFrame_GetsNone()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver { WantsFrame = false };
            scene.Attach(scene.Front, receiver);

            scene.Frame();
            Assert.AreEqual(0, receiver.Frames.Count);

            receiver.WantsFrame = true;
            scene.Frame();
            Assert.AreEqual(1, receiver.Frames.Count);
        }

        [TestMethod]
        public void Receiver_UnderAHiddenNode_GetsNone()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver();
            scene.Attach(scene.Child, receiver);
            scene.Front.Native->SetDisplay(YGDisplay.None);

            scene.Frame();

            Assert.AreEqual(0, receiver.Frames.Count);
        }

        [TestMethod]
        public void OnlyTheReceiver_GetsTheFrame()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver();
            var neighbor = new Probe((_, _) => false);
            var parent = new Probe((_, _) => false);
            var child = new Probe((_, _) => false);
            scene.Attach(scene.Front, neighbor, receiver);
            scene.Attach(scene.Root, parent);
            scene.Attach(scene.Child, child);

            scene.Frame();

            Assert.AreEqual(1, receiver.Frames.Count);
            Assert.AreEqual(0, neighbor.Received.Count);
            Assert.AreEqual(0, parent.Received.Count);
            Assert.AreEqual(0, child.Received.Count);
        }

        [TestMethod]
        public void EveryReceiver_GetsItsFrame_ParentsFirst()
        {
            using var scene = new BehaviorScene();
            var order = new List<string>();
            var front = new Receiver { OnFrame = _ => order.Add("front") };
            var child = new Receiver { OnFrame = _ => order.Add("child") };
            var back = new Receiver { OnFrame = _ => order.Add("back") };
            scene.Attach(scene.Child, child);
            scene.Attach(scene.Front, front);
            scene.Attach(scene.Back, back);

            scene.Frame();

            CollectionAssert.AreEqual(new[] { "back", "front", "child" }, order);
        }

        [TestMethod]
        public void WhatAReceiverDispatches_IsDeliveredInTheSameFrame()
        {
            using var scene = new BehaviorScene();
            var receiver = new Receiver();
            receiver.OnFrame = n => n.Dispatch(new Ping(receiver));
            var child = new Probe((_, _) => false);
            scene.Attach(scene.Front, receiver);
            scene.Attach(scene.Child, child);

            scene.Frame();

            Assert.IsInstanceOfType<Ping>(receiver.Others.Single());
            Assert.IsInstanceOfType<Ping>(child.Received.Single());
        }
    }
}
