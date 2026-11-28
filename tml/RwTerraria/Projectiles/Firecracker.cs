using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Buffs;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;

namespace RwTerraria.Projectiles
{
    // 鞭炮草照雨世界 FirecrackerPlant 模拟。
    public class FirecrackerPlantThrown() : Thrown<FirecrackerPlant>(false)
    {
        private sealed class Part
        {
            internal Vector2 Pos, LastPos, Vel;
            internal float Rad;

            internal void Update()
            {
                LastPos = Pos;
                Pos += Vel;
                Vel *= Wet(Pos) ? 0.7f : 0.95f;
                if (!RwSim.Solid(Pos)) return;
                if (RwSim.Solid(new Vector2(Pos.X, LastPos.Y)))
                {
                    Pos.X = LastPos.X;
                    Vel.X = 0f;
                }
                if (RwSim.Solid(new Vector2(LastPos.X, Pos.Y)))
                {
                    Pos.Y = LastPos.Y;
                    Vel.Y = 0f;
                }
            }
        }

        private const float Gravity = 0.9f, Bounce = 0.4f, Buoyancy = 0.4f;
        protected override int Burst => 600;
        protected override bool ShownWhileBursting => true;

        private Vector2 _body, _bodyVel;
        private Part[] _stalk, _lumps;
        private int[] _conn;
        private Vector2[] _dirs;
        private float[] _detailRot;
        private bool[] _popped;
        private int _fuse;
        private bool _lit;

        private Part NewPart()
        {
            var p = new Part { Pos = _body + RwSim.RNV() * Main.rand.NextFloat() };
            p.LastPos = p.Pos;
            return p;
        }

        private void Init()
        {
            _body = RwSim.ToRw(Projectile.Center);
            _stalk = new Part[8];
            for (int i = 0; i < _stalk.Length; i++) _stalk[i] = NewPart();
            int n = Main.rand.Next(6, 13);
            _lumps = new Part[n];
            _conn = new int[n];
            _dirs = new Vector2[n];
            _detailRot = new float[n];
            _popped = new bool[n];
            float side = Main.rand.NextBool() ? -1f : 1f;
            for (int j = 0; j < n; j++)
            {
                _conn[j] = j / 2;
                _dirs[j] = RwSim.Norm(new Vector2(j % 2 == 0 ? -side : side, 0f) + RwSim.RNV() * 0.5f);
                _detailRot[j] = Main.rand.NextFloat() * 360f;
                _lumps[j] = NewPart();
                _lumps[j].Rad = RwSim.LerpMap(n, 6f, 12f, 1.6f, 1.2f) + MathHelper.Lerp(0.75f, 1.25f, Main.rand.NextFloat()) * j * RwSim.LerpMap(n, 6f, 12f, 0.4f, 0.1f, 0.8f) * (j == n - 1 ? 0.5f : 1f);
            }
        }

        protected override void Tick()
        {
            if (_stalk == null) Init();
            Vector2 last = _body;
            if (!GoneOff)
            {
                _body = RwSim.ToRw(Projectile.Center);
                _bodyVel = _body - last;
            }
            else
            {
                if (!_lit)
                {
                    _lit = true;
                    _fuse = 60;
                    RwSound.Play("Firecracker_Burn", Projectile.Center);
                    _bodyVel = new Vector2(Rebound.X, -Rebound.Y) * (Px * 1.5f);
                }
                BodyStep();
            }
            if (_fuse > 0 && Fuse()) return;
            for (int k = 0; k < _stalk.Length; k++)
            {
                _stalk[k].Update();
                _stalk[k].Vel.Y -= RwSim.InvLerp(0f, _stalk.Length - 1, k) * 0.4f;
            }
            for (int l = 0; l < _lumps.Length; l++)
            {
                _lumps[l].Update();
                int c = _conn[l];
                Vector2 pull = c == 0 ? RwSim.Rotate(_dirs[l], RwSim.Aim(_stalk[c + 1].Pos, _stalk[c].Pos)) : RwSim.Rotate(_dirs[l], RwSim.Aim(_stalk[c].Pos, _stalk[c - 1].Pos));
                _lumps[l].Vel += pull;
                _stalk[c].Vel -= pull;
                _lumps[l].Vel.Y -= 0.9f;
            }
            Connect();
            for (int i = 2; i < _stalk.Length; i++)
            {
                Vector2 d = RwSim.Dir(_stalk[i].Pos, _stalk[i - 2].Pos) * 8.5f;
                _stalk[i].Vel -= d;
                _stalk[i - 2].Vel += d;
            }
            Connect();
            if (GoneOff) Projectile.Center = RwSim.ToTerra(_body);
        }

