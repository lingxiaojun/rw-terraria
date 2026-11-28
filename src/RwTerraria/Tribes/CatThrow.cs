using MoreSlugcats;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 部族猫的投掷：出手和投出后每拍的飞行，规划和出手那拍都从这里取
    internal static class CatThrow
    {
        internal const float Gravity = 0.9f, Air = 0.999f, Water = 0.98f, Buoyancy = 0.4f, Rad = 5f, Pad = 5f, ExitSpeed = 30f, Immunity = 0.9f, Lift = 0.45f;

        internal struct Kit
        {
            internal bool Spear, Up, Toss; internal int Skill, Main; internal float Force;

            internal static Kit Of(Player p, bool spear, Spear held = null)
            {
                bool msc = ModManager.MSC, saint = msc && p.SlugCatClass == MoreSlugcatsEnums.SlugcatStatsName.Saint, bug = msc && held != null && held.bugSpear;
                return new Kit
                {
                    Spear = spear, Up = ModManager.MMF && MMF.cfgUpwardsSpearThrow.Value, Skill = p.slugcatStats.throwingSkill,
                    Toss = spear && saint && !bug && !(ModManager.Expedition && p.room.game.rainWorld.ExpeditionMode),
                    Main = System.Array.IndexOf(p.bodyChunks, p.mainBodyChunk),
                    Force = !bug && msc && (saint && !spear || p.gourmandExhausted) ? Mathf.Lerp(0.5f, 0.75f, p.Adrenaline) : Mathf.Lerp(1f, 1.5f, p.Adrenaline)
                };
            }
        }

        internal struct Body
        {
            internal Vector2 Head, Hips, Vel; internal bool Free, Flip, ZeroG, Slide, LongSlide; internal int Face, Y, Roll, RollDir;

            internal static Body Of(Player p) => new Body
            {
                Head = p.bodyChunks[0].pos, Hips = p.bodyChunks[1].pos, Vel = p.mainBodyChunk.vel, Free = p.bodyMode == Player.BodyModeIndex.Default,
                Flip = p.animation == Player.AnimationIndex.Flip, ZeroG = p.bodyMode == Player.BodyModeIndex.ZeroG, Slide = p.animation == Player.AnimationIndex.BellySlide,
                LongSlide = p.longBellySlide, Face = p.flipDirection, Y = p.input[0].y, Roll = p.rollCounter, RollDir = p.rollDirection
            };

            internal static Body Still(Vector2 head, Vector2 hips, int face) => new Body { Head = head, Hips = hips, Face = face };
        }

        internal struct Shot { internal IntVector2 Dir; internal Vector2 Pos, From, Vel; internal float Exit, Lift; internal int Frames; }

        // 圣徒的矛是抛不是投，为 null
        internal static Shot? Start(Room room, Kit k, Body b, int x)
        {
            if (k.Toss) return null;
            int face = !b.Free && Mathf.Abs(b.Head.x - b.Hips.x) >= 15f ? (int)Mathf.Sign(b.Head.x - b.Hips.x) : x != 0 ? x : b.Face;
            var dir = new IntVector2(face, 0);
            if (b.Flip && (k.Up ? b.Y != 0 : b.Y < 0) && x == 0) dir = new IntVector2(0, k.Up ? b.Y : -1);
            if (k.Up && b.ZeroG) dir = b.Y != 0 ? new IntVector2(0, b.Y) : new IntVector2(face, 0);
            Vector2 main = k.Main == 0 ? b.Head : b.Hips, d = dir.ToVector2(), pos = b.Head + d * 10f + new Vector2(0f, 4f);
            if (room.GetTile(pos).Solid) pos = main;
            Vector2 vel = dir.x != 0 ? new Vector2(b.Vel.x * 0.2f + dir.x * 40f * k.Force, b.Vel.y * 0.5f + (k.Spear ? 1.5f : 3f)) : new Vector2(b.Vel.x * 0.5f, dir.y * 40f * k.Force);
            int frames = -1;
            if (k.Spear)
            {
                if (k.Skill == 0) { vel.x *= 0.77f; frames = 18; }
                else if (k.Up && dir.y == 1 && !b.ZeroG) vel.y *= 0.87f;
                else if (k.Skill == 2) vel.x *= 1.2f;
            }
            if (b.Slide && b.Roll > 8 && b.Roll < 15)
            {
                if (dir.x == b.RollDir && k.Skill > 0) { vel.x += dir.x * 15f; vel.y -= 5f; }
                else if (dir.x == -b.RollDir && !b.LongSlide) vel.y += k.Spear ? 3f : 5f;
            }
            return new Shot { Dir = dir, Pos = pos, From = main - d * 10f, Vel = vel, Exit = k.Force >= 1f ? ExitSpeed : Mathf.Min(ExitSpeed, k.Force * 20f), Lift = k.Spear ? Lift : 0f, Frames = frames };
        }

        internal static void Step(Room room, ref Vector2 pos, ref Vector2 vel, float lift)
        {
            vel.y -= Gravity * room.gravity;
            if (room.water && room.PointSubmerged(new Vector2(pos.x, pos.y - Rad)))
            {
                float sub = Mathf.InverseLerp(pos.y - Rad, pos.y + Rad, room.FloatWaterLevel(pos));
                if (room.waterInverted) sub = 1f - sub;
                if (vel.x > vel.y * 5f && Mathf.Abs(vel.x) > 10f && vel.y < 0f && sub < 0.5f) { vel.y *= -0.5f; vel.x *= 0.75f; }
                else
                {
                    vel.y += Buoyancy * room.gravity * sub;
                    vel *= Mathf.Lerp(Air, Mathf.Lerp(Water * Immunity, Water, Mathf.Pow(1f / Mathf.Max(1f, vel.magnitude - 10f), 0.5f)), sub);
                }
            }
            else vel *= Air;
            pos += vel;
            vel.y += lift;
        }
    }
}
