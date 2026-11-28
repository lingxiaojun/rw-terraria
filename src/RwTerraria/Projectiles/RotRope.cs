using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal sealed class RotRope : CosmeticSprite
    {
        internal const int Count = 33;
        private readonly Proj _hook;
        internal readonly Vector2[] X = new Vector2[Count];
        private readonly Vector2[] _prev = new Vector2[Count];
        internal float Length;
        internal bool Ready;
        private readonly DaddyGraphics.DaddyTubeGraphic.Bump[] _bumps;

        internal RotRope(Proj hook)
        {
            _hook = hook;
            var random = new System.Random(hook.Serial);
            int segments = (int)(GrappleSpec.ForProj(hook.Type).Reach * TerraScale.Px / 10f);
            _bumps = new DaddyGraphics.DaddyTubeGraphic.Bump[segments / 2 + random.Next(5, 8)];
            float Next() => (float)random.NextDouble();
            for (int i = 0; i < _bumps.Length; i++)
            {
                float t = i == 0 ? 1f : Mathf.Pow(Next(), 0.3f);
                _bumps[i] = new DaddyGraphics.DaddyTubeGraphic.Bump(
                    new Vector2(Mathf.Lerp(-1f, 1f, Next()) * 3f * t,
                        Mathf.Lerp(Mathf.InverseLerp(0f, segments, segments - 20), 1f, t)),
                    Mathf.Lerp(Next(), t, Next()),
                    Next() < Mathf.Lerp(0f, 0.6f, t) ? Mathf.Lerp(0.2f, 0.8f, Mathf.Pow(Next(), Mathf.Lerp(1.5f, 0.5f, t))) : 0f);
            }
        }

        private Vector2 Root => _hook.Host.OwnerBody.Center;

        internal void Init(Vector2 anchor, Vector2 player)
        {
            for (int i = 0; i < Count; i++) X[i] = _prev[i] = Vector2.Lerp(anchor, player, i / (float)(Count - 1));
            Ready = true;
        }

        internal void SetEnd(Vector2 player) => X[Count - 1] = player;

        internal void Integrate(Vector2 anchor, float gravity, in PlayerSys.TerraTiles t)
        {
            if (!Ready) Init(anchor, X[Count - 1]);
            X[0] = _prev[0] = anchor;
            for (int i = 1; i < Count - 1; i++)
            {
                Vector2 cur = X[i];
                X[i] += (X[i] - _prev[i]) * 0.98f + new Vector2(0f, gravity);
                _prev[i] = cur;
                PushOut(t, ref X[i]);
            }
        }

        internal void Solve(Vector2 anchor, ref Vector2 player, float stiff, float playerInvMass, in PlayerSys.TerraTiles t)
        {
            float rest = Length / (Count - 1);
            X[0] = anchor;
            for (int i = 0; i < Count - 1; i++) Constrain(i, ref player, rest, stiff, playerInvMass);
            for (int i = Count - 2; i >= 0; i--) Constrain(i, ref player, rest, stiff, playerInvMass);
            for (int i = 1; i < Count - 1; i++) PushOut(t, ref X[i]);
            X[Count - 1] = player;
        }

        private void Constrain(int i, ref Vector2 player, float rest, float stiff, float playerInvMass)
        {
            bool bPlayer = i + 1 == Count - 1;
            Vector2 a = X[i], b = bPlayer ? player : X[i + 1];
            float wa = i == 0 ? 0f : 1f, wb = bPlayer ? playerInvMass : 1f;
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f || len <= rest) return;
            Vector2 corr = (len - rest) / (wa + wb) * stiff * (d / len);
            if (wa > 0f) X[i] += wa * corr;
            if (bPlayer) player -= wb * corr;
            else X[i + 1] -= wb * corr;
        }

        private static void PushOut(in PlayerSys.TerraTiles t, ref Vector2 p)
        {
            int x = TerraCollision.Cell(p.x), y = TerraCollision.Cell(p.y);
            if (!t.Solid(x, y)) return;
            float left = p.x - x * TerraTiles.Tile, top = p.y - y * TerraTiles.Tile;
            float edge = Mathf.Min(Mathf.Min(left, TerraTiles.Tile - left), Mathf.Min(top, TerraTiles.Tile - top));
            if (edge == left) p.x = x * TerraTiles.Tile - 0.1f;
            else if (edge == TerraTiles.Tile - left) p.x = (x + 1) * TerraTiles.Tile + 0.1f;
            else if (edge == top) p.y = y * TerraTiles.Tile - 0.1f;
            else p.y = (y + 1) * TerraTiles.Tile + 0.1f;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!_hook.Active || _hook.Host.Player.dead || _hook.Room != room || _hook.Host.Player.room != room)
            {
                Destroy();
                return;
            }
            if (_hook.Ai[0] != 2f)
            {
                Vector2 tip = _hook.Center, root = Root;
                for (int i = 0; i < Count; i++) X[i] = _prev[i] = Vector2.Lerp(tip, root, i / (float)(Count - 1));
                Ready = false;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[1 + _bumps.Length * 2];
            sLeaser.sprites[0] = TriangleMesh.MakeLongMesh(Count - 1, false, true);
            for (int i = 0; i < _bumps.Length; i++)
            {
                float scale = Mathf.Lerp(2f, 6f, _bumps[i].size) / 10f;
                sLeaser.sprites[1 + i * 2] = new FSprite("Circle20") { scale = scale };
                sLeaser.sprites[2 + i * 2] = new FSprite("Circle20") { scale = scale * _bumps[i].eyeSize };
            }
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer container)
        {
            base.AddToContainer(sLeaser, rCam, container ?? rCam.ReturnFContainer("Water"));
        }

        private Vector2 Screen(Vector2 p, Vector2 camera) => _hook.Host.ToRoom(p) - camera;

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || !_hook.Active || room != rCam.room)
            {
                sLeaser.CleanSpritesAndRemove();
                return;
            }
            bool blue = _hook.Type == RwItems.BlueRotHook;
            Color effect = blue ? new Color(0f, 0f, 1f) : new Color(0.7f, 0.7f, 0.4f);
            Color dark = rCam.currentPalette.blackColor;
            TriangleMesh mesh = (TriangleMesh)sLeaser.sprites[0];
            for (int i = 0; i < Count - 1; i++)
            {
                Vector2 a = X[i], b = X[i + 1];
                Vector2 n = new Vector2(-(b - a).y, (b - a).x).normalized;
                float t = i / (float)(Count - 1), next = (i + 1f) / (Count - 1);
                float radius = (blue ? 2f : 1.7f) / TerraScale.Px;
                mesh.MoveVertice(i * 4, Screen(a + n * radius, camPos));
                mesh.MoveVertice(i * 4 + 1, Screen(a - n * radius, camPos));
                mesh.MoveVertice(i * 4 + 2, Screen(b + n * radius, camPos));
                mesh.MoveVertice(i * 4 + 3, Screen(b - n * radius, camPos));
                for (int k = 0; k < 4; k++)
                {
                    float along = k < 2 ? t : next;
                    mesh.verticeColors[i * 4 + k] = Color.Lerp(dark, effect,
                        Mathf.Pow(Mathf.InverseLerp(0.3f, 1f, 1f - along), 1.5f) * 0.4f);
                }
            }
            for (int i = 0; i < _bumps.Length; i++)
            {
                var bump = _bumps[i];
                float along = (1f - bump.pos.y) * (Count - 1);
                int segment = Mathf.Min(Mathf.FloorToInt(along), Count - 2);
                Vector2 a = Screen(X[segment], camPos), b = Screen(X[segment + 1], camPos);
                Vector2 direction = (a - b).normalized;
                Vector2 at = Vector2.Lerp(a, b, along - segment) + new Vector2(-direction.y, direction.x) * bump.pos.x;
                FSprite flesh = sLeaser.sprites[1 + i * 2], spot = sLeaser.sprites[2 + i * 2];
                flesh.SetPosition(at);
                flesh.color = Color.Lerp(dark, effect, Mathf.Pow(bump.pos.y, 1.5f) * 0.4f);
                spot.SetPosition(at);
                spot.color = blue ? effect : dark;
                spot.isVisible = bump.eyeSize > 0f;
            }
        }
    }
}