        private void BodyStep()
        {
            bool wet = Wet(_body);
            _bodyVel.Y -= Gravity * (wet ? 1f - Buoyancy : 1f);
            _bodyVel *= wet ? 0.98f : 0.999f;
            Vector2 before = _bodyVel;
            RwSim.Step(ref _body, ref _bodyVel, 5f, 0.8f, false);
            float stop = 1f + 9f * (1f - Bounce);
            if (_bodyVel.X == 0f && before.X != 0f && Math.Abs(before.X) * Bounce >= stop) _bodyVel.X = -before.X * Bounce;
            if (_bodyVel.Y == 0f && before.Y != 0f && Math.Abs(before.Y) * Bounce >= Math.Max(stop, Gravity)) _bodyVel.Y = -before.Y * Bounce;
        }

        private bool Fuse()
        {
            _fuse--;
            RwFx.Spark(RwSim.ToTerra(_stalk[Main.rand.Next(_stalk.Length)].Pos), RwSim.RNV() * MathHelper.Lerp(5f, 11f, Main.rand.NextFloat()), Fire, 7, 17);
            foreach (Part s in _stalk) s.Vel += RwSim.RNV() * (Main.rand.NextFloat() * 4f);
            if (_fuse < 45 && Main.rand.NextFloat() < 0.05f)
            {
                int l = Main.rand.Next(_lumps.Length);
                if (!_popped[l])
                {
                    Pop(l);
                    _fuse = Math.Max(_fuse, 2);
                }
            }
            int left = Array.FindAll(_popped, p => !p).Length;
            if (_fuse < 1)
            {
                int l = Array.LastIndexOf(_popped, false);
                if (l >= 0)
                {
                    Pop(l);
                    left--;
                }
                _fuse = 3;
            }
            if (left >= 1) return false;
            Explode();
            return true;
        }

        private void Pop(int l)
        {
            _popped[l] = true;
            foreach (Part s in _stalk) s.Vel += RwSim.RNV() * (Main.rand.NextFloat() * 14f);
            foreach (Part s in _lumps) s.Vel += RwSim.RNV() * (Main.rand.NextFloat() * 14f);
            _bodyVel += RwSim.RNV() * (Main.rand.NextFloat() * 14f);
            Vector2 at = RwSim.ToTerra(_lumps[l].Pos);
            for (int i = Main.rand.Next(1, 6); i >= 0; i--) RwFx.Spark(at, RwSim.RNV() * MathHelper.Lerp(15f, 30f, Main.rand.NextFloat()), Fire, 7, 17);
            RwFx.ExplosionLight(at, MathHelper.Lerp(50f, 150f, Main.rand.NextFloat()), 0.5f, 4, Fire);
            RwSound.Play("Firecracker_Bang", at);
            if (Projectile.owner != Main.myPlayer) return;
            foreach (NPC n in Main.ActiveNPCs)
            {
                int ticks = (int)RwSim.LerpMap(Vector2.Distance(n.Center, at) * Px, 40f, 80f, 10f, 0f);
                if (ticks > 0 && !n.friendly && !n.boss) Stunned.Apply(n, ticks);
            }
        }

        private void Explode()
        {
            Vector2 c = RwSim.ToTerra(_body);
            Projectile.Center = c;
            Blast(60f, 0.1f, 5f);
            RwFx.ExplosionLight(c, 200f, 0.9f, 8, Fire);
            RwSound.Play("Firecracker_Disintegrate", c);
            Projectile.Kill();
        }

        private void Connect()
        {
            for (int i = 0; i < _stalk.Length; i++) ConnectStalk(i);
            for (int i = _stalk.Length - 1; i >= 0; i--) ConnectStalk(i);
            for (int i = 0; i < _lumps.Length; i++) ConnectLump(i);
        }

