using System;
using System.Collections.Generic;
using System.Linq;
namespace GolfArcade.Multiplayer {
    /// The bots at a table are not all alike (12-02, Adnan: "we want one thats really good, some that are decent, some that are not as
    /// good"): one ace, then decent and weaker ones in turn, each a little apart from the next, dealt to the seats in a random order from
    /// the match's seed (every phone deals the same). Skill runs from 0 (wild) to 1 (pure): golf's bots miss by (1 - skill), bowling's
    /// CPU bowler takes it as its own skill.
    public static class BotSkills {
        public const double Ace=.95, Decent=.72, Weak=.42, Spread=.04;
        public static Dictionary<int,double> Deal(IEnumerable<int> seats,int seed) {
            var r=new Random(seed^0x5bd1e995);
            var order=seats.Distinct().OrderBy(s=>s).Select(s=>(s,key:r.Next())).OrderBy(x=>x.key).Select(x=>x.s).ToArray();
            var dealt=new Dictionary<int,double>();
            for(int i=0;i<order.Length;i++) {
                double tier=i==0?Ace:i%2==1?Decent:Weak;
                dealt[order[i]]=Math.Max(0,Math.Min(1,tier+(r.NextDouble()*2-1)*Spread));
            }
            return dealt;
        }
        /// "Ace", "Decent" or "Weak", for a skill dealt here (tests, diagnostics).
        public static string Tier(double skill)=>skill>=(Ace+Decent)/2?"Ace":skill>=(Decent+Weak)/2?"Decent":"Weak";
    }
}
