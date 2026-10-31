using RWCustom;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 冲撞：预兆后起冲时重新朝向玩家，水平冲向玩家一侧，越过玩家或超时则滑行收招，撞墙反弹并眩晕，冲出台边自由落下；冲撞中打碎玩家放置物。
    internal sealed class Charge : Move
    {
        internal const string Tell = "ChargeTell", Run = "Charge", Skid = "Skid", Stunned = "Stunned";

        private int _dir, _air;
        private float _endX;

        internal Charge(MoveBehavior host, string key = "charge") : base(host, key) { }

        internal override void Begin(Player p)
        {
            Lizard l = Liz;
            _dir = MoveBehavior.Center(p).x >= l.mainBodyChunk.pos.x ? 1 : -1;
            Enter(Tell, Stage.Telegraph, Seconds("telegraph", 0.5f));
            l.room.PlaySound(SoundID.Lizard_Voice_Green_A, l.mainBodyChunk, false, 1.2f, 0.8f);
            l.room.PlaySound(SoundID.Lizard_Prepare_Lunge_Attack_Init, l.mainBodyChunk);
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case Tell: Telegraph(p); break;
                case Run: Active(p); break;
                case Stunned: if (T >= Len) End(Result.Stunned); break;
                case Skid: Slide(); break;
            }
        }

        private void Telegraph(Player p)
        {
            Lizard l = Liz;
            LizardBody.Hold(l, 0.6f);
            LizardBody.Bubble(l);
            LizardBody.Align(l, new Vector2(_dir, 0f), 1.2f);
            foreach (BodyChunk c in l.bodyChunks) c.vel += Custom.RNV() * 1.6f + new Vector2(0f, -1.2f);
            if (l.graphicsModule is LizardGraphics g)
            {
                if (T % 8 == 1) g.WhiteFlicker(5);
                g.head.vel += new Vector2(_dir * 2f, -3f);
                for (int i = 0; i < g.tail.Length; i++) g.tail[i].vel += new Vector2(-_dir * 0.6f, 2.5f + i * 0.4f);
            }
            if (T < Len) return;
            if (p != null && !LizardBody.Facing(l, MoveBehavior.Center(p)))
            {
                Cancel("charge cancelled, the player got behind");
                return;
            }
            if (p != null) _dir = MoveBehavior.Center(p).x >= l.mainBodyChunk.pos.x ? 1 : -1;
            Enter(Run, Stage.Active, Ticks(Num("maxTime", 1.6f)));
            _air = 0;
            _endX = MoveBehavior.Center(p).x + _dir * Num("overshoot", 140f);
            l.room.PlaySound(SoundID.Lizard_Lunge_Attack_Init, l.mainBodyChunk, false, 1.3f, 0.9f);
        }

        private void Active(Player p)
        {
            Lizard l = Liz;
            _air = LizardBody.Grounded(l) ? 0 : _air + 1;
            if (_air > Ticks(1f) || _air > 6 && LizardBody.Grounded(l))
            {
                Enter(Skid, Stage.Recovery, Seconds("recovery", 0.6f));
                return;
            }
            float speed = Num("speed", 13f) * Host.Speed;
            if (_air <= 6) foreach (BodyChunk c in l.bodyChunks) c.vel.x = _dir * speed / (c.index == 0 ? 1f : 1.05f);
            l.JawOpen = 1f;
            Host.ContactHit(p, Key, _dir);
            BodyChunk head = l.bodyChunks[0];
            Vector2 ahead = head.pos + new Vector2(_dir * (head.rad + 8f), 0f);
            // 先打碎前方与身上的放置物，玩家筑的墙挡不住冲撞：
            // 范围从头到撞墙判定的两格（前方格及其上一格）整格，向下到最低一节底部下 12 px
            Host.SmashBody(4f);
            float tx = Mathf.Floor(ahead.x / 20f) * 20f, ty = Mathf.Floor(ahead.y / 20f) * 20f;
            float x0 = Mathf.Min(head.pos.x - 4f, tx), x1 = Mathf.Max(head.pos.x + 4f, tx + 20f);
            float y0 = Mathf.Min(head.pos.y - head.rad, LizardBody.Bottom(l)) - 12f, y1 = Mathf.Max(head.pos.y + head.rad + 24f, ty + 40f);
            Host.Smash(Rect.MinMaxRect(x0, y0, x1 - 0.01f, y1 - 0.01f));
            if (l.room.GetTile(ahead).Solid)
            {
                if (l.room.GetTile(ahead + new Vector2(0f, 20f)).Solid)
                {
                    WallHit(l);
                    return;
                }
                foreach (BodyChunk c in l.bodyChunks) c.vel.y = Mathf.Max(c.vel.y, 5f);
            }
            bool past = _dir > 0 ? head.pos.x > _endX : head.pos.x < _endX;
            if (past || T >= Len) Enter(Skid, Stage.Recovery, Seconds("recovery", 0.6f));
        }

        private void WallHit(Lizard l)
        {
            BodyChunk head = l.bodyChunks[0];
            float bounce = Num("wallBounce", 5f);
            foreach (BodyChunk c in l.bodyChunks) c.vel = new Vector2(-_dir * bounce, bounce * 0.6f);
            int stun = Seconds("stun", 1f);
            Note($"charge hit wall at {l.room.GetTilePosition(head.pos)}");
            l.room.PlaySound(SoundID.Lizard_Heavy_Terrain_Impact, head, false, 1.4f, 0.8f);
            l.room.ScreenMovement(head.pos, new Vector2(_dir * 6f, 0f), 0.5f);
            l.room.AddObject(new ShockWave(head.pos + new Vector2(_dir * head.rad, 0f), 80f, 0.05f, 8));
            Enter(Stunned, Stage.Recovery, stun);
            l.Stun(stun);
        }

        private void Slide()
        {
            Lizard l = Liz;
            foreach (BodyChunk c in l.bodyChunks) c.vel.x *= 0.82f;
            l.JawOpen = Mathf.Max(0f, l.JawOpen - 0.08f);
            if (T < Len) return;
            End(Result.Done);
        }
    }
}
