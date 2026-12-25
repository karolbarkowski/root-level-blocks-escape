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
        const int FreeLevels = 10; // Levels Per Section of the scene's LevelPicker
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
                ? "Unlock forgotten; sections 2-6 are locked until it is bought again."
                : "Unlock forgotten, but the editor still unlocks every level; turn on Testing > Lock Paid Levels to lock them.");
        }

        // Marks every Meadow level solved, so Continue and the next level lead to the unlock screen.
        [MenuItem("Blocks Escape/Testing/Solve Free Levels")]
        static void SolveFreeLevels()
        {
            for (int i = 0; i < FreeLevels; i++) Progress.MarkSolved(i);
            Progress.LastPlayed = FreeLevels - 1;
            Debug.Log($"Levels 1-{FreeLevels} marked solved.");
        }
    }
}