        private void ConnectStalk(int i)
        {
            const float len = 5f;
            if (i == 3)
            {
                Vector2 dir = RwSim.Dir(_stalk[i].Pos, _body);
                float d = Vector2.Distance(_stalk[i].Pos, _body);
                _stalk[i].Pos -= dir * ((len - d) * 0.9f);
                _stalk[i].Vel -= dir * ((len - d) * 0.9f);
                _body += dir * ((len - d) * 0.1f);
                _bodyVel += dir * ((len - d) * 0.1f);
            }
            if (i == 0) return;
            Vector2 dir2 = RwSim.Dir(_stalk[i].Pos, _stalk[i - 1].Pos);
            Vector2 v = dir2 * ((len - Vector2.Distance(_stalk[i].Pos, _stalk[i - 1].Pos)) * 0.5f);
            _stalk[i].Pos -= v;
            _stalk[i].Vel -= v;
            _stalk[i - 1].Pos += v;
            _stalk[i - 1].Vel += v;
        }

        private void ConnectLump(int i)
        {
            Part lump = _lumps[i], s = _stalk[_conn[i]];
            Vector2 v = RwSim.Dir(lump.Pos, s.Pos) * ((lump.Rad * 1.1f + 0.2f - Vector2.Distance(lump.Pos, s.Pos)) * 0.5f);
            lump.Pos -= v;
            lump.Vel -= v;
            s.Pos += v;
            s.Vel += v;
            float max = 6f + Math.Abs(_conn[i] - 3) * 5f, d = Vector2.Distance(lump.Pos, _body);
            if (d <= max) return;
            Vector2 dir = RwSim.Dir(lump.Pos, _body);
            lump.Pos -= dir * ((max - d) * 0.9f);
            lump.Vel -= dir * ((max - d) * 0.9f);
            _body += dir * ((max - d) * 0.1f);
            _bodyVel += dir * ((max - d) * 0.1f);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (_stalk == null) return false;
            float t = TimeStacker;
            Vector2 L(Part p) => Vector2.Lerp(p.LastPos, p.Pos, t);
            Color black = RwSim.Black.MultiplyRGBA(lightColor);
            Vector2 prev = L(_stalk[0]);
            prev += RwSim.Dir(L(_stalk[1]), prev) * 4f;
            var pts = new Vector2[_stalk.Length * 4];
            for (int j = 0; j < _stalk.Length; j++)
            {
                Vector2 at = L(_stalk[j]), n = RwSim.Norm(at - prev), side = RwSim.Perp(n) * 1.2f, along = j == 0 ? Vector2.Zero : n * (Vector2.Distance(at, prev) / 5f);
                pts[j * 4] = prev - side + along;
                pts[j * 4 + 1] = prev + side + along;
                pts[j * 4 + 2] = at - side - n * (Vector2.Distance(at, prev) / 5f);
                pts[j * 4 + 3] = at + side - n * (Vector2.Distance(at, prev) / 5f);
                prev = at;
            }
            var verts = new VertexPositionColorTexture[(pts.Length - 2) * 3];
            int k = 0;
            for (int i = 0; i + 2 < pts.Length; i++)
                for (int j = 0; j < 3; j++) verts[k++] = RwMesh.V(RwSim.ToTerra(pts[i + j]), black);
            RwMesh.Draw(verts, k);
            Texture2D circle = RwMesh.Sprite("Circle20"), hand = RwMesh.Sprite("ScavengerHandA");
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _lumps.Length; i++)
                {
                    if (_popped[i]) continue;
                    Vector2 at = L(_lumps[i]), stem = L(_stalk[_conn[i]]);
                    float rad = _lumps[i].Rad;
                    if (pass == 0)
                    {
                        Main.EntitySpriteDraw(circle, RwSim.ToTerra(at) - Main.screenPosition, null, black, MathHelper.ToRadians(RwSim.Aim(at, stem)), circle.Size() / 2f, new Vector2(rad / 9f, rad / 7f) / Px, SpriteEffects.None);
                        continue;
                    }
                    at += RwSim.Dir(stem, at) * (rad * 0.5f);
                    Color red = Color.Lerp(Fire, new Color(1f, 0f, 0f), MathHelper.Lerp(0.25f, 0.75f, Main.rand.NextFloat())).MultiplyRGBA(lightColor);
                    Main.EntitySpriteDraw(hand, RwSim.ToTerra(at) - Main.screenPosition, null, red, MathHelper.ToRadians(RwSim.Aim(at, stem) + _detailRot[i]), hand.Size() / 2f, rad / 12f / Px, SpriteEffects.None);
                }
            return false;
        }
    }
}
