using System;
using System.Collections.Generic;

namespace StarLevelSystem.modules {
    // Creates the creatures of raid waves and Nemesis groups one per frame, from one queue, so groups that come due together
    // do not share a frame either. Counted rather than timed: most of a new creature's cost is Unity starting its components
    // later in the frame, which timing its Instantiate does not see.
    internal static class PacedSpawns {
        private static readonly Queue<Action> Pending = new Queue<Action>();
        private static ZNetScene pendingScene;

        // spawn runs on a later frame: it has to check for itself that whatever asked for it still stands.
        internal static void Enqueue(Action spawn) {
            // Left over from a world that has since been closed.
            if (pendingScene != ZNetScene.instance) { Pending.Clear(); }
            pendingScene = ZNetScene.instance;
            Pending.Enqueue(spawn);
            TaskRunner.Run();
        }

        internal static void RunFrame() {
            if (Pending.Count == 0) { return; }
            if (ZNetScene.instance == null || pendingScene != ZNetScene.instance) {
                Pending.Clear();
                return;
            }
            try {
                Pending.Dequeue()();
            } catch (Exception e) {
                Logger.LogError($"A raid or Nemesis creature failed to spawn: {e}");
            }
        }
    }
}
