using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Tennis
{
    /// COSMETICS 11-29: the lit cigar (HeroAccessories item "cigar", slot Face). A rigid prop on the Head bone, built in code (no imported asset):
    /// built to the sheet ArtDir/cosmetics/cigar/smoking_cigar_sheet.png (108 mm, 24 mm across): a tapered bite end, a caramel leaf wrapper, a wide
    /// red band with a gold diamond-and-eye emblem, a charred ragged edge at the lit end, a glowing burn line and lumpy cracked ash; drawn with the
    /// hero's own character surface so it lights like the racket.
    ///
    /// IN THE MOUTH (pass 2, Adnan: "needs to look like it's actually in the mouth, it's just floating"): the cap sits 12 mm behind the lips and
    /// the lips close round it. This hero's body mesh gets its own copy in which the lip skin is pushed out onto the cigar's surface where the
    /// cigar passes through, and the skin just round it is drawn in towards it (a pucker), with the normals turned to match. Other systems swap the
    /// body mesh at runtime (covers, hands): LateUpdate re-derives the lips from whatever mesh is current, and taking the cigar off restores it.
    /// The end in the mouth is darker (damp leaf).
    ///
    /// SMOKE (pass 2, Adnan: "make the smoking way more descriptive and add a lot more depth"), in layers:
    ///   - a thin filament off the ash (dense soft streaks stretched along their motion) that rises, speeds up and breaks into curls;
    ///   - soft billows round it, from a 2x2 atlas of lumpy puffs with light baked in from above (they read as volumes, not flat dots), cool blue-grey;
    ///   - the smoking cycle: a DRAW (the burn line goes from red to orange-yellow, the glow swells, a spark or two, the tip smokes harder), a short
    ///     HOLD, then an EXHALE from the lips in three waves of warm white cloud; every other exhale also streams from both nostrils, every third
    ///     ends with a smoke ring that drifts out and widens; ash flecks drop from the foot now and then.
    /// Everything is world-space (it trails behind a moving head) and on unscaled time (the menu runs while a match loads behind it).
    ///
    /// Fit: nothing is hand-placed per body. The lips are found on the hero's own bind-pose body mesh in Head space: the face axes come from
    /// HeroFaceBasis (eye normals + head up), the eye centres anchor the search, the midline profile gives the nose tip and then the mouth slit
    /// between the two lip peaks; the cigar goes off-centre between the lips, angled out and down. Male and female (and later face sculpts) fit themselves.
    [DefaultExecutionOrder(300)]
    public sealed class HeroCigar : MonoBehaviour
    {
        public const string SocketName = "Cigar socket", LipsTag = " (cigar lips)";
        // product numbers (metres), from the sheet ArtDir/cosmetics/cigar/smoking_cigar_sheet.png: 108 mm overall, 24 mm across, a tapered bite end
        // seated at the lip corner, the lit end about 7 degrees down
        // EXAGGERATED (Adnan 11-29: "make the cigar way bigger and exaggerated"): the sheet's proportions blown up 1.7x, a cartoon stogie,
        // 184 mm long and 41 mm across; the tapered bite end still sits in the lip corner.
        public const float Scale = 1.7f;
        public const float Length = .108f * Scale, Radius = .012f * Scale, Tuck = .013f, CornerMale = .017f, CornerFemale = .015f, FemaleSize = .84f, YawOut = 34f, PitchDown = 14f;   // angled well out and down (gangster): it reads side-on from the front, not end-on
        const float TipR = .0032f * Scale, TaperLen = .026f * Scale, BandFrom = .029f * Scale, BandTo = .046f * Scale, EmberLen = .0025f * Scale, AshLen = .010f * Scale, CharLen = .008f * Scale;
        const int Segments = 24;
        static float BodyEnd => Length - AshLen - EmberLen;

        /// The wrapper's radius at `z` mm along the cigar: a small dome at the bite end, the taper (a little convex), then the near-straight body.
        public static float RadiusAt(float z)
        {
            if (z <= 0) return 0;
            if (z <= TipR) return TipR * Mathf.Sin(Mathf.Acos(Mathf.Clamp(1 - z / TipR, -1, 1)));
            if (z < TaperLen) { float s = (z - TipR) / (TaperLen - TipR); return TipR + (Radius - TipR) * Mathf.Pow(Mathf.Sin(s * Mathf.PI * .5f), .8f); }
            return Radius * (1 + .012f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((z - TaperLen) / (BodyEnd - TaperLen))));
        }
        /// The charred wrapper edge at the lit end: how far (metres) it has burnt back at angle `a`.
        static float Ragged(float a) => Scale * (.0013f + .0011f * Mathf.Sin(3 * a + .7f) + .0007f * Mathf.Sin(7 * a + 2f) + .0004f * Mathf.Sin(13 * a));
        /// Lumpy ash.
        static float Lumps(float a, float z) => 1 + .045f * Mathf.Sin(5 * a + z / Scale * 700) + .03f * Mathf.Sin(9 * a + 1.3f) + .02f * Mathf.Sin(14 * a + z / Scale * 1500);
        // the lips round the cigar: skin this far off the wrapper, the pucker band beyond it, and how hard it pulls in
        const float LipGap = .0006f, PuckerBand = .013f, PuckerPull = .72f;

        public MatchHeroLook look;
        public readonly List<Renderer> renderers = new List<Renderer>();
        public string FitReport { get; private set; } = "";
        public string LipsReport { get; private set; } = "";
        ParticleSystem wisp, billow, exhale, nose, ring, ash, sparks, glow;
        Material wrapperMat, bandMat, ashMat, emberMat, puffMat, plumeMat, dotMat, glowMat;
        Transform tip, foot, head, prop;

        // ---------------------------------------------------------------- directed by the smoking performance (HeroSmoking)
        /// The cigar itself (mesh, burn line, ash; this socket stays at the lips and is where the mouth's smoke comes from).
        public Transform Prop => prop;
        public Vector3 FootWorld => foot ? foot.position : transform.position;
        /// True: the lips close round the cigar (it is in the mouth). False: the plain lips (it is in the hand).
        public bool LipsClosed = true;
        /// True: a performance starts the draws (StartDraw) instead of this component's own timer.
        public bool Directed;
        /// 0 = not lit yet (dark end, no smoke), 1 = burning.
        public float Lit = 1;
        public bool Busy => phase != Phase.Idle;
        public bool Exhaling => phase == Phase.Exhale;
        /// The cigar in the hand: `rot` its orientation, `grip` where on it (metres from the bite end along +Z) sits at `gripWorld`; `w` blends from the mouth.
        public void HoldAt(Vector3 gripWorld, Quaternion rot, float grip, float w)
        {
            if (!prop) return;
            if (w <= 0) { prop.localPosition = Vector3.zero; prop.localRotation = Quaternion.identity; return; }
            var pos = gripWorld - rot * new Vector3(0, 0, grip * transform.lossyScale.z);
            prop.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, w), Quaternion.Slerp(transform.rotation, rot, w));
        }
        /// Where the cigar's point `grip` is while it sits in the mouth, and its orientation there.
        public Vector3 MouthPoint(float grip) => transform.TransformPoint(new Vector3(0, 0, grip));
        public void StartDraw() { if (phase == Phase.Idle) { phase = Phase.Draw; phaseAt = Time.unscaledTime; cycle++; noseThisTime = cycle % 2 == 0; } }
        /// A small puff out of the lips (lighting up).
        public void Puff(int n) { if (shown && exhale) exhale.Emit(n); }
        public void TapAsh(int n) { if (shown && ash && Lit > .5f) ash.Emit(n); }
        Vector3 noseL, noseR;   // nostrils, Head-local
        bool shown = true;
        Vector3 wispDrift = new Vector3(9, 9, 9);

        // the smoking cycle
        enum Phase { Idle, Draw, Hold, Exhale }
        Phase phase; float phaseAt, nextDraw; int cycle;
        int exhaleWave; bool ringDone, noseThisTime;
        const float DrawTime = 1.1f, HoldTime = .35f;
        public string PhaseName => phase.ToString();
        /// Seconds between one exhale and the next draw (captures shorten it to film a few cycles).
        public static Vector2 DrawGap = new Vector2(6f, 9f);
        static readonly float[] WaveAt = { 0, .2f, .45f }; static readonly int[] WaveCount = { 7, 5, 3 };
        readonly ParticleSystem.Particle[] glowOne = new ParticleSystem.Particle[1];

        static Mesh mesh;
        static Texture2D wrapperTex, bandTex, ashTex, puffTex;

        // ---------------------------------------------------------------- build
        public static HeroCigar Build(MatchHeroLook look)
        {
            if (!look || !look.body) return null;
            var head = look.Bone(HumanBodyBones.Head);
            if (!head) return null;
            var old = head.Find(SocketName); if (old) Kill(old.gameObject);
            var go = new GameObject(SocketName); go.layer = look.body.gameObject.layer;
            go.transform.SetParent(head, false);
            var c = go.AddComponent<HeroCigar>(); c.look = look; c.head = head;
            if (!c.Fit(head)) { Kill(go); return null; }
            c.BuildProp();
            c.BuildSmoke();
            c.KeepLips();
            c.nextDraw = Time.unscaledTime + Random.Range(1.5f, 3f);
            HeroSmoking.For(look, c);   // lighting it up, then the hand taking it out and back (menu hero; elsewhere the cigar smokes on its own)
            return c;
        }

        /// Places this socket between the lips (Head-local, pose independent). False when the head has no readable face to fit to.
        bool Fit(Transform head)
        {
            var body = look.body; var bm = body.sharedMesh;
            if (bm && bm.name.Contains(LipsTag) && lipSource.TryGetValue(bm, out var clean) && clean) bm = clean;   // fit to the plain lips
            int hi = System.Array.IndexOf(body.bones, head);
            if (!bm || !bm.isReadable || hi < 0 || hi >= bm.bindposes.Length) return false;
            Matrix4x4 toHead = bm.bindposes[hi];

            // face axes in Head space (HeroFaceBasis works in the face mesh's frame; the face is rigid under the head)
            Vector3 r, u, f; Vector3? eye = null;
            var faceT = look.face ? look.face.transform : null;
            var filter = look.face ? look.face.GetComponent<MeshFilter>() : null;
            if (faceT && filter && filter.sharedMesh)
            {
                HeroFaceBasis.Get(look, out var fr, out var fu, out var ff);
                f = head.InverseTransformDirection(faceT.TransformDirection(ff)).normalized;
                u = head.InverseTransformDirection(faceT.TransformDirection(fu)).normalized;
                var fm = filter.sharedMesh;
                if (fm.isReadable)
                {
                    var mats = look.face.sharedMaterials; var verts = fm.vertices; Vector3 sum = Vector3.zero; int n = 0;
                    for (int s = 0; s < Mathf.Min(mats.Length, fm.subMeshCount); s++)
                        if (mats[s] && mats[s].name.Contains("Sclera")) foreach (int i in fm.GetTriangles(s)) { sum += verts[i]; n++; }
                    if (n > 0) eye = head.InverseTransformPoint(faceT.TransformPoint(sum / n));
                }
            }
            else
            {
                // CIGAR ALL HEROES 12-04: no face mesh (the six Hero1130 heroes have the face in the body). Take the hero's forward/up in the
                // BIND pose (mesh space through the head's bindpose), not the current pose: an idle head turn tilted the old frame.
                var bodyT = body.transform;
                f = toHead.MultiplyVector(bodyT.InverseTransformDirection(look.transform.forward)).normalized;
                u = toHead.MultiplyVector(bodyT.InverseTransformDirection(look.transform.up)).normalized;
            }
            f = (f - u * Vector3.Dot(f, u)).normalized; r = Vector3.Cross(u, f).normalized; u = Vector3.Cross(f, r).normalized;

            // the body's vertices in the face frame (x right, y up, z forward), around the head
            var src = bm.vertices; var q = new List<Vector3>(4096); var onHead = new List<bool>(4096);
            // which vertices ride the head (the head bone or a bone under it: jaw, eyes): the face, never the chest or the shoulders
            var headBones = new bool[body.bones.Length];
            for (int b = 0; b < body.bones.Length; b++) headBones[b] = body.bones[b] && (body.bones[b] == head || body.bones[b].IsChildOf(head));
            var bw = bm.boneWeights; bool weights = bw.Length == src.Length;
            for (int vi = 0; vi < src.Length; vi++)
            {
                var p = toHead.MultiplyPoint3x4(src[vi]);
                if (p.sqrMagnitude > .25f * .25f) continue;
                q.Add(new Vector3(Vector3.Dot(p, r), Vector3.Dot(p, u), Vector3.Dot(p, f)));
                bool h = true;
                if (weights)
                {
                    var w = bw[vi]; float hw = 0;
                    if (w.boneIndex0 < headBones.Length && headBones[w.boneIndex0]) hw += w.weight0;
                    if (w.boneIndex1 < headBones.Length && headBones[w.boneIndex1]) hw += w.weight1;
                    if (w.boneIndex2 < headBones.Length && headBones[w.boneIndex2]) hw += w.weight2;
                    if (w.boneIndex3 < headBones.Length && headBones[w.boneIndex3]) hw += w.weight3;
                    h = hw > .5f;
                }
                onHead.Add(h);
            }
            if (q.Count < 50) return false;
            Vector3 e = eye.HasValue ? new Vector3(Vector3.Dot(eye.Value, r), Vector3.Dot(eye.Value, u), Vector3.Dot(eye.Value, f)) : Vector3.zero;
            if (!eye.HasValue)
            {   // no eyes to anchor to: the frontmost midline point OF THE HEAD is the nose; eyes ~4 cm above it.
                // CIGAR ALL HEROES 12-04: over every vertex within 25 cm this found a woman's bust (the cigar sat on her chest).
                float best = float.MinValue;
                for (int k = 0; k < q.Count; k++) { var p = q[k]; if (onHead[k] && (weights || p.y > -.02f) && Mathf.Abs(p.x) < .008f && p.z > best) { best = p.z; e = new Vector3(0, p.y + .04f, p.z); } }
                if (best == float.MinValue) return false;
            }

            // midline profile: the frontmost point per 1.5 mm of height
            const float bin = .0015f; float y0 = e.y - .12f; int nb = Mathf.CeilToInt(.12f / bin);
            var prof = new float[nb]; for (int i = 0; i < nb; i++) prof[i] = float.NaN;
            foreach (var p in q)
            {
                if (Mathf.Abs(p.x) > .008f || p.y < y0 || p.y >= e.y || p.z < e.z - .04f) continue;
                int b = (int)((p.y - y0) / bin); if (b < 0 || b >= nb) continue;
                if (float.IsNaN(prof[b]) || p.z > prof[b]) prof[b] = p.z;
            }
            float Y(int b) => y0 + (b + .5f) * bin;
            int Bin(float y) => Mathf.Clamp((int)((y - y0) / bin), 0, nb - 1);
            int ArgMax(float from, float to) { int best = -1; for (int b = Bin(from); b <= Bin(to); b++) if (!float.IsNaN(prof[b]) && (best < 0 || prof[b] > prof[best])) best = b; return best; }
            int nose = ArgMax(e.y - .075f, e.y - .015f);
            if (nose < 0) return false;
            float yn = Y(nose), zn = prof[nose];
            int upper = ArgMax(yn - .032f, yn - .012f);
            int lower = upper >= 0 ? ArgMax(yn - .060f, Y(upper) - .006f) : -1;
            int slit = -1;
            if (upper >= 0 && lower >= 0 && lower < upper)
                for (int b = lower + 1; b < upper; b++) if (!float.IsNaN(prof[b]) && (slit < 0 || prof[b] < prof[slit])) slit = b;
            bool found = slit >= 0;
            float ys = found ? Y(slit) : yn - .03f;
            float zSlit = found ? prof[slit] : zn - .02f;

            // the entry: the lip surface a little to the hero's right of the midline, at the slit
            // the crease where the cigar goes in, measured at the entry column itself (the mouth line curves away from the midline's height):
            // the front of the lips per 1 mm of height there, the deepest point between the two lips = the crease, the lips' front = where the cap tucks behind
            float side = look.female ? CornerFemale : CornerMale, zc = float.MinValue, ysMid = ys;
            {
                const float cb = .001f; int cn = 25; var col = new float[cn]; for (int i = 0; i < cn; i++) col[i] = float.NaN;
                float cy0 = ys - .012f;
                foreach (var p in q)
                {
                    if (Mathf.Abs(p.x - side) > .003f || p.z > zSlit + .012f || p.z < zSlit - .03f) continue;
                    int b = (int)((p.y - cy0) / cb); if (b < 0 || b >= cn) continue;
                    if (float.IsNaN(col[b]) || p.z > col[b]) col[b] = p.z;
                }
                // the two lips at this column: the most forward bin above the midline crease (upper lip) and below it (lower lip), then the deepest
                // bin between them. (A plain minimum over the window finds the chin fold under the lower lip instead.)
                int mid = Mathf.Clamp((int)((ys - cy0) / cb), 0, cn - 1), up = -1, lo = -1, crease = -1;
                for (int b = mid - 1; b < Mathf.Min(cn, mid + 9); b++) if (b >= 0 && !float.IsNaN(col[b]) && (up < 0 || col[b] > col[up])) up = b;
                for (int b = Mathf.Max(0, mid - 9); b <= mid + 1 && b < cn; b++) if (!float.IsNaN(col[b]) && (lo < 0 || col[b] > col[lo])) lo = b;
                if (up >= 0 && lo >= 0 && lo < up)
                    for (int b = lo; b <= up; b++) if (!float.IsNaN(col[b]) && (crease < 0 || col[b] < col[crease])) crease = b;
                if (crease >= 0)
                {
                    ys = cy0 + (crease + .5f) * cb + .001f;   // a hair above the crease: the upper lip drapes over it
                    zc = Mathf.Max(col[up], col[lo]);
                }
            }
            if (zc == float.MinValue) foreach (var p in q) if (Mathf.Abs(p.x - side) < .004f && Mathf.Abs(p.y - ys) < .004f && p.z < zSlit + .01f && p.z > zc) zc = p.z;
            if (zc == float.MinValue) zc = zSlit - .004f;
            var at = new Vector3(side, ys, zc - Tuck);
            float yaw = YawOut * Mathf.Deg2Rad, pitch = PitchDown * Mathf.Deg2Rad;
            var dirF = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            Vector3 H(Vector3 a) => r * a.x + u * a.y + f * a.z;
            var dir = H(dirF).normalized;
            transform.localPosition = H(at);
            transform.localRotation = Quaternion.LookRotation(dir, u);
            float unit = Mathf.Abs(head.lossyScale.x) > 1e-6f ? Mathf.Abs(look.transform.lossyScale.x) / Mathf.Abs(head.lossyScale.x) : 1;
            // FINGER HOLD 12-04: her cigar is a little smaller, in proportion to her hands (held between her fingers the full 41 mm cigar fanned
            // them ~42 degrees and the skin between them folded; his ~33 is clean). Every size below (lips, tuck) follows the socket's scale.
            transform.localScale = Vector3.one * unit * (look.female ? FemaleSize : 1f);
            // the nostrils: under the nose tip, either side, a little back
            noseL = H(new Vector3(-.0075f, yn - .009f, zn - .011f)); noseR = H(new Vector3(.0075f, yn - .009f, zn - .011f));
            FitReport = $"{(look.female ? "Female" : "Male")} cigar fit: lips found={found} eye=({e.x:0.000},{e.y:0.000},{e.z:0.000}) noseTip y={yn - e.y:+0.000;-0.000} z={zn - e.z:+0.000;-0.000}" +
                        $" upperLip={(upper >= 0 ? (Y(upper) - e.y).ToString("+0.000;-0.000") : "-")} lowerLip={(lower >= 0 ? (Y(lower) - e.y).ToString("+0.000;-0.000") : "-")} slit y={ysMid - e.y:+0.000;-0.000} z={zSlit - e.z:+0.000;-0.000} entry crease y={ys - e.y:+0.000;-0.000}" +
                        $" entry x={side:0.000} lipSurface z={zc - e.z:+0.000;-0.000} cap {Tuck * 1000:0} mm behind it (relative to the eye centre, face frame, metres); socket head-local={transform.localPosition.ToString("F4")} unit={unit:0.###}";
            Debug.Log("[HeroCigar] " + FitReport);
            return true;
        }

        // ---------------------------------------------------------------- the lips round it
        static readonly Dictionary<(Mesh src, string key), Mesh> lipped = new Dictionary<(Mesh, string), Mesh>();
        static readonly Dictionary<Mesh, Mesh> lipSource = new Dictionary<Mesh, Mesh>();
        Mesh lastLipped, lastSource;

        void LateUpdate() => KeepLips();

        /// The body shows the lipped copy of whatever mesh it has now (another system may have swapped it since).
        /// ADNAN 11-29 ("it goes invisible ... the clothes are going invisible that can't happen"): the lips are a BLEND SHAPE ("CigarLips") on
        /// this hero's copy of the body mesh, made once when the cigar goes on; taking the cigar out of the mouth and putting it back only turns
        /// its weight down and up. Swapping the whole body mesh at each take-out made the character LOD (HeroLod) re-adopt every part of the
        /// hero (body and clothes hidden for frames while it rebuilt). The weight eases over a fifth of a second (the lips close round it).
        public void KeepLips()
        {
            var body = look ? look.body : null; if (!body || !head) return;
            var cur = body.sharedMesh; if (!cur) return;
            if (cur != lastLipped)
            {
                if (cur.name.Contains(LipsTag)) lastLipped = cur;   // ours, or derived from ours by a cover (it keeps the blend shape)
                else { var m = Lips(cur); if (!m) return; lastSource = cur; lastLipped = m; body.sharedMesh = m; cur = m; }
            }
            int idx = cur.GetBlendShapeIndex(LipsShape);
            if (idx < 0) return;
            float want = LipsClosed ? 100f : 0f;
            lipsWeight = Mathf.MoveTowards(lipsWeight, want, Time.unscaledDeltaTime * 100f / .2f);
            if (Mathf.Abs(body.GetBlendShapeWeight(idx) - lipsWeight) > .01f) body.SetBlendShapeWeight(idx, lipsWeight);
        }
        public const string LipsShape = "CigarLips";
        float lipsWeight = 100f;

        Mesh Lips(Mesh src)
        {
            var body = look.body;
            int hi = System.Array.IndexOf(body.bones, head);
            if (!src.isReadable || hi < 0 || hi >= src.bindposes.Length) return null;
            string key = (look.female ? "F" : "M") + transform.localPosition.ToString("F4") + transform.localRotation.ToString("F4") + hi;
            if (lipped.TryGetValue((src, key), out var cached) && cached) return cached;
            if (lipped.Count > 12) { var dead = new List<(Mesh, string)>(); foreach (var kv in lipped) if (!kv.Key.src || !kv.Value) dead.Add(kv.Key); foreach (var k in dead) lipped.Remove(k); }

            Matrix4x4 toHead = src.bindposes[hi], fromHead = toHead.inverse;
            float unit = transform.localScale.x;
            Vector3 a = transform.localPosition, d = (transform.localRotation * Vector3.forward).normalized, up = transform.localRotation * Vector3.up;
            float band = PuckerBand * unit;
            // where the lip surface is along the cigar (the cap is Tuck behind it, measured straight back; the cigar is tilted)
            float tLip = Tuck / Mathf.Max(.5f, Mathf.Cos(YawOut * Mathf.Deg2Rad) * Mathf.Cos(PitchDown * Mathf.Deg2Rad)) * unit;
            float t0 = -.012f * unit, t1 = -.002f * unit, t2 = tLip + .002f * unit, t3 = tLip + .016f * unit;
            var orig = src.vertices; var verts = (Vector3[])orig.Clone(); var norms0 = src.normals; var norms = norms0 != null ? (Vector3[])norms0.Clone() : null; bool hasN = norms != null && norms.Length == verts.Length;
            int pushed = 0, drawn = 0; float deepest = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                var p = toHead.MultiplyPoint3x4(verts[i]);
                var rel = p - a; float t = Vector3.Dot(rel, d);
                if (t < t0 || t > t3) continue;
                var rv = rel - d * t; float rr = rv.magnitude;
                float rs = (RadiusAt(Mathf.Clamp(t / unit, 0, Length)) + LipGap) * unit;   // the tapered bite end: the lips close on the radius where they meet it
                if (rs <= LipGap * unit + 1e-5f || rr > rs + band) continue;
                float wt = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(t0, t1, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(t2, t3, t)));
                if (wt <= 0) continue;
                var dirR = rr > 1e-6f ? rv / rr : up;
                float r2, nb;
                if (rr < rs) { r2 = Mathf.Lerp(rr, rs, wt); nb = .85f * wt; pushed++; deepest = Mathf.Max(deepest, rs - rr); }
                else { float k = 1 - (rr - rs) / band; k = k * k * (3 - 2 * k); r2 = rs + (rr - rs) * (1 - PuckerPull * k * wt); nb = .35f * k * wt; drawn++; }
                verts[i] = fromHead.MultiplyPoint3x4(a + d * t + dirR * r2);
                if (hasN)
                {
                    var nh = toHead.MultiplyVector(norms[i]).normalized;
                    nh = Vector3.Slerp(nh, dirR, nb);
                    norms[i] = fromHead.MultiplyVector(nh).normalized;
                }
            }
            var m = Instantiate(src); m.name = src.name + LipsTag; m.hideFlags = HideFlags.DontSave;
            // the lips as a blend shape (deltas from the plain mesh), so taking the cigar out only changes a weight
            var dv = new Vector3[verts.Length]; var dn = hasN ? new Vector3[verts.Length] : null;
            for (int i = 0; i < verts.Length; i++) { dv[i] = verts[i] - orig[i]; if (hasN) dn[i] = norms[i] - norms0[i]; }
            if (m.GetBlendShapeIndex(LipsShape) < 0) m.AddBlendShapeFrame(LipsShape, 100f, dv, dn, null);
            m.RecalculateBounds();
            lipped[(src, key)] = m; lipSource[m] = src;
            LipsReport = $"{(look.female ? "Female" : "Male")} lips: {pushed} vertices moved onto the cigar (deepest {deepest * 1000:0.0} mm inside it), {drawn} drawn in round it";
            Debug.Log("[HeroCigar] " + LipsReport);
            return m;
        }

        // ---------------------------------------------------------------- the prop
        void BuildProp()
        {
            int layer = gameObject.layer;
            var go = new GameObject("Cigar"); go.layer = layer; go.transform.SetParent(transform, false); prop = go.transform;
            go.AddComponent<MeshFilter>().sharedMesh = SharedMesh();
            var mr = go.AddComponent<MeshRenderer>();
            wrapperMat = look.AccessoryMetal("Cigar wrapper (hero)", Color.white); Surface(wrapperMat, Wrapper(), .30f, .35f, .10f);
            bandMat = look.AccessoryMetal("Cigar band (hero)", Color.white); Surface(bandMat, Band(), .62f, 1.1f, .45f);
            ashMat = look.AccessoryMetal("Cigar ash (hero)", Color.white); Surface(ashMat, Ash(), .05f, .15f, .02f);
            emberMat = new Material(GolfArcade.Game.ShotEffects.ParticleMaterial()) { name = "Cigar ember", mainTexture = Texture2D.whiteTexture };
            mr.sharedMaterials = new[] { wrapperMat, bandMat, ashMat, emberMat };
            var body = look.body;
            mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = body.receiveShadows;
            mr.lightProbeUsage = body.lightProbeUsage; mr.reflectionProbeUsage = body.reflectionProbeUsage;
            mr.renderingLayerMask = body.renderingLayerMask | HeroRimLight.Layer;
            renderers.Add(mr);
            tip = new GameObject("Ember").transform; tip.gameObject.layer = layer; tip.SetParent(prop, false);
            tip.localPosition = new Vector3(0, 0, Length - AshLen - EmberLen * .5f);
            foot = new GameObject("Ash foot").transform; foot.gameObject.layer = layer; foot.SetParent(prop, false);
            foot.localPosition = new Vector3(0, 0, Length + .002f);
        }

        static void Surface(Material m, Texture2D tex, float smooth, float spec, float env)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_SpecularStrength")) m.SetFloat("_SpecularStrength", spec);
            if (m.HasProperty("_EnvironmentStrength")) m.SetFloat("_EnvironmentStrength", env);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", .15f);
            if (m.HasProperty("_Saturation")) m.SetFloat("_Saturation", 1f);
            m.SetColor("_BaseColor", Color.white);
        }

        // ---------------------------------------------------------------- smoke
        static readonly Color SideStream = new Color(.80f, .84f, .92f), SideStreamWarm = new Color(.90f, .90f, .93f), Exhaled = new Color(.95f, .94f, .92f);
        static readonly Vector3 ExhaleAim = new Vector3(-48, -40, 0), ExhaleFrom = new Vector3(-.013f, .001f, .012f);   // socket-local: undoes the 7 deg down / 14 deg out, then forward, a touch up, away from the cigar

        void BuildSmoke()
        {
            int layer = gameObject.layer;
            var particle = GolfArcade.Game.ShotEffects.ParticleMaterial();
            puffMat = new Material(particle) { name = "Cigar puff", mainTexture = PuffAtlas() };
            plumeMat = new Material(particle) { name = "Cigar plume", mainTexture = PlumeTexture() };
            dotMat = new Material(particle) { name = "Cigar dot", mainTexture = GolfArcade.Game.ShotEffects.Soft() };
            glowMat = new Material(particle) { name = "Cigar glow", mainTexture = GolfArcade.Game.ShotEffects.Soft() };

            // 1. THE WISP (the sheet: "start at the ember, let the wisp rise, drift away from the face, and fade"): one soft, continuous plume. Many small
            // overlapping soft puffs follow nearly the same path (low-frequency, slowly scrolling curl noise), so they read as a single stream that
            // widens, S-curves and thins out; a slow drift along the cigar's heading carries it away from the face (set each frame in Update).
            wisp = NewSystem("Cigar wisp", foot, plumeMat, layer, 200);
            var m = wisp.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.1f); m.startSpeed = new ParticleSystem.MinMaxCurve(.003f, .008f);
            m.startSize = new ParticleSystem.MinMaxCurve(.013f, .019f); m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(.88f, .89f, .93f), new Color(.96f, .96f, .97f));
            var em = wisp.emission; em.rateOverTime = 60;
            var sh = wisp.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = .004f;
            var vel = wisp.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = Zero(); vel.z = Zero(); vel.y = new ParticleSystem.MinMaxCurve(.13f, AnimationCurve.EaseInOut(0, .45f, 1, 1));
            var nz = wisp.noise; nz.enabled = true; nz.separateAxes = false;
            nz.strength = new ParticleSystem.MinMaxCurve(.08f, new AnimationCurve(new Keyframe(0, .05f), new Keyframe(.3f, .5f), new Keyframe(1, 1)));
            nz.frequency = .7f; nz.scrollSpeed = .12f; nz.octaveCount = 2; nz.octaveMultiplier = .4f; nz.octaveScale = 2.4f; nz.quality = ParticleSystemNoiseQuality.Medium; nz.damping = true;
            var sz = wisp.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .8f), new Keyframe(.3f, 1.9f), new Keyframe(1, 4.4f)));
            var rot = wisp.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-.4f, .4f);
            var col = wisp.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 0f), (.04f, .34f), (.35f, .24f), (.75f, .08f), (1f, 0f) });

            // 2. billows: the soft volume round the filament (shaded puffs, cool blue-grey side-stream smoke)
            billow = NewSystem("Cigar billow", foot, puffMat, layer, 20);
            m = billow.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(3.0f, 4.4f); m.startSpeed = new ParticleSystem.MinMaxCurve(.005f, .015f);
            m.startSize = new ParticleSystem.MinMaxCurve(.025f, .04f); m.startRotation = new ParticleSystem.MinMaxCurve(-.3f, .3f);
            m.startColor = new ParticleSystem.MinMaxGradient(SideStream, SideStreamWarm);
            em = billow.emission; em.rateOverTime = 3;
            sh = billow.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = .007f;
            vel = billow.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-.008f, .008f); vel.z = new ParticleSystem.MinMaxCurve(-.008f, .008f); vel.y = new ParticleSystem.MinMaxCurve(.06f, .10f);
            nz = billow.noise; nz.enabled = true; nz.strength = .05f; nz.frequency = 1.3f; nz.scrollSpeed = .35f; nz.octaveCount = 1; nz.quality = ParticleSystemNoiseQuality.Low; nz.damping = true;
            sz = billow.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.4f, 3.6f), new Keyframe(1, 7.5f)));
            rot = billow.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-.15f, .15f);
            col = billow.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 0f), (.15f, .10f), (.55f, .06f), (1f, 0f) });
            Atlas(billow);

            // 3. the exhale out of the lips: warm white cloud in waves, slowed by the air, then rising
            exhale = NewSystem("Cigar exhale", transform, puffMat, layer, 44);
            m = exhale.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.3f); m.startSpeed = new ParticleSystem.MinMaxCurve(.28f, .46f);
            m.startSize = new ParticleSystem.MinMaxCurve(.03f, .05f); m.startRotation = new ParticleSystem.MinMaxCurve(-.35f, .35f);
            m.startColor = new ParticleSystem.MinMaxGradient(Exhaled, new Color(.86f, .87f, .90f));
            em = exhale.emission; em.rateOverTime = 0;
            sh = exhale.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 13; sh.radius = .004f;
            sh.rotation = ExhaleAim; sh.position = ExhaleFrom;   // just in front of the lips, on the other side from the cigar
            var lim = exhale.limitVelocityOverLifetime; lim.enabled = true; lim.limit = .03f; lim.dampen = .16f;
            vel = exhale.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = Zero(); vel.z = Zero(); vel.y = new ParticleSystem.MinMaxCurve(.16f, AnimationCurve.EaseInOut(0, .2f, 1, 1));
            nz = exhale.noise; nz.enabled = true; nz.strength = new ParticleSystem.MinMaxCurve(.07f, AnimationCurve.EaseInOut(0, .2f, 1, 1)); nz.frequency = 1.5f; nz.scrollSpeed = .5f;
            nz.octaveCount = 1; nz.quality = ParticleSystemNoiseQuality.Low; nz.damping = true;
            sz = exhale.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .8f), new Keyframe(.2f, 2.6f), new Keyframe(1, 6.5f)));
            rot = exhale.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-.25f, .25f);
            col = exhale.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 0f), (.05f, .42f), (.3f, .22f), (.65f, .07f), (1f, 0f) });
            // (11-29: a white haze drifting across the chest read as the shirt and the arm going see-through; the cloud rises away from the body)
            Atlas(exhale);

            // 4. the nose: two thin streams down and forward on every other exhale (emitted at the nostrils by Update)
            nose = NewSystem("Cigar nose", transform, puffMat, layer, 24);
            m = nose.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.2f); m.startSpeed = 0;
            m.startSize = new ParticleSystem.MinMaxCurve(.010f, .016f); m.startRotation = new ParticleSystem.MinMaxCurve(-.3f, .3f);
            m.startColor = new ParticleSystem.MinMaxGradient(Exhaled, new Color(.88f, .89f, .92f));
            em = nose.emission; em.rateOverTime = 0; sh = nose.shape; sh.enabled = false;
            lim = nose.limitVelocityOverLifetime; lim.enabled = true; lim.limit = .02f; lim.dampen = .2f;
            vel = nose.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = Zero(); vel.z = Zero(); vel.y = new ParticleSystem.MinMaxCurve(.08f, AnimationCurve.EaseInOut(0, 0, 1, 1));
            nz = nose.noise; nz.enabled = true; nz.strength = .04f; nz.frequency = 2f; nz.octaveCount = 1; nz.quality = ParticleSystemNoiseQuality.Low; nz.damping = true;
            sz = nose.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .7f), new Keyframe(.3f, 2.4f), new Keyframe(1, 5.5f)));
            col = nose.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 0f), (.08f, .34f), (.4f, .15f), (1f, 0f) });
            Atlas(nose);

            // 5. the ring: a loop of soft dots that drifts out from the lips and widens (no noise, so it keeps its shape)
            ring = NewSystem("Cigar ring", transform, dotMat, layer, 48);
            m = ring.main; m.startLifetime = 2.6f; m.startSpeed = 0; m.startSize = .013f; m.startColor = Exhaled;
            em = ring.emission; em.rateOverTime = 0; sh = ring.shape; sh.enabled = false;
            lim = ring.limitVelocityOverLifetime; lim.enabled = true; lim.limit = .05f; lim.dampen = .06f;
            vel = ring.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = Zero(); vel.z = Zero(); vel.y = new ParticleSystem.MinMaxCurve(.03f, AnimationCurve.EaseInOut(0, 0, 1, 1));
            sz = ring.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 2.6f));
            col = ring.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 0f), (.06f, .62f), (.5f, .38f), (1f, 0f) });

            // 6. ash flecks off the foot, and 7. sparks off the burn line on a hard draw
            ash = NewSystem("Cigar ash fall", foot, dotMat, layer, 12);
            m = ash.main; m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.5f); m.startSpeed = new ParticleSystem.MinMaxCurve(.01f, .03f);
            m.startSize = new ParticleSystem.MinMaxCurve(.0025f, .005f); m.gravityModifier = .45f;
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(.38f, .37f, .36f), new Color(.74f, .73f, .71f));
            em = ash.emission; em.rateOverTime = 0;
            sh = ash.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = .009f;
            col = ash.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 1f), (.8f, 1f), (1f, 0f) });

            sparks = NewSystem("Cigar sparks", tip, dotMat, layer, 10);
            m = sparks.main; m.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .6f); m.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .11f);
            m.startSize = new ParticleSystem.MinMaxCurve(.0025f, .0045f); m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .78f, .3f), new Color(1f, .45f, .12f));
            m.gravityModifier = -.05f;
            em = sparks.emission; em.rateOverTime = 0;
            sh = sparks.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = Radius * .95f; sh.radiusThickness = 0;
            col = sparks.colorOverLifetime; col.enabled = true; col.color = Alpha(new[] { (0f, 1f), (.6f, .9f), (1f, 0f) });

            // 8. the warm halo round the burn line (one camera-facing sprite that stays; brightness and size follow the ember)
            glow = NewSystem("Cigar glow", tip, glowMat, layer, 1);
            var gm = glow.main; gm.simulationSpace = ParticleSystemSimulationSpace.Local; gm.loop = false;
            gm.startLifetime = 1e6f; gm.startSpeed = 0; gm.startSize = .075f; gm.startColor = Color.white;
            var ge = glow.emission; ge.rateOverTime = 0;
            var gs = glow.shape; gs.enabled = false;
            glow.GetComponent<ParticleSystemRenderer>().sortingFudge = -2;

            foreach (var ps in Systems()) ps.Play();
            glow.Emit(new ParticleSystem.EmitParams { position = Vector3.zero, startSize = .075f, startLifetime = 1e6f, startColor = Color.white, applyShapeToPosition = false }, 1);
            UpdateEmber(.9f, 0);
        }

        /// A zero curve (every axis of a velocity module has to be in the same mode as the curved one, or Unity ignores the module).
        static ParticleSystem.MinMaxCurve Zero() => new ParticleSystem.MinMaxCurve(0f, AnimationCurve.Constant(0, 1, 0));

        IEnumerable<ParticleSystem> Systems() { foreach (var ps in new[] { wisp, billow, exhale, nose, ring, ash, sparks, glow }) if (ps) yield return ps; }

        static ParticleSystem NewSystem(string name, Transform parent, Material mat, int layer, int max)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.maxParticles = max; main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.gravityModifier = 0;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (mat) r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance; r.minParticleSize = 0; r.maxParticleSize = 2;
            return ps;
        }

        /// One of the four shaded puffs per particle (kept upright: the light is baked from above).
        static void Atlas(ParticleSystem ps)
        {
            var sheet = ps.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f / 4f);
        }

        static Gradient Alpha((float t, float a)[] keys)
        {
            var g = new Gradient();
            var ak = new GradientAlphaKey[keys.Length]; for (int i = 0; i < keys.Length; i++) ak[i] = new GradientAlphaKey(keys[i].a, keys[i].t);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(.9f, .9f, .93f), 1) }, ak);
            return g;
        }

        // ---------------------------------------------------------------- the smoking cycle
        void Update()
        {
            float t = Time.unscaledTime, since = t - phaseAt;
            float draw = 0, exhaleK = 0;
            switch (phase)
            {
                case Phase.Idle:
                    if (!Directed && Lit > .99f && t >= nextDraw) { phase = Phase.Draw; phaseAt = t; cycle++; noseThisTime = cycle % 2 == 0; }
                    break;
                case Phase.Draw:
                    draw = Mathf.SmoothStep(0, 1, since / DrawTime);
                    if (shown && sparks && Lit > .6f && Random.value < Time.unscaledDeltaTime * 2.2f * draw) sparks.Emit(1);
                    if (since >= DrawTime) { phase = Phase.Hold; phaseAt = t; }
                    break;
                case Phase.Hold:
                    draw = 1 - Mathf.SmoothStep(0, 1, since / HoldTime) * .5f;
                    if (since >= HoldTime) { phase = Phase.Exhale; phaseAt = t; exhaleWave = 0; ringDone = false; }
                    break;
                case Phase.Exhale:
                    exhaleK = 1 - Mathf.Clamp01(since / 1.2f);
                    draw = .5f * exhaleK;
                    // three waves out of the lips; the nose streams alongside on every other cycle
                    while (exhaleWave < WaveAt.Length && since >= WaveAt[exhaleWave]) { if (shown && exhale) exhale.Emit(WaveCount[exhaleWave]); if (noseThisTime) Nose(exhaleWave == 0 ? 4 : 2); exhaleWave++; }
                    if (!ringDone && cycle % 3 == 0 && since >= 1.0f) { ringDone = true; if (shown) Ring(); }
                    if (since >= (cycle % 3 == 0 ? 1.4f : .9f))
                    {
                        phase = Phase.Idle; phaseAt = t; nextDraw = t + Random.Range(DrawGap.x, DrawGap.y);
                        if (shown && ash && Random.value < .6f) ash.Emit(Random.Range(2, 5));
                    }
                    break;
            }
            float flicker = .82f + .09f * Mathf.Sin(t * 2.3f) + .05f * Mathf.Sin(t * 7.9f + 1.3f) + .05f * Mathf.PerlinNoise(t * 3.1f, .37f);
            UpdateEmber(Mathf.Lerp(flicker, 1.6f, draw), draw);
            if (Lit < .999f)
            {   // not lit (yet): the end is dark, the glow grows in with it
                if (emberMat) emberMat.color = Color.Lerp(new Color(.16f, .08f, .06f, 1), emberMat.color, Mathf.SmoothStep(0, 1, Lit));
                if (glowMat) { var g = glowMat.color; g.a *= Lit; glowMat.color = g; }
            }
            // the tip smokes harder while it burns hot; the stray fleck of ash between draws
            if (wisp)
            {
                var e = wisp.emission; e.rateOverTime = shown ? Mathf.Lerp(60, 95, draw) * Lit : 0;
                // drift away from the face: along the cigar's heading, flat, ramping in as the wisp rises
                var h = transform.forward; h.y = 0; h = h.sqrMagnitude > 1e-6f ? h.normalized * .035f : Vector3.zero;
                if ((h - wispDrift).sqrMagnitude > 1e-6f)
                {
                    wispDrift = h; var v = wisp.velocityOverLifetime; var ramp = AnimationCurve.EaseInOut(0, 0, 1, 1);
                    v.x = new ParticleSystem.MinMaxCurve(h.x, ramp); v.z = new ParticleSystem.MinMaxCurve(h.z, ramp);
                }
            }
            if (billow) { var e = billow.emission; e.rateOverTime = shown ? Mathf.Lerp(3, 8, draw) * Lit : 0; }
            if (shown && ash && phase == Phase.Idle && Random.value < Time.unscaledDeltaTime * .08f) ash.Emit(1);
        }

        void Nose(int n)
        {
            if (!shown || !nose || !head) return;
            var hero = look.transform; var fwd = hero.forward; var down = -hero.up;
            for (int k = 0; k < 2; k++)
            {
                var p = head.TransformPoint(k == 0 ? noseL : noseR);
                var side = k == 0 ? -hero.right : hero.right;
                for (int i = 0; i < n; i++)
                    nose.Emit(new ParticleSystem.EmitParams
                    {
                        position = p + Random.insideUnitSphere * .002f,
                        velocity = (fwd * .8f + down * .45f + side * .3f).normalized * Random.Range(.12f, .19f) + Random.insideUnitSphere * .02f,
                        applyShapeToPosition = false,
                    }, 1);
            }
        }

        void Ring()
        {
            if (!ring) return;
            var dir = transform.rotation * Quaternion.Euler(ExhaleAim) * Vector3.forward;
            var a = Vector3.Cross(dir, Vector3.up); if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(dir, Vector3.right); a.Normalize();
            var b = Vector3.Cross(dir, a).normalized;
            var centre = transform.TransformPoint(ExhaleFrom) + dir * .012f;
            const int N = 22; const float R0 = .0065f;
            for (int i = 0; i < N; i++)
            {
                float ang = i / (float)N * Mathf.PI * 2; var radial = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                ring.Emit(new ParticleSystem.EmitParams
                {
                    position = centre + radial * R0, velocity = dir * .24f + radial * .045f,
                    startSize = .012f + Random.Range(-.002f, .002f), applyShapeToPosition = false,
                }, 1);
            }
        }

        void UpdateEmber(float k, float draw)
        {
            k = Mathf.Max(0, k);
            // a hot red-orange burn line, going orange-yellow on a draw
            if (emberMat) emberMat.color = new Color(1f, Mathf.Clamp01(.20f + .30f * Mathf.Max(0, k - .75f)), Mathf.Clamp01(.04f + .18f * Mathf.Max(0, k - 1.1f)), 1);
            if (glowMat) glowMat.color = new Color(1f, .36f + .14f * Mathf.Max(0, k - 1f), .10f, Mathf.Clamp01(.42f + .45f * (k - .8f)));
            if (glow && glow.particleCount > 0)
            {
                glow.GetParticles(glowOne);
                glowOne[0].startSize = Mathf.Lerp(.068f, .115f, draw); glow.SetParticles(glowOne, 1);
            }
        }

        /// Shown / hidden with its slot (renderers off, emission stops; the smoke in the air finishes on its own; the lips stay shaped while it is on).
        public void SetShown(bool on)
        {
            shown = on;
            foreach (var r in renderers) if (r) r.enabled = on;
            foreach (var ps in Systems()) ps.GetComponent<ParticleSystemRenderer>().enabled = on;
        }

        public IEnumerable<Renderer> AllRenderers()
        {
            foreach (var r in renderers) if (r) yield return r;
            foreach (var ps in Systems()) yield return ps.GetComponent<ParticleSystemRenderer>();
        }

        /// wrapper / band / ash come from MatchHeroLook.AccessoryMetal and are owned (and freed) by the hero; the unlit ones are ours.
        /// Taking the cigar off gives the body its plain lips back.
        void OnDestroy()
        {
            if (look) { var s = look.GetComponent<HeroSmoking>(); if (s && s.cigar == this) Kill(s); }
            foreach (var m in new[] { emberMat, puffMat, plumeMat, dotMat, glowMat }) Kill(m);
            if (look && look.body && lastLipped && look.body.sharedMesh == lastLipped && lastSource) look.body.sharedMesh = lastSource;
        }
        static void Kill(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        // ---------------------------------------------------------------- the mesh (shared by every hero)
        /// The lathe along +Z, z = 0 the bite end (in the lips), z = Length the ash. Submeshes: 0 wrapper, 1 band, 2 ash, 3 ember. Rings are doubled at
        /// every material change so each part keeps a crisp edge and its own UVs (u round, v along that part). The wrapper's last ring, the ember and
        /// the ash's first ring follow the same ragged burn line (Ragged); the ash is lumpy (Lumps).
        public static Mesh SharedMesh()
        {
            if (mesh) return mesh;
            var prof = new List<(float z, float r, int sub, float v, bool ragged, bool lumpy)>();
            void Ring(float z, float r, int sub, float v, bool ragged = false, bool lumpy = false) => prof.Add((z, r, sub, v, ragged, lumpy));
            float bodyEnd = BodyEnd;
            // the bite end: dome, then the taper
            for (int i = 0; i <= 5; i++) { float a = i / 5f * Mathf.PI * .5f; float z = TipR * (1 - Mathf.Cos(a)); Ring(z, RadiusAt(Mathf.Max(z, 1e-5f)), 0, z / Length); }
            for (int i = 1; i <= 10; i++) { float z = TipR + (TaperLen - TipR) * i / 10f; Ring(z, RadiusAt(z), 0, z / Length); }
            for (float z = TaperLen + .0015f; z < BandFrom - .0005f; z += .0015f) Ring(z, RadiusAt(z), 0, z / Length);
            // the band, raised .6 mm with softened edges
            Ring(BandFrom, RadiusAt(BandFrom), 0, BandFrom / Length);
            Ring(BandFrom, RadiusAt(BandFrom) + .0004f, 1, 0);
            Ring(BandFrom + .0007f, RadiusAt(BandFrom) + .0006f, 1, .04f);
            Ring(BandTo - .0007f, RadiusAt(BandTo) + .0006f, 1, .96f);
            Ring(BandTo, RadiusAt(BandTo) + .0004f, 1, 1);
            Ring(BandTo, RadiusAt(BandTo), 0, BandTo / Length);
            for (float z = BandTo + .008f; z < bodyEnd - .005f; z += .008f) Ring(z, RadiusAt(z), 0, z / Length);
            Ring(bodyEnd - .005f, RadiusAt(bodyEnd), 0, (bodyEnd - .005f) / Length, true);
            Ring(bodyEnd, RadiusAt(bodyEnd) * 1.004f, 0, bodyEnd / Length, true);           // the charred lip of the wrapper, a touch flared
            // the burn line: a thin glowing ring just inside the wrapper edge
            Ring(bodyEnd, RadiusAt(bodyEnd) * 1.0f, 3, 0, true);   // meets the wrapper's charred lip, no slit between them
            Ring(bodyEnd + EmberLen, RadiusAt(bodyEnd) * .955f, 3, 1, true);
            // ash: a lumpy column, then a lumpy dome to the middle
            float ash0 = bodyEnd + EmberLen, ashR = RadiusAt(bodyEnd) * .95f, dome = .0036f * Scale;
            Ring(ash0, ashR, 2, 0, true, true);
            Ring(ash0 + (AshLen - dome) * .45f, ashR * 1.01f, 2, .3f, false, true);
            Ring(Length - dome, ashR * .985f, 2, .6f, false, true);
            for (int i = 1; i <= 5; i++) { float a = i / 5f * Mathf.PI * .5f; Ring(Length - dome + dome * Mathf.Sin(a), ashR * .985f * Mathf.Cos(a), 2, .6f + .4f * i / 5f, false, true); }

            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var subs = new List<int>[4];
            for (int s = 0; s < 4; s++) subs[s] = new List<int>();
            for (int i = 0; i < prof.Count; i++)
            {
                var (z, r, sub, v, ragged, lumpy) = prof[i];
                int ringStart = verts.Count;
                for (int k = 0; k <= Segments; k++)
                {
                    float a = (k % Segments) / (float)Segments * Mathf.PI * 2;
                    float rr = lumpy && r > 0 ? r * Lumps(a, z) : r;
                    float zz = ragged ? z - Ragged(a) : z;
                    verts.Add(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, zz));
                    uvs.Add(new Vector2(k / (float)Segments, v));
                }
                if (i == 0) continue;
                if (prof[i - 1].sub != sub) continue;   // a material change: the doubled ring starts a new strip
                int a0 = ringStart - (Segments + 1), b0 = ringStart;
                for (int k = 0; k < Segments; k++)
                {
                    // wound so the outside faces out (+radial) with the lathe running along +Z
                    subs[sub].Add(a0 + k); subs[sub].Add(a0 + k + 1); subs[sub].Add(b0 + k);
                    subs[sub].Add(a0 + k + 1); subs[sub].Add(b0 + k + 1); subs[sub].Add(b0 + k);
                }
            }
            mesh = new Mesh { name = "Cigar (code-built)" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs);
            var white = new Color32[verts.Count]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            mesh.SetColors(white);   // the ember's unlit shader multiplies by vertex colour (a mesh without colours reads black on some GPUs)
            mesh.subMeshCount = 4;
            for (int s = 0; s < 4; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.DontSave;
            return mesh;
        }

        // ---------------------------------------------------------------- textures (painted in code, once)
        static float Noise(float x, float y) => Mathf.PerlinNoise(x, y);

        /// The wrapper leaf: warm caramel with soft mottling, faint pale veins across the leaf, a fine spiral seam; the lit end scorched to black
        /// along a ragged line; the bite end a shade darker where the lips hold it.
        static Texture2D Wrapper()
        {
            if (wrapperTex) return wrapperTex;
            const int W = 128, H = 256; var px = new Color32[W * H];
            var baseC = new Color(.66f, .40f, .24f); var dark = new Color(.50f, .29f, .16f); var vein = new Color(.78f, .55f, .36f);
            var scorch = new Color(.34f, .16f, .08f); var charC = new Color(.10f, .07f, .06f);
            const float turns = 2.6f;
            float vLip = (Tuck + .003f) / Length, vEnd = BodyEnd / Length, vChar = CharLen / Length;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (float)H;
                    float m = Noise(u * 6 + 3.1f, v * 12) * .6f + Noise(u * 19, v * 37 + 7) * .4f;
                    var c = Color.Lerp(dark, baseC, .5f + .5f * m);
                    float sp = Mathf.Repeat(u + v * turns, 1), dSeam = Mathf.Min(sp, 1 - sp);
                    if (dSeam < .008f) c = Color.Lerp(c, dark * .85f, 1 - dSeam / .008f);
                    float vv = Mathf.Repeat((u - v * 1.2f) * 6 + .12f * Mathf.Sin(v * 36), 1), dv = Mathf.Min(vv, 1 - vv);
                    if (dv < .025f) c = Color.Lerp(c, vein, .4f * (1 - dv / .025f) * (.5f + .5f * Noise(u * 9, v * 9)));
                    c *= Mathf.Lerp(.82f, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(vLip - .03f, vLip + .02f, v)));   // held in the lips
                    // the lit end: a scorched band then char, along a ragged line (u wraps cleanly: the noise runs round a circle)
                    float ang = u * Mathf.PI * 2, wob = Noise(Mathf.Cos(ang) * 1.4f + 5, Mathf.Sin(ang) * 1.4f + 5);
                    float charEdge = vEnd - vChar * (.35f + .55f * wob), scorchEdge = charEdge - vChar * .55f;
                    if (v > scorchEdge) c = Color.Lerp(c, scorch, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(scorchEdge, charEdge, v)) * .85f);
                    if (v > charEdge) c = Color.Lerp(c, charC, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(charEdge, charEdge + .012f, v)));
                    c.a = 1;
                    px[y * W + x] = c;
                }
            wrapperTex = Bake(px, W, H, TextureWrapMode.Repeat, TextureWrapMode.Clamp, "Cigar wrapper");
            return wrapperTex;
        }

        /// The band: deep red, a double gold rule along each edge, and on top the gold emblem: a diamond outline round a gold eye with a red pupil.
        static Texture2D Band()
        {
            if (bandTex) return bandTex;
            const int W = 512, H = 128; var px = new Color32[W * H];
            Color red = new Color(.55f, .08f, .10f), redDeep = new Color(.42f, .05f, .07f), gold = new Color(.95f, .76f, .36f), goldDark = new Color(.72f, .52f, .20f);
            // band size: about 75 mm round, 17 mm tall; the emblem about 18 x 9 mm
            const float ew = 9f / 75f, eh = 4.5f / 17f;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + .5f) / H, u = (x + .5f) / W;
                    var c = Color.Lerp(redDeep, red, .6f + .4f * Noise(u * 40, v * 8));
                    if ((v > .05f && v < .09f) || (v > .91f && v < .95f) || (v > .12f && v < .135f) || (v > .865f && v < .88f)) c = Color.Lerp(goldDark, gold, .5f + .5f * Mathf.Sin(u * 300));
                    float du = Mathf.Repeat(u - .25f + .5f, 1) - .5f, dvv = v - .5f;
                    float d = Mathf.Abs(du) / ew + Mathf.Abs(dvv) / eh;
                    if (d < 1f && d > .80f) c = gold;
                    else if (d <= .80f)
                    {
                        c = redDeep;
                        float lu = du / (ew * .62f);
                        bool lens = Mathf.Abs(lu) < 1 && Mathf.Abs(dvv) < eh * .38f * (1 - lu * lu);
                        if (lens) c = gold;
                        float pu = du / (ew * .15f), pv = dvv / (eh * .26f);
                        if (pu * pu + pv * pv < 1) c = red * .9f;
                    }
                    px[y * W + x] = c;
                }
            bandTex = Bake(px, W, H, TextureWrapMode.Repeat, TextureWrapMode.Clamp, "Cigar band");
            return bandTex;
        }

        /// Ash: pale grey, darker at the burn line, mottled, with dark cracks running round the column and out across the end.
        static Texture2D Ash()
        {
            if (ashTex) return ashTex;
            const int W = 128, H = 64; var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (float)H;
                    float g = .66f + .14f * Noise(u * 14, v * 9) - .06f * Noise(u * 40, v * 30);
                    g = Mathf.Lerp(g * .5f, g, Mathf.SmoothStep(0, .25f, v));                          // darker by the ember
                    float ang = u * Mathf.PI * 2;
                    float crack = Mathf.Abs(Mathf.Sin(v * 26 + Noise(Mathf.Cos(ang) * 2 + 3, Mathf.Sin(ang) * 2 + 3) * 6));   // rings round the column
                    if (v < .6f && crack < .08f) g *= .72f;
                    float radial = Mathf.Abs(Mathf.Sin(ang * 4.5f + Noise(v * 6, 2) * 3));                              // cracks across the end
                    if (v > .62f && radial < .07f) g *= .66f;
                    px[y * W + x] = new Color(g, g * .985f, g * .96f);
                }
            ashTex = Bake(px, W, H, TextureWrapMode.Repeat, TextureWrapMode.Clamp, "Cigar ash");
            return ashTex;
        }

        static Texture2D plumeTex;
        /// The plume's puff: a very soft round falloff with fine wispy breakup inside (many overlap into one continuous stream), lit a touch from above.
        static Texture2D PlumeTexture()
        {
            if (plumeTex) return plumeTex;
            const int N = 64; var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + .5f) / N * 2 - 1, dy = (y + .5f) / N * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float fall = Mathf.Pow(Mathf.Clamp01(1 - d), 1.7f);
                    float fbm = Noise(dx * 2.2f + 7, dy * 2.2f + 7) * .55f + Noise(dx * 5 + 3, dy * 5 + 3) * .3f + Noise(dx * 11, dy * 11) * .15f;
                    float a = fall * (.45f + .7f * fbm);
                    float lit = .86f + .14f * Mathf.Clamp(dy, -1, 1);
                    px[y * N + x] = new Color(lit, lit, Mathf.Min(1, lit + .02f), Mathf.Clamp01(a));
                }
            plumeTex = Bake(px, N, N, TextureWrapMode.Clamp, TextureWrapMode.Clamp, "Cigar plume");
            return plumeTex;
        }

        /// Four lumpy puffs (2x2), each a cluster of soft lobes with light baked in from above (lit tops, cooler shaded undersides, a brighter rim
        /// where the cloud thins): the smoke reads as volume.
        static Texture2D PuffAtlas()
        {
            if (puffTex) return puffTex;
            const int N = 256, C = 128; var px = new Color32[N * N];
            var light = new Vector3(.25f, .85f, .45f).normalized;
            var rnd = new System.Random(1129);
            for (int cell = 0; cell < 4; cell++)
            {
                int cx = (cell % 2) * C, cy = (cell / 2) * C;
                int lobes = 5 + cell; var lc = new Vector2[lobes]; var ls = new float[lobes]; var la = new float[lobes];
                for (int i = 0; i < lobes; i++)
                {
                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2, dist = i == 0 ? 0 : .08f + .14f * (float)rnd.NextDouble();
                    lc[i] = new Vector2(.5f + Mathf.Cos(ang) * dist, .5f + Mathf.Sin(ang) * dist * .85f);
                    ls[i] = i == 0 ? .16f : .07f + .05f * (float)rnd.NextDouble();
                    la[i] = i == 0 ? 1f : .55f + .35f * (float)rnd.NextDouble();
                }
                // density: a smooth sum of soft lobes (no hard lobe outlines), with gentle large-scale breakup
                float D(float x, float y)
                {
                    float h = 0;
                    for (int i = 0; i < lobes; i++) { float dx = x - lc[i].x, dy = y - lc[i].y; h += la[i] * Mathf.Exp(-(dx * dx + dy * dy) / (2 * ls[i] * ls[i])); }
                    return h * (.8f + .35f * Noise(x * 4.5f + cell * 3, y * 4.5f));
                }
                for (int y = 0; y < C; y++)
                    for (int x = 0; x < C; x++)
                    {
                        float fx = (x + .5f) / C, fy = (y + .5f) / C;
                        float edge = Mathf.Min(Mathf.Min(fx, 1 - fx), Mathf.Min(fy, 1 - fy));
                        float h = D(fx, fy), e = 2f / C;
                        float hx = D(fx + e, fy) - D(fx - e, fy), hy = D(fx, fy + e) - D(fx, fy - e);
                        var n = new Vector3(-hx * 2.2f, -hy * 2.2f, 1).normalized;
                        float lit = Mathf.Clamp01(Vector3.Dot(n, light) * .6f + .5f);
                        float alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.06f, .95f, h)) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((edge - .015f) / .08f));
                        // thin edges catch a little light; the dense core is a touch cooler (self-shadow)
                        float thin = 1 - Mathf.Clamp01(h / .6f);
                        var c = Color.Lerp(new Color(.70f, .72f, .78f), Color.white, lit);
                        c = Color.Lerp(c, Color.white, thin * .25f);
                        c.a = alpha;
                        px[(cy + y) * N + cx + x] = c;
                    }
            }
            puffTex = Bake(px, N, N, TextureWrapMode.Clamp, TextureWrapMode.Clamp, "Cigar puff atlas");
            return puffTex;
        }

        static Texture2D Bake(Color32[] px, int w, int h, TextureWrapMode wu, TextureWrapMode wv, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapModeU = wu, wrapModeV = wv, filterMode = FilterMode.Trilinear, anisoLevel = 2, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, false);
            return t;
        }
    }
}
