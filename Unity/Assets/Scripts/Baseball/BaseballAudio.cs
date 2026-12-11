using GolfArcade.Game;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// Ballpark sound (PLAN_Baseball.md §6): the crack of the bat and the pop of the mitt synthesised per pitch (louder and brighter
    /// for harder contact), the release whoosh, and the crowd from the game's own recordings (the murmur bed, applause for hits, the
    /// roar for a home run, an "ooh" for a long out).
    public sealed class BaseballAudio : MonoBehaviour
    {
        const int Rate = 44100;
        AudioSource fx, crowd, bed;
        AudioClip[] roar, applause, ooh, groan;
        readonly AudioClip[] cracks = new AudioClip[4], pops = new AudioClip[3];
        AudioClip whoosh, tick, super;
        BaseballGame game;

        public static BaseballAudio Create(BaseballGame game)
        {
            var a = game.gameObject.AddComponent<BaseballAudio>();
            a.game = game;
            a.Build();
            return a;
        }

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = 0; s.loop = loop;
            return s;
        }

        void Build()
        {
            fx = Source(false); crowd = Source(false); bed = Source(true);
            bed.clip = First("sfx/crowd/golf_murmur") ?? First("sfx/crowd/tennis_murmur");
            bed.volume = .32f; if (bed.clip) bed.Play();
            roar = GameAudio.Load("sfx/crowd/golf_roar"); applause = GameAudio.Load("sfx/crowd/tennis_applause_short"); ooh = GameAudio.Load("sfx/crowd/golf_ooh"); groan = GameAudio.Load("sfx/crowd/golf_groan");
            for (int i = 0; i < cracks.Length; i++) cracks[i] = Make("BatCrack" + i, Crack(i / (float)(cracks.Length - 1), 7 + i));
            for (int i = 0; i < pops.Length; i++) pops[i] = Make("MittPop" + i, Pop(i / (float)(pops.Length - 1), 21 + i));
            whoosh = Make("Release", Whoosh());
            tick = Make("FoulTick", Crack(0, 3, .35f));
            super = Make("Super", Rise());
            game.Called += Called;
        }

        /// Every sound as it starts (clip, volume): the demo recorder writes the game's soundtrack from these (batch mode has no audio
        /// device to capture). The crowd bed loops underneath (Bed).
        public static System.Action<AudioClip, float> Heard;
        public AudioClip Bed => bed ? bed.clip : null;
        public float BedVolume => bed ? bed.volume : 0;
        static void Play(AudioSource source, AudioClip clip, float volume) { if (!clip) return; source.PlayOneShot(clip, volume); Heard?.Invoke(clip, volume * source.volume); }

        static AudioClip First(string name) { var c = GameAudio.Load(name); return c != null && c.Length > 0 ? c[0] : null; }
        static AudioClip Pick(AudioClip[] set) => set != null && set.Length > 0 ? set[Random.Range(0, set.Length)] : null;
        static AudioClip Make(string name, float[] mono) { var c = AudioClip.Create(name, mono.Length, 1, Rate, false); c.SetData(mono, 0); return c; }

        public void Release(float mph) { if (whoosh) Play(fx, whoosh, Mathf.InverseLerp(70, 100, mph) * .35f + .2f); }
        public void Mitt(float mph) { Play(fx, pops[Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(72, 99, mph) * 2), 0, 2)], .55f + .35f * Mathf.InverseLerp(72, 99, mph)); }
        public void Contact(BaseballHit hit, bool foulBack)
        {
            if (foulBack) { Play(fx, tick, .6f); return; }
            int i = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(55, 108, hit.exitMph) * (cracks.Length - 1)), 0, cracks.Length - 1);
            Play(fx, cracks[i], .55f + .45f * Mathf.Clamp01(hit.quality + .3f));
        }
        /// A super move: a rising whoom.
        public void Super() { if (super) Play(fx, super, .7f); }
        /// It got away (a clutch catch missed): the crowd's groan.
        public void Groan() { var c = Pick(groan); if (c) Play(crowd, c, .5f); }

        public void Crowd(float size)
        {
            var c = size > .9f ? Pick(roar) : Pick(applause);
            if (c) Play(crowd, c, Mathf.Lerp(.35f, .9f, size));
        }

        void Called(string what)
        {
            if (what.Contains("OUT") && what.Contains("FLY") && game.LastPlay != null && game.LastPlay.FieldAt.z > 80) { var c = Pick(ooh); if (c) Play(crowd, c, .6f); }
            if (what == "STRIKEOUT" || what == "CALLED THIRD STRIKE") { var c = Pick(applause); if (c) Play(crowd, c, .35f); }
            if (what.Contains("DOUBLE PLAY")) { var c = Pick(groan); if (c) Play(crowd, c, .4f); }
        }

        // ---------------------------------------------------------------- synthesis
        /// The crack: a hard transient, then the ash ringing at a few hollow-wood modes; `hard` 0..1 brightens and lengthens it.
        static float[] Crack(float hard, int seed, float gain = 1)
        {
            int n = (int)(Rate * .32f);
            var o = new float[n]; var r = new System.Random(seed);
            float[] f = { 900 + 500 * hard, 1750 + 600 * hard, 3100 + 900 * hard, 5200 };
            float[] d = { 26 - 10 * hard, 38 - 12 * hard, 55, 90 };
            float[] a = { .45f, .35f + .2f * hard, .25f, .12f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, v = 0;
                for (int k = 0; k < f.Length; k++) v += a[k] * Mathf.Sin(2 * Mathf.PI * f[k] * t + k) * Mathf.Exp(-d[k] * t);
                float noise = ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-t * 260) * (1.2f + hard);
                float body = Mathf.Sin(2 * Mathf.PI * 140 * t) * Mathf.Exp(-t * 30) * .3f;
                o[i] = Mathf.Clamp((v + noise + body) * .6f * gain, -1, 1);
            }
            return o;
        }

        /// The mitt: a low leather thump with a short slap on top.
        static float[] Pop(float hard, int seed)
        {
            int n = (int)(Rate * .22f);
            var o = new float[n]; var r = new System.Random(seed);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float thump = Mathf.Sin(2 * Mathf.PI * (95 + 40 * hard) * t * (1 - t * 2)) * Mathf.Exp(-t * 24);
                float slap = ((float)r.NextDouble() * 2 - 1) * Mathf.Exp(-t * (180 - 60 * hard));
                o[i] = Mathf.Clamp(thump * .8f + slap * (.35f + .3f * hard), -1, 1) * .8f;
            }
            return o;
        }

        /// The super move's sound: a sweep up an octave and a half with a shimmer, over 0.6 s.
        static float[] Rise()
        {
            int n = (int)(Rate * .6f);
            var o = new float[n]; float ph = 0, ph2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, k = t / .6f;
                float f = 180 * Mathf.Pow(2, 1.6f * k);
                ph += 2 * Mathf.PI * f / Rate; ph2 += 2 * Mathf.PI * f * 2.01f / Rate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.15f)) * (1 - k * .3f);
                o[i] = (Mathf.Sin(ph) * .5f + Mathf.Sin(ph2) * .22f * (.5f + .5f * Mathf.Sin(t * 60))) * env * .55f;
            }
            return o;
        }

        static float[] Whoosh()
        {
            int n = (int)(Rate * .25f);
            var o = new float[n]; var r = new System.Random(5); float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .25f));
                lp += (((float)r.NextDouble() * 2 - 1) - lp) * .18f;
                o[i] = lp * env * .5f;
            }
            return o;
        }
    }
}
