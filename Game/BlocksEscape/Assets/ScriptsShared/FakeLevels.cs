using UnityEngine;

namespace BlocksEscape
{
    // For trying the game with more levels than there are, such as the level map with all its steps: the catalog claims
    // this many, each one opening a real level (they repeat), and progress is kept apart from the real one. Only in the
    // editor and Development Builds, turned on in Blocks Escape > Testing > Fake Levels; release builds never have any.
    public static class FakeLevels
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const string CountKey = "testing.fakeLevels";
        static int _count = -1;

        // How many levels to claim; 0 for the real ones.
        public static int Count => _count >= 0 ? _count : _count = PlayerPrefs.GetInt(CountKey, 0);

        // Starts the fake levels over with this many solved, in order but for a gap that leaves one field a level short.
        public static void Set(int count, int solved)
        {
            _count = count;
            if (count > 0) PlayerPrefs.SetInt(CountKey, count);
            else PlayerPrefs.DeleteKey(CountKey);
            Progress.Reload();
            if (count > 0)
            {
                Progress.Reset();
                Progress.MarkSolved(solved, solved > Gap + 60 ? Gap : -1);
                if (solved > 0) Progress.LastPlayed = solved - 1;
            }
            PlayerPrefs.Save();
        }

        public const int Gap = 1020; // level 1021, which opens the first real level: quick to solve
#else
        public const int Count = 0;
#endif
    }
}
