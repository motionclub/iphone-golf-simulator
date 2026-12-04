using System;

namespace GolfArcade.Swing
{
    /// How well the ball was struck, Wii Sports style: the word that pops up at impact.
    public enum StrikeGrade { Perfect, Great, Good, Thin }

    /// Which way the ball bends, for a right-handed swing: a little either way is a draw or a
    /// fade, a lot is a hook or a slice.
    public enum ShotShape { Straight, Draw, Fade, Hook, Slice }

    /// The verdict on one strike, read off what the detector measured.
    public readonly struct StrikeReport
    {
        public readonly StrikeGrade Grade;
        public readonly ShotShape Shape;
        /// Backswing time over downswing time; tour players swing close to 3:1.
        public readonly double TempoRatio;

        public StrikeReport(StrikeGrade grade, ShotShape shape, double tempo) { Grade = grade; Shape = shape; TempoRatio = tempo; }

        public string GradeWord => Grade switch
        {
            StrikeGrade.Perfect => "PERFECT!",
            StrikeGrade.Great => "GREAT!",
            StrikeGrade.Good => "GOOD",
            _ => "THIN",
        };

        public string ShapeWord => Shape switch
        {
            ShotShape.Draw => "DRAW",
            ShotShape.Fade => "FADE",
            ShotShape.Hook => "HOOK",
            ShotShape.Slice => "SLICE",
            _ => "STRAIGHT",
        };
    }

    public static class Strikes
    {
        /// Curve (spin-axis tilt, degrees) past which a draw or fade becomes a hook or slice.
        public const double BigCurve = 7;
        /// Tempo, backswing over downswing, that counts as smooth.
        public const double SmoothTempoLow = 2, SmoothTempoHigh = 8;   // (the detector sees the downswing late and short, so it reads long)

        public static ShotShape ShapeOf(double curveDegrees)
        {
            if (!double.IsFinite(curveDegrees) || Math.Abs(curveDegrees) < 0.5) return ShotShape.Straight;
            bool big = Math.Abs(curveDegrees) >= BigCurve;
            return curveDegrees > 0 ? (big ? ShotShape.Slice : ShotShape.Fade) : (big ? ShotShape.Hook : ShotShape.Draw);
        }

        /// Ball speed each grade adds on top of the club. The club's listed yards are what a PERFECT strike carries, near
        /// enough to the yard (Adnan 12-01: "it often goes way further than the listed yardage, it should be approximately
        /// accurate"; PERFECT used to add 6 % ball speed and a fast swing 4 % more, so a 240 driver carried up to 276).
        /// A GREAT strike comes up a touch short, a GOOD or THIN one a little shorter; swinging harder than committed adds
        /// nothing (the full swing is the whole club).
        public const double PerfectBonus = 0, GreatBonus = -0.01, GoodBonus = -0.02, FastBonus = 0;
        /// Spin either way from swing to swing (it moves the roll, not the carry).
        public const double SpinScatter = 0.1;

        /// Ball speed either way from swing to swing, by grade: a PERFECT strike is all but exact (about a yard on a 7-iron),
        /// a GOOD one up to about 3 % of the carry either way.
        public static double SpeedScatter(StrikeGrade grade) => grade switch
        {
            StrikeGrade.Perfect => 0.005,
            StrikeGrade.Great => 0.012,
            _ => 0.02,
        };

        /// The strike on top of the swing's power: the full swing is the whole club, flown to its number by a pure
        /// strike and a little short by a worse one, and every swing a little differently. `luck` and `spinLuck` are
        /// 0–1 draws for the scatter.
        public static SwingImpact Pure(SwingImpact impact, StrikeReport report, double luck, double spinLuck)
        {
            double grade = report.Grade switch { StrikeGrade.Perfect => PerfectBonus, StrikeGrade.Great => GreatBonus, _ => GoodBonus };
            double commit = double.IsFinite(impact.Commit) ? impact.Commit : 1;
            double fast = FastBonus * Math.Max(0, Math.Min(1, commit - 1));
            impact.SpeedBonus = grade + fast + (Math.Max(0, Math.Min(1, luck)) - 0.5) * 2 * SpeedScatter(report.Grade);
            impact.SpinScatter = (Math.Max(0, Math.Min(1, spinLuck)) - 0.5) * 2 * SpinScatter;
            return impact;
        }

        /// Committed (the downswing had the speed), square (no curve to speak of) and smooth
        /// (a real tempo, not a snatch) is PERFECT; lose one and it is GREAT, more and it is GOOD.
        /// A downswing pushed rather than swung catches the ball THIN whatever else it did.
        public static StrikeReport Judge(SwingImpact impact)
        {
            var shape = ShapeOf(impact.CurveDegrees);
            double back = impact.TempoSeconds - impact.DownswingSeconds;
            double tempo = impact.DownswingSeconds > 1e-3 && back > 0 ? back / impact.DownswingSeconds : 0;
            if (impact.Thin > 0.25) return new StrikeReport(StrikeGrade.Thin, shape, tempo);
            bool committed = impact.Commit >= 1;
            bool square = shape == ShotShape.Straight;
            bool shaped = shape is ShotShape.Draw or ShotShape.Fade;
            bool smooth = tempo >= SmoothTempoLow && tempo <= SmoothTempoHigh;
            int faults = (committed ? 0 : 1) + (square ? 0 : shaped ? 1 : 2) + (smooth ? 0 : 1);
            var grade = faults == 0 ? StrikeGrade.Perfect : faults == 1 ? StrikeGrade.Great : StrikeGrade.Good;
            return new StrikeReport(grade, shape, tempo);
        }
    }
}
