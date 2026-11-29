using System.Runtime.InteropServices;
using UnityEngine;

namespace GolfArcade.Game
{
    /// Which iPhone this is, by chip (2026-11-26, "we need to adjust the game based on the phone someones playing on"; "we are not
    /// allowing anything under 30 fps. we can degrade quality to the worst at 720p, nothing worse than that").
    ///
    /// From the hardware model identifier (`SystemInfo.deviceModel`, "iPhone14,5"), which no setting changes. The GPU share is the chip's
    /// 3DMark Wild Life Extreme score against the A19 Pro's (6,300), A13/A14 scaled from Geekbench Metal (work/device-spec-1126). It only
    /// chooses where a phone starts the first time it plays a sport; from then on the frame governor's own measurements (FramePace) and
    /// what this phone needed before (TennisQuality's memory) decide.
    /// Launch with `-sportsPhoneClass A14` (any Chip name) to make this phone start like another one.
    public enum Chip { Unknown, A12OrOlder, A13, A14, A15Small, A15, A16, A17Pro, A18Small, A18, A18Pro, A19, A19ProSmall, A19Pro, Newer }

    public static class PhoneClass
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string SportsLaunchString(string key);
#else
        static string SportsLaunchString(string key) => "";
#endif
        /// The lines a phone's own screen or a TV is never drawn below (Adnan, 11-26: "the worst at 720p, nothing worse than that").
        public const int MinLines = 720;
        /// Nor is anything ever slower than this.
        public const int MinFps = 30;

        static Chip? current;
        public static Chip Current => current ??= Resolve();
        public static string Model => SystemInfo.deviceModel ?? "";

        static Chip Resolve()
        {
            string forced = Flag("sportsPhoneClass");
            if (!string.IsNullOrEmpty(forced) && System.Enum.TryParse(forced, true, out Chip chosen))
            {
                Debug.Log($"[PhoneClass] {Model} starts as {chosen} (-sportsPhoneClass)");
                return chosen;
            }
            return ForModel(Model);
        }

        /// A launch argument (`-key value`) or an app default, "" when unset.
        public static string Flag(string key) { try { return SportsLaunchString(key) ?? ""; } catch { return ""; } }

        public static Chip ForModel(string model)
        {
            if (string.IsNullOrEmpty(model) || !model.StartsWith("iPhone")) return Chip.Unknown;   // the editor, the simulator, a Mac
            int comma = model.IndexOf(',');
            if (comma < 7 || !int.TryParse(model.Substring(6, comma - 6), out int major) || !int.TryParse(model.Substring(comma + 1), out int minor)) return Chip.Unknown;
            switch (major)
            {
                case <= 11: return Chip.A12OrOlder;                                  // XS, XS Max, XR and older
                case 12: return Chip.A13;                                            // 11, 11 Pro, 11 Pro Max, SE (2nd)
                case 13: return Chip.A14;                                            // 12 mini, 12, 12 Pro, 12 Pro Max
                case 14: return minor == 4 || minor == 5 || minor == 6 ? Chip.A15Small   // 13 mini, 13, SE (3rd): 4-core GPU
                                                                       : Chip.A15;       // 13 Pro, 13 Pro Max, 14, 14 Plus
                case 15: return Chip.A16;                                            // 14 Pro, 14 Pro Max, 15, 15 Plus
                case 16: return Chip.A17Pro;                                         // 15 Pro, 15 Pro Max
                case 17: return minor <= 2 ? Chip.A18Pro : minor == 5 ? Chip.A18Small : Chip.A18;   // 16 Pro / Pro Max, 16e, 16 / 16 Plus
                case 18: return minor <= 2 ? Chip.A19Pro : minor == 4 ? Chip.A19ProSmall : Chip.A19; // 17 Pro / Pro Max, Air, 17 (and 17e)
                default: return Chip.Newer;
            }
        }

        /// GPU speed against the A19 Pro's.
        public static float GpuShare(Chip chip) => chip switch
        {
            Chip.A12OrOlder => .22f, Chip.A13 => .28f, Chip.A14 => .34f, Chip.A15Small => .38f, Chip.A15 => .45f, Chip.A16 => .51f,
            Chip.A17Pro => .55f, Chip.A18Small => .48f, Chip.A18 => .61f, Chip.A18Pro => .76f, Chip.A19 => .72f, Chip.A19ProSmall => .85f,
            _ => 1f,
        };

        /// The rendering tier (TennisQuality.Settings): the full effects only where the GPU has the room for them.
        public static GolfArcade.Tennis.TennisQuality.Tier Tier(Chip chip) => GpuShare(chip) >= .7f ? GolfArcade.Tennis.TennisQuality.Tier.High
            : GpuShare(chip) >= .5f ? GolfArcade.Tennis.TennisQuality.Tier.Standard : GolfArcade.Tennis.TennisQuality.Tier.Low;

        /// The lines a phone draws the first time it plays a sport, before it has measured itself: on the phone's own screen (at most the
        /// 1080 it always had) and as the TV link's floor on a TV. The measured iPhone 17 Pro Max needs nearly all of a 60 fps frame for
        /// bowling at 1080, so a chip with half its GPU starts with roughly half the pixels (pixels cost about what they shade).
        public static int StartLines(Chip chip)
        {
            float share = GpuShare(chip);
            if (share >= .7f) return 1080;
            if (share >= .5f) return 900;
            if (share >= .37f) return 810;
            return MinLines;
        }
    }
}
