using UnityEditor;
using UnityEngine;

namespace BlocksEscape.EditorTools
{
    // Testing helpers for the unlock (Entitlements). The editor and Development Builds have every level unlocked;
    // Lock Paid Levels turns the lock back on so the purchase can be tested. In the editor the store is Unity's fake
    // store, which owns nothing at the start of play mode, so with the lock on, forgetting the cached unlock locks the
    // game again.
    static class UnlockTestMenu
    {
        const int FreePerRegion = 30, PerRegion = 300; // as set on the scene's LevelMap
        const string LockMenu = "Blocks Escape/Testing/Lock Paid Levels";

        [MenuItem(LockMenu)]
        static void ToggleLock()
        {
            Entitlements.SetLocalLock(!Entitlements.LocalLock);
            Debug.Log(Entitlements.LocalLock
                ? "Paid levels are locked until bought, as in a release build."
                : "Paid levels are unlocked in this editor.");
        }

        [MenuItem(LockMenu, true)]
        static bool ToggleLockValidate()
        {
            Menu.SetChecked(LockMenu, Entitlements.LocalLock);
            return true;
        }

        [MenuItem("Blocks Escape/Testing/Forget Unlock")]
        static void ForgetUnlock()
        {
            Entitlements.ResetCache();
            Debug.Log(Entitlements.LocalLock
                ? "Unlock forgotten; the paid levels are locked until it is bought again."
                : "Unlock forgotten, but the editor still unlocks every level; turn on Testing > Lock Paid Levels to lock them.");
        }

        // Pretends there are 3,000 levels, to see the level map at full size. Not while playing: the map is laid out at the start.
        const string FakeMenu = "Blocks Escape/Testing/Fake Levels/";

        [MenuItem(FakeMenu + "3,000 Levels, New Player")] static void FakeNew() => Fake(3000, 0);
        [MenuItem(FakeMenu + "3,000 Levels, Partway")] static void FakePartway() => Fake(3000, 1247);
        [MenuItem(FakeMenu + "3,000 Levels, Nearly Done")] static void FakeNearlyDone() => Fake(3000, 2951);
        [MenuItem(FakeMenu + "Off (Real Levels)")] static void FakeOff() => Fake(0, 0);
        [MenuItem(FakeMenu + "3,000 Levels, New Player", true)] static bool FakeNewValid() => !EditorApplication.isPlaying;
        [MenuItem(FakeMenu + "3,000 Levels, Partway", true)] static bool FakePartwayValid() => !EditorApplication.isPlaying;
        [MenuItem(FakeMenu + "3,000 Levels, Nearly Done", true)] static bool FakeNearlyDoneValid() => !EditorApplication.isPlaying;
        [MenuItem(FakeMenu + "Off (Real Levels)", true)]
        static bool FakeOffValid()
        {
            Menu.SetChecked(FakeMenu + "Off (Real Levels)", FakeLevels.Count == 0);
            return !EditorApplication.isPlaying;
        }

        static void Fake(int count, int solved)
        {
            FakeLevels.Set(count, solved);
            Debug.Log(count == 0 ? "Back to the real levels and progress." : $"Pretending there are {count} levels, {solved} of them solved; the real progress is kept. Press Play.");
        }

        // Marks every free level solved, so Continue and the next level lead to the unlock screen.
        [MenuItem("Blocks Escape/Testing/Solve Free Levels")]
        static void SolveFreeLevels()
        {
            for (int region = 0; region < 10; region++)
                for (int i = 0; i < FreePerRegion; i++) Progress.MarkSolved(region * PerRegion + i);
            Progress.LastPlayed = FreePerRegion - 1;
            Debug.Log($"The first {FreePerRegion} levels of every location marked solved.");
        }
    }
}
