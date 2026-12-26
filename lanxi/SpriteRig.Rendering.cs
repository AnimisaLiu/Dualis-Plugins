using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Lanxi
{
    internal sealed partial class SpriteRig
    {
        internal void DrawPet(Graphics g, float canvasW, float canvasH, float scale, Act act, float actElapsed)
        {
            float sprSize = 172f * scale;
            float cx = canvasW * 0.5f;
            float footY = canvasH - 12f * scale;

            float walkBob = walkBlend > 0.01f ? (float)Math.Abs(Math.Sin(walkPhase)) * 7.2f * scale * walkBlend : 0f;
            float voiceBob = (voiceSpeaking && act == Act.Idle) ? (float)Math.Abs(Math.Sin(elapsed * 8.5f)) * 2.5f * scale : 0f;
            float grooveBob = (musicGrooving && act == Act.Idle && !walking) ? (float)Math.Abs(Math.Sin(elapsed * 5.2f)) * 3.0f * scale : 0f;
            float gazeShiftX = act == Act.Sleep ? 0f : gazeX * 7.0f * scale;
            float gazeLiftY = act == Act.Sleep ? 0f : gazeY * 3.0f * scale;

            float zoomMult = (act == Act.PokeGlass) ? (1f + 0.34f * pokeZoom + 0.07f * pokePunch) : 1f;
            float glassShiftY = (act == Act.PokeGlass) ? (14f * pokeZoom * scale) : 0f;

            // Ground shadow (fades out gently as she leans right up to the front glass)
            float liftFactor = act == Act.Drag ? 0.55f : act == Act.Flip ? 0.45f : (1f - walkBob / (24f * scale));
            int shAlpha = act == Act.Drag ? 28 : (act == Act.PokeGlass ? (int)(45 * (1f - pokeZoom * 0.65f)) : 52);
            float shW = 90f * scale * Math.Max(0.45f, liftFactor) * zoomMult;
            float shH = 13f * scale * Math.Max(0.45f, liftFactor);
            using (var shadow = new SolidBrush(Color.FromArgb(Math.Max(10, shAlpha), 18, 34, 68)))
                g.FillEllipse(shadow, cx + gazeShiftX * 0.4f - shW * 0.5f, footY - 8f * scale + glassShiftY * 0.4f, shW, shH);

            float procSX = scaleX * (1f - 0.06f * stretchAmt) * zoomMult;
            float procSY = scaleY * (1f + 0.08f * stretchAmt) * zoomMult;
            float dy = offsetY - walkBob - voiceBob - grooveBob + gazeLiftY + glassShiftY;
            float rot = angle;

            if (act == Act.Idle || act == Act.Blink || act == Act.Talk)
            {
                float breath = (float)Math.Sin(elapsed * 2.5f);
                procSY *= 1f + 0.016f * breath;
                procSX *= 1f - 0.008f * breath;
            }
            else if (act == Act.Sleep)
            {
                float breath = (float)Math.Sin(elapsed * 1.4f);
                procSY *= 1f + 0.022f * breath;
                procSX *= 1f - 0.010f * breath;
            }
            else if (act == Act.Eat)
            {
                dy += (float)Math.Abs(Math.Sin(elapsed * 9.5f)) * -3.5f * scale;
            }
            else if (act == Act.Drag)
            {
                dy += (float)Math.Sin(elapsed * 6.5f) * 3.0f * scale;
            }
            else if (act == Act.Flip)
            {
                float p = Math.Min(1f, actElapsed / 0.72f);
                dy -= (float)Math.Sin(Math.PI * p) * 44f * scale;
                rot += (targetFacing >= 0 ? 1f : -1f) * p * 360f;
            }

            float safeFaceX = Math.Abs(facingX) < 0.06f ? (facingX < 0f ? -0.06f : 0.06f) : facingX;

            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float pivotY = (act == Act.Drag || act == Act.Flip) ? (footY - sprSize * 0.45f)
                         : (act == Act.PokeGlass) ? (footY - sprSize * 0.34f)
                         : (footY - 12f * scale);
            g.TranslateTransform(cx + gazeShiftX, pivotY + dy);
            if (Math.Abs(rot) > 0.05f) g.RotateTransform(rot);
            g.ScaleTransform(procSX * safeFaceX, procSY);

            float drawY = (act == Act.Drag || act == Act.Flip) ? -sprSize * 0.55f
                        : (act == Act.PokeGlass) ? (-sprSize * 0.66f)
                        : (-sprSize + 14f * scale);
            var rect = new RectangleF(-sprSize * 0.5f, drawY, sprSize, sprSize);

            // 1. Optional multi-frame hand-drawn PokeGlass frames
            if (act == Act.PokeGlass && pokeFrames.Count > 0)
            {
                int idx = pokePunch > 0.25f ? Math.Min(pokeFrames.Count - 1, 1) : 0;
                g.DrawImage(pokeFrames[idx], rect);
            }
            // 2. Optional multi-frame hand-drawn Walk frames
            else if (walkBlend > 0.15f && walkFrames.Count > 0 && (act == Act.Idle || act == Act.Blink || act == Act.Talk))
            {
                float norm = (walkPhase % (2f * (float)Math.PI));
                if (norm < 0f) norm += 2f * (float)Math.PI;
                int fi = (int)((norm / (2f * (float)Math.PI)) * walkFrames.Count) % walkFrames.Count;
                g.DrawImage(walkFrames[fi], rect);
            }
            // 3. Articulated 2D puppet legs + skirt/torso (true stepping swing with zero sliding look)
            else if (walkBlend > 0.05f && puppetLegsLoaded && (act == Act.Idle || act == Act.Blink || act == Act.Talk))
            {
                DrawArticulatedWalk(g, rect, act, sprSize);
            }
            // 4. Standard single sprite + smooth expression crossfade
            else
            {
                Bitmap currBmp = GetSprite(activeKey);
                if (crossfadeT < 0.99f && prevKey != activeKey)
                {
                    Bitmap prevBmp = GetSprite(prevKey);
                    if (prevBmp != null) DrawAlpha(g, prevBmp, rect, 1f - crossfadeT);
                    if (currBmp != null) DrawAlpha(g, currBmp, rect, crossfadeT);
                }
                else if (currBmp != null)
                {
                    g.DrawImage(currBmp, rect);
                }
            }

            g.Restore(st);
            DrawParticles(g, scale);
        }

        void DrawArticulatedWalk(Graphics g, RectangleF rect, Act act, float sprSize)
        {
            Bitmap legL = GetSprite("puppet_leg_l");
            Bitmap legR = GetSprite("puppet_leg_r");
            string bodyKey = act == Act.Talk || voiceSpeaking ? "puppet_body_talk"
                           : (blinkLeft > 0f ? "puppet_body_blink" : "puppet_body_idle");
            Bitmap body = GetSprite(bodyKey) ?? GetSprite("puppet_body_idle");

            // Hip pivot coords normalized from 512x512 canvas into sprite rect
            float hlx = rect.X + rect.Width * (254f / 512f);
            float hly = rect.Y + rect.Height * (412f / 512f);
            float hrx = rect.X + rect.Width * (308f / 512f);
            float hry = rect.Y + rect.Height * (412f / 512f);

            float angL = (float)(Math.Sin(walkPhase) * 26.0 * walkBlend);
            float angR = (float)(Math.Sin(walkPhase + Math.PI) * 26.0 * walkBlend);
            float liftL = Math.Max(0f, -(float)Math.Cos(walkPhase)) * (sprSize * 0.018f) * walkBlend;
            float liftR = Math.Max(0f, -(float)Math.Cos(walkPhase + Math.PI)) * (sprSize * 0.018f) * walkBlend;

            if (legR != null)
            {
                var stR = g.Save();
                g.TranslateTransform(hrx, hry - liftR);
                g.RotateTransform(angR);
                g.TranslateTransform(-hrx, -hry);
                g.DrawImage(legR, rect);
                g.Restore(stR);
            }

            if (legL != null)
            {
                var stL = g.Save();
                g.TranslateTransform(hlx, hly - liftL);
                g.RotateTransform(angL);
                g.TranslateTransform(-hlx, -hly);
                g.DrawImage(legL, rect);
                g.Restore(stL);
            }

            if (body != null)
            {
                var stB = g.Save();
                float bx = rect.X + rect.Width * 0.52f;
                float by = rect.Y + rect.Height * 0.68f;
                float lean = (float)Math.Cos(walkPhase) * 3.8f * walkBlend;
                g.TranslateTransform(bx, by);
                g.RotateTransform(lean);
                g.TranslateTransform(-bx, -by);
                g.DrawImage(body, rect);
                g.Restore(stB);
            }
        }

        Bitmap GetSprite(string key)
        {
            Bitmap bmp;
            if (!sprites.TryGetValue(key, out bmp) || bmp == null)
                sprites.TryGetValue("idle_normal", out bmp);
            return bmp;
        }

        static void DrawAlpha(Graphics g, Bitmap bmp, RectangleF dst, float alpha)
        {
            float a = Math.Max(0f, Math.Min(1f, alpha));
            if (a <= 0.01f) return;
            var cm = new ColorMatrix { Matrix33 = a };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(bmp,
                    new[] { new PointF(dst.Left, dst.Top), new PointF(dst.Right, dst.Top), new PointF(dst.Left, dst.Bottom) },
                    new RectangleF(0, 0, bmp.Width, bmp.Height),
                    GraphicsUnit.Pixel, ia);
            }
        }

        internal void DrawEdgeTail(Graphics g, float w, float h, bool dockRight, bool hovered, bool alerting, float scale)
        {
            Bitmap peek;
            if (alerting && sprites.TryGetValue("edge_peek", out peek) && peek != null)
            {
                var stp = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float bob = (float)Math.Sin(elapsed * 5.6f) * 3.5f * scale;
                float tilt = (float)Math.Sin(elapsed * 4.2f) * 4.5f;
                if (dockRight)
                {
                    g.TranslateTransform(w, h * 0.5f + bob);
                    g.ScaleTransform(-1f, 1f);
                }
                else
                {
                    g.TranslateTransform(0f, h * 0.5f + bob);
                }
                g.RotateTransform(tilt);
                float psz = 82f * scale;
                g.DrawImage(peek, new RectangleF(-2f * scale, -psz * 0.5f, psz, psz));
                g.Restore(stp);
                return;
            }

            Bitmap tail;
            if (!sprites.TryGetValue("edge_tail", out tail) || tail == null) return;

            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float spd = alerting ? 9.5f : (hovered ? 8.2f : 2.8f);
            float amp = alerting ? 15.0f : (hovered ? 12.5f : 6.5f);
            float wag = (float)Math.Sin(elapsed * spd) * amp;

            if (dockRight)
            {
                g.TranslateTransform(w, h * 0.5f);
                g.ScaleTransform(-1f, 1f);
            }
            else
            {
                g.TranslateTransform(0f, h * 0.5f);
            }

            g.RotateTransform(wag);
            float sz = 78f * scale;
            g.DrawImage(tail, new RectangleF(-4f * scale, -sz * 0.5f, sz, sz));
            g.Restore(st);
        }

        internal void DrawNotifyBadge(Graphics g, float cx, float cy, float scale, int unreadCount)
        {
            if (unreadCount <= 0) return;
            float pulse = 0.5f + 0.5f * (float)Math.Sin(elapsed * 5.2f);
            float haloR = (13f + pulse * 5f) * scale;
            using (var halo = new SolidBrush(Color.FromArgb((int)(90 - pulse * 55), 244, 63, 94)))
                g.FillEllipse(halo, cx - haloR, cy - haloR, haloR * 2f, haloR * 2f);

            float r = 10.5f * scale;
            using (var fill = new SolidBrush(Color.FromArgb(244, 63, 94)))
            using (var rim = new Pen(Color.White, Math.Max(1.5f, 1.8f * scale)))
            {
                g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(rim, cx - r, cy - r, r * 2f, r * 2f);
            }
            string txt = unreadCount > 9 ? "9+" : unreadCount.ToString();
            UI.Text(g, txt, cx - r, cy - r, r * 2f, r * 2f, 11f * scale, Color.White, true, true);
        }

        void DrawParticles(Graphics g, float scale)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i];
                float t = p.Life / p.MaxLife;
                int alpha = (int)Math.Max(0, Math.Min(255, (1f - t * t) * 235));
                if (alpha <= 4) continue;

                float x = p.X * scale;
                float y = p.Y * scale;
                float s = p.Scale * scale;

                if (p.Kind == 0)
                    UI.DrawHeart(g, x, y, 7.5f * s, Color.FromArgb(alpha, 255, 118, 168));
                else if (p.Kind == 1)
                    UI.DrawSparkle(g, x, y, 6.5f * s, Color.FromArgb(alpha, 96, 178, 255));
                else if (p.Kind == 2)
                {
                    using (var br = new SolidBrush(Color.FromArgb(alpha, 248, 232, 196)))
                        g.FillEllipse(br, x - 2f * s, y - 2f * s, 4f * s, 4f * s);
                }
                else if (p.Kind == 3)
                {
                    using (var f = UI.Font(13.5f * s, true))
                    using (var br = new SolidBrush(Color.FromArgb(alpha, 125, 165, 240)))
                        g.DrawString("Z", f, br, x, y);
                }
                else if (p.Kind == 4)
                {
                    float r = (3.5f + t * 5.5f) * s;
                    using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.45f), 203, 213, 225)))
                        g.FillEllipse(br, x - r, y - r * 0.6f, r * 2f, r * 1.2f);
                }
                else if (p.Kind == 5)
                {
                    using (var f = UI.Font(14f * s, true))
                    using (var br = new SolidBrush(Color.FromArgb(alpha, 59, 130, 246)))
                        g.DrawString("♪", f, br, x, y);
                }
                else if (p.Kind == 6)
                {
                    // Expanding translucent screen-glass tap ripple ring
                    float r = (7f + t * 34f) * scale;
                    using (var pen1 = new Pen(Color.FromArgb(alpha, 125, 211, 252), Math.Max(1.4f, 2.2f * scale)))
                        g.DrawEllipse(pen1, x - r, y - r, r * 2f, r * 2f);
                    if (t > 0.15f)
                    {
                        float r2 = (4f + (t - 0.15f) * 24f) * scale;
                        using (var pen2 = new Pen(Color.FromArgb((int)(alpha * 0.7f), 255, 255, 255), Math.Max(1.0f, 1.4f * scale)))
                            g.DrawEllipse(pen2, x - r2, y - r2, r2 * 2f, r2 * 2f);
                    }
                }
                else if (p.Kind == 7 && !string.IsNullOrEmpty(p.Text))
                {
                    using (var f = UI.Font(13f * scale, true))
                    using (var br = new SolidBrush(Color.FromArgb(alpha, 59, 130, 246)))
                        g.DrawString(p.Text, f, br, x, y);
                }
            }
        }

        internal void Portrait(Graphics g, float cx, float cy, float radius)
        {
            if (portrait != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(portrait, cx - radius, cy - radius, radius * 2f, radius * 2f);
                return;
            }
            using (var br = new SolidBrush(UI.Sky))
                g.FillEllipse(br, cx - radius, cy - radius, radius * 2f, radius * 2f);
        }
    }
}
