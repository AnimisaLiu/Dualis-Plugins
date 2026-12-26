using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Lanxi
{
    internal enum Act
    {
        Idle,
        Blink,
        Talk,
        Happy,
        Eat,
        Glance,
        Drag,
        Sleep,
        Pout,
        Flip,
        PokeGlass,
        Yawn,
        Groove
    }

    internal sealed class Particle
    {
        internal int Kind; // 0=heart, 1=sparkle, 2=crumb, 3=zzz, 4=dust, 5=note, 6=ripple, 7=pokeTag
        internal float X;
        internal float Y;
        internal float Vx;
        internal float Vy;
        internal float Life;
        internal float MaxLife;
        internal float Scale;
        internal string Text;
    }

    internal sealed partial class SpriteRig : IDisposable
    {
        readonly Dictionary<string, Bitmap> sprites = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        readonly List<Bitmap> walkFrames = new List<Bitmap>();
        readonly List<Bitmap> pokeFrames = new List<Bitmap>();
        Bitmap portrait;
        readonly List<Particle> particles = new List<Particle>();
        readonly Random rng = new Random();

        float elapsed;
        float blinkTimer;
        float blinkLeft;
        bool doubleBlink;

        // Spring-damped procedural kinematics
        float scaleX = 1f;
        float scaleY = 1f;
        float velSX;
        float velSY;
        float angle;
        float targetAngle;
        float offsetY;
        float dropVelY;

        // Smooth facing flip (+1 right, -1 left) & cursor gaze tracking
        float facingX = 1f;
        float targetFacing = 1f;
        float velFacing;

        float gazeX;
        float gazeY;
        float targetGazeX;
        float targetGazeY;

        // Autonomous locomotion, stretch, voice sync & PokeGlass zoom
        bool walking;
        float walkPhase;
        float walkBlend;
        float prevStepSin;
        float stretchAmt;
        bool voiceSpeaking;
        float voiceTimer;
        float pokeZoom;
        float pokePunch;
        float sleepyLevel;
        bool musicGrooving;
        float musicTimer;

        // Smooth 90ms expression crossfade
        string activeKey = "idle_normal";
        string prevKey = "idle_normal";
        float crossfadeT = 1f;

        bool puppetLegsLoaded;

        internal bool AssetsLoaded { get; private set; }
        internal bool PuppetLoaded { get { return puppetLegsLoaded; } }
        internal int WalkFrameCount { get { return walkFrames.Count; } }
        internal int PokeFrameCount { get { return pokeFrames.Count; } }
        internal bool HasV3Extras { get { return sprites.ContainsKey("yawn_sleepy") && sprites.ContainsKey("edge_peek"); } }
        internal bool FacingRight { get { return targetFacing >= 0f; } }

        internal SpriteRig(string pluginDir)
        {
            try { LoadAssets(Path.Combine(pluginDir, "assets")); }
            catch { Dispose(); throw; }
            ResetBlink();
        }

        void LoadAssets(string assetsDir)
        {
            string[] names = new[]
            {
                "idle_normal", "idle_blink", "happy_pat", "talk_wave",
                "eat_rice", "peek_screen", "drag_lift", "sleep_nap",
                "play_pout", "edge_tail", "yawn_sleepy", "edge_peek",
                "puppet_leg_l", "puppet_leg_r",
                "puppet_body_idle", "puppet_body_blink", "puppet_body_talk", "puppet_body_happy"
            };

            int baseLoaded = 0;
            for (int i = 0; i < names.Length; i++)
            {
                string key = names[i];
                Bitmap bmp = TryLoadFastBitmap(Path.Combine(assetsDir, key + ".png"));
                if (bmp != null)
                {
                    sprites[key] = bmp;
                    if (i < 10) baseLoaded++;
                }
            }

            // Optional drop-in multi-frame animation sheets (walk_0..walk_7, poke_glass_0..poke_glass_3)
            for (int i = 0; i < 8; i++)
            {
                Bitmap wf = TryLoadFastBitmap(Path.Combine(assetsDir, string.Format("walk_{0}.png", i)));
                if (wf == null) break;
                walkFrames.Add(wf);
            }
            for (int i = 0; i < 4; i++)
            {
                Bitmap pf = TryLoadFastBitmap(Path.Combine(assetsDir, string.Format("poke_glass_{0}.png", i)));
                if (pf == null) break;
                pokeFrames.Add(pf);
            }

            AssetsLoaded = baseLoaded >= 8;
            puppetLegsLoaded = sprites.ContainsKey("puppet_leg_l") && sprites.ContainsKey("puppet_leg_r") && sprites.ContainsKey("puppet_body_idle");

            Bitmap baseBmp;
            if (sprites.TryGetValue("idle_normal", out baseBmp) && baseBmp != null)
            {
                portrait = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(portrait))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawImage(baseBmp, new Rectangle(0, 0, 96, 96), new Rectangle(112, 68, 294, 294), GraphicsUnit.Pixel);
                }
            }
        }

        static Bitmap TryLoadFastBitmap(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                using (var raw = new Bitmap(ms))
                {
                    var fast = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                    try
                    {
                        using (var g = Graphics.FromImage(fast))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                        }
                        return fast;
                    }
                    catch { fast.Dispose(); throw; }
                }
            }
            catch { return null; }
        }

        void ResetBlink()
        {
            blinkTimer = 2.6f + (float)rng.NextDouble() * 3.4f;
            doubleBlink = rng.NextDouble() < 0.25;
        }

        internal void Impulse(float sx, float sy, float bounceY)
        {
            scaleX = sx;
            scaleY = sy;
            if (bounceY != 0f)
            {
                offsetY = bounceY;
                dropVelY = 0f;
            }
        }

        internal void SetFacing(bool right)
        {
            float want = right ? 1f : -1f;
            if (Math.Abs(want - targetFacing) > 0.1f)
            {
                targetFacing = want;
                if (!walking && offsetY == 0f)
                    Impulse(0.94f, 1.06f, -4.0f);
            }
        }

        internal void SetGaze(float gx, float gy)
        {
            targetGazeX = Math.Max(-1f, Math.Min(1f, gx));
            targetGazeY = Math.Max(-1f, Math.Min(1f, gy));
        }

        internal void SetWalkMotion(bool isWalking, float phase)
        {
            walking = isWalking;
            walkPhase = phase;
        }

        internal void SetStretch(float amount)
        {
            stretchAmt = Math.Max(0f, Math.Min(1f, amount));
        }

        internal void SetVoiceTalking(bool speaking)
        {
            voiceSpeaking = speaking;
        }

        internal void SetPokeGlass(float zoom, float tapPunch)
        {
            pokeZoom = Math.Max(0f, Math.Min(1f, zoom));
            pokePunch = Math.Max(0f, Math.Min(1f, tapPunch));
        }

        internal void SetSleepy(float level)
        {
            sleepyLevel = Math.Max(0f, Math.Min(1f, level));
        }

        internal void SetMusicGroove(bool grooving)
        {
            musicGrooving = grooving;
        }

        internal void SetDragTilt(float vx, float vy)
        {
            float clamped = Math.Max(-22f, Math.Min(22f, vx * 1.15f + vy * 0.15f));
            targetAngle = clamped;
        }

        internal void SpawnTag(string text, float cx, float cy)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (particles.Count > 44) particles.RemoveAt(0);
            particles.Add(new Particle
            {
                Kind = 7,
                X = cx,
                Y = cy,
                Vx = 0f,
                Vy = -18f,
                Life = 0f,
                MaxLife = 1.25f,
                Scale = 1f,
                Text = text
            });
        }

        internal void SpawnBurst(int kind, int count, float cx, float cy)
        {
            for (int i = 0; i < count; i++)
            {
                if (particles.Count > 44) particles.RemoveAt(0);
                float spd = 18f + (float)rng.NextDouble() * 32f;
                float a = -1.57f + ((float)rng.NextDouble() - 0.5f) * 1.8f;
                float vx = (float)Math.Cos(a) * spd;
                float vy = kind == 2 ? -Math.Abs((float)Math.Sin(a) * spd) : -Math.Abs((float)Math.Sin(a) * spd) - 16f;
                float maxLife = kind == 3 ? 1.9f : (kind == 4 ? 0.55f : (kind == 6 ? 0.72f : 0.95f + (float)rng.NextDouble() * 0.45f));
                string tag = null;
                if (kind == 4)
                {
                    vx = (targetFacing >= 0 ? -1f : 1f) * (15f + (float)rng.NextDouble() * 14f);
                    vy = -8f - (float)rng.NextDouble() * 10f;
                }
                else if (kind == 6)
                {
                    vx = 0f;
                    vy = 0f;
                }
                else if (kind == 7)
                {
                    vx = (float)((rng.NextDouble() - 0.5) * 14.0);
                    vy = -22f;
                    maxLife = 0.85f;
                    tag = rng.NextDouble() < 0.5 ? "戳~" : "咚!";
                }

                particles.Add(new Particle
                {
                    Kind = kind,
                    X = cx + (kind == 6 || kind == 7 ? 0f : ((float)rng.NextDouble() - 0.5f) * (kind == 4 ? 14f : 42f)),
                    Y = cy + (kind == 6 || kind == 7 ? 0f : ((float)rng.NextDouble() - 0.5f) * (kind == 4 ? 6f : 18f)),
                    Vx = vx,
                    Vy = vy,
                    Life = 0f,
                    MaxLife = maxLife,
                    Scale = 0.7f + (float)rng.NextDouble() * 0.45f,
                    Text = tag
                });
            }
        }

        internal void Update(float dt, Act act, float actElapsed)
        {
            elapsed += dt;

            if (act == Act.Idle || act == Act.Talk || act == Act.PokeGlass)
            {
                if (blinkLeft > 0f)
                {
                    blinkLeft -= dt;
                    if (blinkLeft <= 0f && doubleBlink)
                    {
                        doubleBlink = false;
                        blinkTimer = 0.11f;
                    }
                }
                else
                {
                    blinkTimer -= dt;
                    if (blinkTimer <= 0f)
                    {
                        blinkLeft = 0.13f;
                        if (!doubleBlink) ResetBlink();
                    }
                }
            }
            else
            {
                blinkLeft = 0f;
            }

            string resolved = ResolveSpriteKey(act);
            if (resolved != activeKey)
            {
                bool instant = (resolved == "idle_blink" && activeKey == "idle_normal") || (resolved == "idle_normal" && activeKey == "idle_blink");
                prevKey = activeKey;
                activeKey = resolved;
                crossfadeT = instant ? 1f : 0f;
            }
            if (crossfadeT < 1f)
                crossfadeT = Math.Min(1f, crossfadeT + dt / 0.09f);

            // Spring-damper facing flip
            float fForce = (targetFacing - facingX) * 290f - velFacing * 21f;
            velFacing += fForce * dt;
            facingX += velFacing * dt;
            if (Math.Abs(targetFacing - facingX) < 0.005f && Math.Abs(velFacing) < 0.02f)
            {
                facingX = targetFacing;
                velFacing = 0f;
            }

            float gLerp = Math.Min(1f, dt * 11f);
            gazeX += (targetGazeX - gazeX) * gLerp;
            gazeY += (targetGazeY - gazeY) * gLerp;

            float targetWalk = walking ? 1f : 0f;
            walkBlend += (targetWalk - walkBlend) * Math.Min(1f, dt * 12f);

            if (walking && walkBlend > 0.35f)
            {
                float sVal = (float)Math.Sin(walkPhase);
                if ((prevStepSin >= 0f && sVal < 0f) || (prevStepSin <= 0f && sVal > 0f))
                {
                    if (rng.NextDouble() < 0.85)
                        SpawnBurst(4, 1, targetFacing >= 0 ? 108f : 148f, 236f);
                }
                prevStepSin = sVal;
            }

            if (voiceSpeaking)
            {
                voiceTimer -= dt;
                if (voiceTimer <= 0f)
                {
                    voiceTimer = 0.50f + (float)rng.NextDouble() * 0.35f;
                    SpawnBurst(5, 1, targetFacing >= 0 ? 174f : 82f, 76f);
                }
            }
            else if (musicGrooving && !walking)
            {
                musicTimer -= dt;
                if (musicTimer <= 0f)
                {
                    musicTimer = 1.4f + (float)rng.NextDouble() * 1.1f;
                    SpawnBurst(5, 1, targetFacing >= 0 ? 168f : 88f, 68f);
                }
            }

            float stiffness = 190f;
            float damping = 16f;
            float ax = (1f - scaleX) * stiffness - velSX * damping;
            float ay = (1f - scaleY) * stiffness - velSY * damping;
            velSX += ax * dt;
            velSY += ay * dt;
            scaleX += velSX * dt;
            scaleY += velSY * dt;

            if (Math.Abs(offsetY) > 0.05f || Math.Abs(dropVelY) > 0.1f)
            {
                float fy = -offsetY * 220f - dropVelY * 14f;
                dropVelY += fy * dt;
                offsetY += dropVelY * dt;
            }
            else
            {
                offsetY = 0f;
                dropVelY = 0f;
            }

            if (act != Act.Drag)
            {
                float gazeTilt = (targetFacing >= 0 ? 1f : -1f) * gazeY * -4.8f + gazeX * 6.8f;
                if (walkBlend > 0.05f)
                    targetAngle = (float)Math.Cos(walkPhase) * 4.8f * walkBlend;
                else if (act == Act.PokeGlass)
                    targetAngle = (float)Math.Sin(elapsed * 4.5f) * 3.5f + gazeTilt * 0.45f;
                else if (act == Act.Glance)
                    targetAngle = (float)Math.Sin(elapsed * 3.1f) * 3.8f + gazeTilt * 0.4f;
                else if (act == Act.Talk || voiceSpeaking)
                    targetAngle = (float)Math.Sin(elapsed * 6.0f) * 2.8f + gazeTilt * 0.55f;
                else if (act == Act.Pout)
                    targetAngle = (float)Math.Sin(actElapsed * 22f) * Math.Max(0f, 1f - actElapsed * 0.9f) * 5.5f;
                else if (act == Act.Eat)
                    targetAngle = (float)Math.Sin(elapsed * 7.5f) * 2.2f + gazeTilt * 0.35f;
                else if (act == Act.Yawn)
                    targetAngle = (float)Math.Sin(elapsed * 1.8f) * 2.0f - 2.0f;
                else if (act == Act.Groove || musicGrooving)
                    targetAngle = (float)Math.Sin(elapsed * 5.2f) * 4.5f + gazeTilt * 0.45f;
                else if (act == Act.Sleep)
                    targetAngle = 0f;
                else if (sleepyLevel > 0.35f)
                    targetAngle = (float)Math.Sin(elapsed * 1.0f) * 2.8f + gazeTilt * 0.6f;
                else
                    targetAngle = (float)Math.Sin(elapsed * 1.4f) * 0.9f + gazeTilt;
            }
            angle += (targetAngle - angle) * Math.Min(1f, dt * 14f);

            if (act == Act.Sleep && rng.NextDouble() < dt * 1.1f)
                SpawnZzz(targetFacing >= 0 ? 168f : 88f, 78f);
            else if (act == Act.Happy && actElapsed < 1.1f && rng.NextDouble() < dt * 4.5f)
                SpawnBurst(0, 1, 128f, 68f);

            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                if (p.Kind == 2) p.Vy += 95f * dt;
            }
        }

        void SpawnZzz(float x, float y)
        {
            if (particles.Count > 44) particles.RemoveAt(0);
            particles.Add(new Particle
            {
                Kind = 3,
                X = x + ((float)rng.NextDouble() - 0.5f) * 14f,
                Y = y,
                Vx = 10f + (float)rng.NextDouble() * 8f,
                Vy = -20f - (float)rng.NextDouble() * 8f,
                Life = 0f,
                MaxLife = 1.85f,
                Scale = 0.85f + (float)rng.NextDouble() * 0.35f
            });
        }

        string ResolveSpriteKey(Act act)
        {
            switch (act)
            {
                case Act.Blink: return "idle_blink";
                case Act.Talk: return "talk_wave";
                case Act.Happy: return "happy_pat";
                case Act.Eat: return "eat_rice";
                case Act.Glance: return "peek_screen";
                case Act.Drag: return "drag_lift";
                case Act.Sleep: return "sleep_nap";
                case Act.Pout: return "play_pout";
                case Act.Flip: return "happy_pat";
                case Act.PokeGlass: return pokePunch > 0.2f ? "talk_wave" : "peek_screen";
                case Act.Yawn: return sprites.ContainsKey("yawn_sleepy") ? "yawn_sleepy" : "sleep_nap";
                case Act.Groove: return "happy_pat";
                default:
                    if (voiceSpeaking) return "talk_wave";
                    return blinkLeft > 0f ? "idle_blink" : "idle_normal";
            }
        }

        public void Dispose()
        {
            foreach (var kv in sprites)
            {
                if (kv.Value != null) kv.Value.Dispose();
            }
            sprites.Clear();
            for (int i = 0; i < walkFrames.Count; i++) walkFrames[i].Dispose();
            walkFrames.Clear();
            for (int i = 0; i < pokeFrames.Count; i++) pokeFrames[i].Dispose();
            pokeFrames.Clear();
            if (portrait != null)
            {
                portrait.Dispose();
                portrait = null;
            }
        }
    }
}
