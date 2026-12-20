using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace GGFramework.GGClient.Runtime.Tests
{
    public class ClientTaskTests
    {
        [Test]
        public void ReentrantCleanupLeavesNewestChildCurrent()
        {
            using var page = new ClientScope("page");
            var tasks = new ClientTaskSlot();
            var first = tasks.Begin("first", page);
            ClientScope newest = null;
            first.Defer("replace", () => newest = tasks.Begin("third", page));
            var second = tasks.Begin("second", page);
            Assert.IsFalse(first.IsCurrent || second.IsCurrent);
            Assert.AreSame(newest, tasks.Current);
            page.Dispose();
            Assert.IsNull(tasks.Current);
        }

        [Test]
        public void FailedCleanupDoesNotOrphanTheReplacement()
        {
            var tasks = new ClientTaskSlot();
            tasks.Begin("first").Defer("broken", () => throw new FormatException());
            Assert.Throws<AggregateException>(() => tasks.Begin("second"));
            Assert.IsTrue(tasks.Busy);
            tasks.Cancel();
            Assert.IsFalse(tasks.Busy);
        }

        [Test]
        public void LateClipCannotReplaceNewVoiceOrTakeFocus()
        {
            var calls = new List<string>();
            var voice = new ScopedPlayback<string>(calls.Add, () => calls.Add("release"),
                active => calls.Add(active ? "focus" : "restore"));
            var old = voice.Begin("first");
            var current = voice.Begin("second");
            Assert.IsFalse(voice.TryPlay(old, "late"));
            Assert.IsTrue(voice.TryPlay(current, "clip"));
            voice.Update(true);
            voice.Update(false);
            voice.Cancel();
            voice.Cancel();
            CollectionAssert.AreEqual(new[] { "release", "clip", "focus", "restore", "release" }, calls);
        }

        [Test]
        public void CancelStillRestoresFocusAfterReleaseFailure()
        {
            bool focused = false;
            var voice = new ScopedPlayback<string>(_ => {}, () => throw new FormatException(), value => focused = value);
            voice.TryPlay(voice.Begin("voice"), "clip");
            Assert.IsTrue(focused);
            Assert.Throws<AggregateException>(voice.Cancel);
            Assert.IsFalse(focused || voice.Token.IsCurrent);
        }
    }
}
