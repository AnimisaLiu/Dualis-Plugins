using System;
using System.Drawing;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed class PetMotion
    {
        enum AutoPhase
        {
            Rest,
            Walk,
            LookAround,
            Stretch,
            PokeGlass
        }

        readonly Random rng = new Random();

        AutoPhase phase = AutoPhase.Rest;
        double phaseTimer = 2.6;
        float targetX;
        float posX;
        float walkPhase;
        int lookSubStep;

        // PokeGlass choreography state
        float pokeElapsed;
        int pokeTapStage;

        // Gravity fall after drag release
        bool falling;
        float fallPosY;
        float fallVelY;
        float floorY;

        // Live cursor gaze cooldown
        float turnCooldown;

        internal bool IsWalking { get { return phase == AutoPhase.Walk; } }
        internal bool IsFalling { get { return falling; } }
        internal bool IsPokingGlass { get { return phase == AutoPhase.PokeGlass; } }

        internal void CancelAutonomous(SpriteRig rig)
        {
            if (phase != AutoPhase.Rest)
                phase = AutoPhase.Rest;
            phaseTimer = 4.5 + rng.NextDouble() * 3.5;
            lookSubStep = 0;
            pokeElapsed = 0f;
            pokeTapStage = 0;
            rig.SetWalkMotion(false, walkPhase);
            rig.SetStretch(0f);
            rig.SetPokeGlass(0f, 0f);
        }

        internal void StartDrop(int curY, int targetFloorY)
        {
            if (curY >= targetFloorY - 4)
            {
                falling = false;
                return;
            }
            falling = true;
            fallPosY = curY;
            fallVelY = 0f;
            floorY = targetFloorY;
        }

        internal void TriggerWalkNow(Pet pet, SpriteRig rig, float scale, Point location)
        {
            if (falling) return;
            Rectangle area = Screen.FromHandle(pet.Handle).WorkingArea;
            float minX = area.Left + 24f * scale;
            float maxX = Math.Max(minX + 12f, area.Right - pet.Width - 24f * scale);
            float cur = location.X;
            float step = (140f + (float)rng.NextDouble() * 200f) * scale;
            bool goLeft = (cur - minX > maxX - cur);
            float cand = Math.Max(minX, Math.Min(maxX, cur + (goLeft ? -step : step)));
            if (Math.Abs(cand - cur) < 35f * scale) cand = goLeft ? minX : maxX;

            posX = cur;
            targetX = cand;
            phase = AutoPhase.Walk;
            phaseTimer = 8.0;
            rig.SetPokeGlass(0f, 0f);
            rig.SetStretch(0f);
        }

        internal void WalkTowardCursor(Pet pet, SpriteRig rig, float scale, Point location)
        {
            if (falling) return;
            Rectangle area = Screen.FromHandle(pet.Handle).WorkingArea;
            float minX = area.Left + 24f * scale;
            float maxX = Math.Max(minX + 12f, area.Right - pet.Width - 24f * scale);
            float cur = location.X;
            Point cursor = Cursor.Position;
            float desiredCenter = cursor.X + (cur + pet.Width * 0.5f > cursor.X ? 96f : -96f) * scale;
            float cand = Math.Max(minX, Math.Min(maxX, desiredCenter - pet.Width * 0.5f));
            if (Math.Abs(cand - cur) < 28f * scale)
            {
                rig.SetFacing(cursor.X >= cur + pet.Width * 0.5f);
                return;
            }
            posX = cur;
            targetX = cand;
            phase = AutoPhase.Walk;
            phaseTimer = 6.5;
            rig.SetPokeGlass(0f, 0f);
            rig.SetStretch(0f);
        }

        internal void TriggerPokeGlass(Pet pet, SpriteRig rig)
        {
            if (falling) return;
            phase = AutoPhase.PokeGlass;
            pokeElapsed = 0f;
            pokeTapStage = 0;
            phaseTimer = 4.3;
            rig.SetWalkMotion(false, walkPhase);
            rig.SetStretch(0f);
            rig.Impulse(0.95f, 1.06f, -5f);
            Point cur = Cursor.Position;
            rig.SetFacing(cur.X >= pet.Location.X + pet.Width * 0.5f);
        }

        internal void Update(
            float dt,
            Pet pet,
            SpriteRig rig,
            float scale,
            bool walkAllowed,
            bool gazeAllowed,
            bool canActFreely,
            bool canTrackGaze,
            bool hovered,
            float sleepyLevel,
            ref Point location)
        {
            if (turnCooldown > 0f) turnCooldown -= dt;

            // 1. Gravity drop onto taskbar floor
            if (falling)
            {
                fallVelY += 2100f * scale * dt;
                fallPosY += fallVelY * dt;
                if (fallPosY >= floorY)
                {
                    fallPosY = floorY;
                    falling = false;
                    fallVelY = 0f;
                    rig.Impulse(1.16f, 0.84f, 0f);
                    rig.SpawnBurst(4, 3, 128f, 236f);
                    pet.OnMotionPositionChanged(new Point(location.X, (int)Math.Round(fallPosY)));
                }
                location = new Point(location.X, (int)Math.Round(fallPosY));
                rig.SetWalkMotion(false, walkPhase);
                return;
            }

            // 2. Always-on responsive cursor gaze tracking ("转头看我")
            if (gazeAllowed && canTrackGaze)
            {
                Point cur = Cursor.Position;
                float cx = location.X + pet.Width * 0.5f;
                float cy = location.Y + pet.Height * 0.52f;
                float dx = cur.X - cx;
                float dy = cur.Y - cy;
                float maxDist = 660f * scale;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy);

                if (hovered || dist <= maxDist)
                {
                    float gx = Math.Max(-1f, Math.Min(1f, dx / (200f * scale)));
                    float gy = Math.Max(-1f, Math.Min(1f, dy / (200f * scale)));
                    rig.SetGaze(gx, gy);

                    if (phase != AutoPhase.Walk && Math.Abs(dx) > 30f * scale && turnCooldown <= 0f)
                    {
                        bool lookRight = dx >= 0f;
                        if (rig.FacingRight != lookRight)
                        {
                            rig.SetFacing(lookRight);
                            turnCooldown = 0.26f;
                        }
                    }
                }
                else
                {
                    rig.SetGaze(0f, 0f);
                }
            }
            else
            {
                rig.SetGaze(0f, 0f);
            }

            // 3. PokeGlass close-up tap sequence (runs while Act.PokeGlass is active)
            if (phase == AutoPhase.PokeGlass)
            {
                pokeElapsed += dt;
                float zoom = pokeElapsed < 0.45f
                    ? (pokeElapsed / 0.45f)
                    : (pokeElapsed > 3.6f ? Math.Max(0f, (4.25f - pokeElapsed) / 0.65f) : 1f);
                // Smooth cubic ease
                zoom = zoom * zoom * (3f - 2f * zoom);

                float punch = 0f;
                if (pokeElapsed > 0.55f && pokeElapsed < 0.85f) punch = (float)Math.Sin(((pokeElapsed - 0.55f) / 0.30f) * Math.PI);
                else if (pokeElapsed > 1.35f && pokeElapsed < 1.65f) punch = (float)Math.Sin(((pokeElapsed - 1.35f) / 0.30f) * Math.PI);
                else if (pokeElapsed > 2.25f && pokeElapsed < 2.55f) punch = (float)Math.Sin(((pokeElapsed - 2.25f) / 0.30f) * Math.PI);

                rig.SetPokeGlass(zoom, punch);

                float tapX = rig.FacingRight ? 174f : 82f;
                float tapY = 128f;
                if (pokeTapStage == 0 && pokeElapsed >= 0.62f)
                {
                    pokeTapStage = 1;
                    rig.SpawnBurst(6, 1, tapX, tapY);
                    rig.SpawnBurst(1, 2, tapX, tapY);
                    rig.SpawnBurst(7, 1, tapX, tapY - 16f);
                    pet.Say(rng.NextDouble() < 0.5 ? "戳一戳屏幕~ 主人在认真看什么呀？" : "咚咚！隔着屏幕偷戳你一下~");
                }
                else if (pokeTapStage == 1 && pokeElapsed >= 1.42f)
                {
                    pokeTapStage = 2;
                    rig.SpawnBurst(6, 1, tapX, tapY - 8f);
                    rig.SpawnBurst(7, 1, tapX - 6f, tapY - 22f);
                }
                else if (pokeTapStage == 2 && pokeElapsed >= 2.32f)
                {
                    pokeTapStage = 3;
                    rig.SpawnBurst(6, 1, tapX, tapY + 4f);
                    rig.SpawnBurst(0, 2, 128f, 70f);
                }

                if (pokeElapsed >= 4.25f)
                {
                    rig.SetPokeGlass(0f, 0f);
                    rig.Impulse(1.10f, 0.90f, -6f);
                    phase = AutoPhase.Rest;
                    phaseTimer = 5.5 + rng.NextDouble() * 5.0;
                }
                return;
            }

            if (hovered && phase == AutoPhase.Walk)
            {
                CancelAutonomous(rig);
                return;
            }

            if (!canActFreely)
            {
                if (phase != AutoPhase.Rest)
                    CancelAutonomous(rig);
                return;
            }

            // 4. Autonomous stroll / look-around / stretch / self-eat / poke-glass
            phaseTimer -= dt;
            if (phase == AutoPhase.Walk)
            {
                if (!walkAllowed)
                {
                    CancelAutonomous(rig);
                    return;
                }
                float diff = targetX - posX;
                float stopTol = 4f * scale;
                if (Math.Abs(diff) <= stopTol || phaseTimer <= 0)
                {
                    phase = AutoPhase.Rest;
                    phaseTimer = 4.5 + rng.NextDouble() * 5.0;
                    rig.SetWalkMotion(false, walkPhase);
                    rig.Impulse(1.06f, 0.94f, 0f);
                    pet.OnMotionPositionChanged(location);
                    return;
                }

                float dir = diff > 0 ? 1f : -1f;
                rig.SetFacing(dir > 0);
                float sleepMult = 1f - 0.35f * Math.Max(0f, Math.Min(1f, sleepyLevel));
                float spd = Math.Min(74f * scale, Math.Max(28f * scale, Math.Abs(diff) * 1.5f)) * sleepMult;
                posX += dir * spd * dt;
                walkPhase += dt * 9.6f * sleepMult;
                rig.SetWalkMotion(true, walkPhase);
                location = new Point((int)Math.Round(posX), location.Y);
                return;
            }

            if (phase == AutoPhase.LookAround)
            {
                rig.SetWalkMotion(false, walkPhase);
                if (lookSubStep == 0 && phaseTimer < 1.6)
                {
                    lookSubStep = 1;
                    rig.SetFacing(!rig.FacingRight);
                }
                else if (phaseTimer <= 0)
                {
                    phase = AutoPhase.Rest;
                    phaseTimer = 4.5 + rng.NextDouble() * 5.5;
                }
                return;
            }

            if (phase == AutoPhase.Stretch)
            {
                rig.SetWalkMotion(false, walkPhase);
                float p = (float)Math.Max(0.0, Math.Min(1.0, phaseTimer / 1.4));
                rig.SetStretch((float)Math.Sin(Math.PI * p) * 0.85f);
                if (phaseTimer <= 0)
                {
                    rig.SetStretch(0f);
                    phase = AutoPhase.Rest;
                    phaseTimer = 5.0 + rng.NextDouble() * 5.0;
                }
                return;
            }

            rig.SetWalkMotion(false, walkPhase);
            if (phaseTimer <= 0)
            {
                if (pet.State.Fullness <= 45)
                {
                    phaseTimer = 7.5;
                    pet.StartAutoEat();
                    return;
                }

                if (sleepyLevel > 0.55f && rng.NextDouble() < 0.28)
                {
                    phaseTimer = 6.5;
                    pet.TriggerYawn();
                    return;
                }

                double roll = rng.NextDouble();
                if (walkAllowed && roll < 0.48)
                {
                    TriggerWalkNow(pet, rig, scale, location);
                    return;
                }
                if (roll < 0.72 && PresenceMonitor.GetIdleSeconds() < 45)
                {
                    pet.StartPokeGlass();
                    return;
                }
                if (roll < 0.86)
                {
                    phase = AutoPhase.LookAround;
                    phaseTimer = 2.8;
                    lookSubStep = 0;
                    rig.SetFacing(!rig.FacingRight);
                }
                else
                {
                    phase = AutoPhase.Stretch;
                    phaseTimer = 1.4;
                    rig.SpawnBurst(1, 2, 128f, 62f);
                }
            }
        }
    }
}
