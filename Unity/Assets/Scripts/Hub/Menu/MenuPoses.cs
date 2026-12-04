using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Hub.Menu
{
    /// MENU POSES 12-04 (work/menu-poses-1204): which sport pose each hero in the menu line-up holds. The sport is the locker's (your last
    /// pick in Locker > sport, kept between launches); your hero starts on the regular pose and moves on to the action, then the celebration,
    /// every CycleSeconds while the menu sits there (Adnan: "3 per sport so it doesnt get stale"). Friends mirror your sport (the interim until
    /// the relay carries their own locker sport) and stand in the other poses, so the line-up never holds one pose four times. The Locker keeps
    /// the plain stand (the clothes are not covered). Settings > Reduce motion: the regular pose only, no rotation.
    /// MENU_POSES=0 (or PlayerPrefs "menu_poses" = 0) = the old Heroic stance. MENU_POSES_TENNIS / _GOLF / _BOWLING = "spec|spec|spec" (films).
    public static class MenuPoses
    {
        public static bool On => System.Environment.GetEnvironmentVariable("MENU_POSES") is string e && e.Length > 0 ? e != "0" : PlayerPrefs.GetInt("menu_poses", 1) == 1;
        public static float CycleSeconds = 20;

        /// Regular, action, celebration (MenuSportPose.Spec; the 12-02 picks, work/menu-poses-1202 "three poses per sport").
        public static readonly string[] Tennis = { "tennis:0:0:0:0:0:@B", "tennis:1.3:0:0:0.2:1:Serve:FT", "tennis:-0.4:0:0:0.3:0:EmoteFistPump:F" };
        public static readonly string[] Golf = { "golf:0:0:0:0:0:@A", "golf:3.3:-15:0:0:0:Drive:FB", "golf:-0.5:0:0:0:0:Og_react_win:F" };
        public static readonly string[] Bowling = { "bowling:0:0:0:0:0:@B", "bowling:2.55:-25:0:0.5:0:BowlShot", "bowling:-0.5:0:0:0:0:BowlReactStrike:F" };
        public static readonly string[] Names = { "regular", "action", "celebration" };

        public static string[] For(string sport)
        {
            var env = System.Environment.GetEnvironmentVariable("MENU_POSES_" + (sport ?? "").ToUpperInvariant());
            if (!string.IsNullOrEmpty(env)) { var l = env.Split('|'); if (l.Length >= 3) return l; }
            return sport == "golf" ? Golf : sport == "bowling" ? Bowling : Tennis;
        }

        /// The menu's sport: the locker's last pick, kept between launches.
        public static string Sport
        {
            get { var s = PlayerPrefs.GetString("menu_pose_sport", "tennis"); return s == "golf" || s == "bowling" ? s : "tennis"; }
            set { var s = value == "golf" || value == "bowling" ? value : "tennis"; if (PlayerPrefs.GetString("menu_pose_sport", "tennis") != s) PlayerPrefs.SetString("menu_pose_sport", s); }
        }
    }

    /// MENU POSES 12-04: the line-up's poses, run by MenuStage every frame in place of its Heroic stance.
    /// LOCKER 12-04 (Adnan: "when someone selects a new racket club or ball it needs to show what it looks like, so when someone clicks
    /// equipment the character holds the ball that is selected"): this phone's equipment skins (the hub look carries them), and whether
    /// the Locker's EQUIPMENT page is up (the hero then holds that sport's gear in its regular pose: racket, club + golf ball, bowling ball).
    public static class MenuGear
    {
        public static string Club = "standard", Ball = "standard", Racket = "standard", BowlingBall = "standard";
        public static bool Showing;
        public static string Key => Club + "/" + Ball + "/" + Racket + "/" + BowlingBall;
        public static void Set(string club, string ball, string racket, string bowlingBall)
        {
            Club = GolfArcade.Game.PartyCosmetics.ValidClub(club); Ball = GolfArcade.Game.PartyCosmetics.ValidBall(ball);
            Racket = GolfArcade.Game.PartyCosmetics.ValidRacket(racket); BowlingBall = GolfArcade.Game.PartyCosmetics.ValidBowlingBall(bowlingBall);
        }
    }

    public sealed class MenuPoseLineup
    {
        readonly Dictionary<HubPlayer, string> applied = new Dictionary<HubPlayer, string>();
        string sport; int index; float since = -1;
        /// Tests / films: hold this pose index (-1 = rotate).
        public static int Force = -1;
        /// Tests / films: this sport instead of the locker's.
        public static string ForceSport;
        public int Index => index;
        public string SportNow => sport;

        public void Tick(HubWorld world, HubRemotes remotes, IList<string> friends, bool solo, bool reduceMotion)
        {
            var me = world ? world.Player : null; if (!me) return;
            // the Locker's EQUIPMENT page: the hero holds the picked gear (regular pose, the locker's sport); a new pick rebuilds it
            bool gear = solo && world.Hud && world.Hud.LockerSection == "equipment";
            MenuGear.Showing = gear;
            if (gear)
            {
                var gone = new List<HubPlayer>(); foreach (var h in applied.Keys) if (h != me) gone.Add(h);
                foreach (var h in gone) { MenuSportPose.Clear(h); applied.Remove(h); }
                Apply(world, me, MenuPoses.For(world.Hud.MenuSport)[0], true, "|gear|" + MenuGear.Key);
                since = -1; sport = null;
                return;
            }
            if (solo)
            {
                // the Locker: the plain stand, no equipment (the clothes are not covered)
                if (applied.Count > 0)
                {
                    foreach (var h in applied.Keys) MenuSportPose.Clear(h);
                    applied.Clear();
                }
                if (me.hero && me.hero.Stance != -1) me.hero.SetStance(-1);
                since = -1;
                return;
            }
            string want = !string.IsNullOrEmpty(ForceSport) ? ForceSport : world.Hud ? world.Hud.MenuSport : MenuPoses.Sport;
            float now = Time.unscaledTime;
            if (want != sport || since < 0) { sport = want; index = 0; since = now; }
            bool emoting = Emoting(me);
            if (remotes) foreach (var id in friends) emoting |= Emoting(remotes.PlayerOf(id));
            if (emoting) since += Time.unscaledDeltaTime;   // an emote pauses the rotation
            if (reduceMotion) index = 0;
            else if (now - since > MenuPoses.CycleSeconds) { index = (index + 1) % 3; since = now; }
            if (Force >= 0) index = Force % 3;
            var specs = MenuPoses.For(sport);
            Apply(world, me, specs[index], true);
            if (remotes)
                for (int i = 0; i < friends.Count; i++)
                {
                    var f = remotes.PlayerOf(friends[i]); if (!f) continue;
                    Apply(world, f, specs[(index + i + 1) % 3], false);   // the friends stand in the other poses (4 heroes, 3 poses)
                }
            // friends who left
            if (applied.Count > 1 + friends.Count) { var gone = new List<HubPlayer>(); foreach (var h in applied.Keys) if (!h) gone.Add(h); foreach (var h in gone) applied.Remove(h); }
        }

        static bool Emoting(HubPlayer h) { var m = h ? h.GetComponent<MenuSportPose>() : null; return m && m.enabled && m.InEmote; }

        void Apply(HubWorld world, HubPlayer h, string spec, bool local, string extra = "")
        {
            if (!h || !h.hero) return;
            var m = h.GetComponent<MenuSportPose>();
            if (local && extra == "") extra = "|" + MenuGear.Key;   // a new racket / club / ball skin re-hooks the pose
            if (applied.TryGetValue(h, out var s) && s == spec + extra && m && m.enabled) return;
            var sp = MenuSportPose.Spec.Parse(spec);
            if (local && h.KitSport != sp.sport) world.ShowKit(sp.sport);   // (re-puts the locker's look on the rebuilt hero)
            MenuSportPose.Set(h, world.Camera, sp, local: local);
            if (!local) MenuHeroGaze.Attach(h, world.Camera);
            applied[h] = spec + extra;
        }
    }
}
