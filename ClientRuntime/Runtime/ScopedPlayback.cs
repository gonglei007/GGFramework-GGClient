using System;
using GGFramework.Core;

namespace GGFramework.GGClient.Runtime
{
    /// <summary>Single-channel playback. The adapter owns accepted clips and releases them on cancellation.</summary>
    public sealed class ScopedPlayback<TClip> where TClip : class
    {
        readonly ClientTaskSlot slot = new();
        readonly Action<TClip> play;
        readonly Action release;
        readonly Action<bool> focus;
        bool focused;

        public ScopedPlayback(Action<TClip> play, Action release, Action<bool> focus)
        {
            this.play = play ?? throw new ArgumentNullException(nameof(play));
            this.release = release ?? throw new ArgumentNullException(nameof(release));
            this.focus = focus ?? throw new ArgumentNullException(nameof(focus));
        }

        public GenerationToken Token => slot.Current?.Token ?? default;

        public ClientScope Begin(string name)
        {
            var scope = slot.Begin(name);
            if (!scope.IsCurrent) return scope;
            scope.Defer("Restore focus", RestoreFocus);
            scope.Defer("Release playback", release);
            return scope;
        }

        /// <summary>False leaves ownership with the caller, including late results.</summary>
        public bool TryPlay(ClientScope scope, TClip clip)
        {
            if (scope == null || scope != slot.Current || !scope.IsCurrent || clip == null) return false;
            play(clip);
            if (scope.IsCurrent && !focused)
            {
                focused = true;
                focus(true);
            }
            return true;
        }

        // Keep the loaded clip available after natural completion.
        public void Update(bool playing)
        {
            if (!playing) RestoreFocus();
        }

        void RestoreFocus()
        {
            if (!focused) return;
            focused = false;
            focus(false);
        }

        public void Cancel() => slot.Cancel();
    }
}
