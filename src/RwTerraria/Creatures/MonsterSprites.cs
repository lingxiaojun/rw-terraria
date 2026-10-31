using System.Collections.Generic;
using System;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 把身体和招式的图片替换限制在所属怪物，原生部件保持原来的变形、光照和遮挡。
    internal static class MonsterSprites
    {
        private static readonly ConditionalWeakTable<IDrawable, StrongBox<string>> Owners = new ConditionalWeakTable<IDrawable, StrongBox<string>>();
        private static readonly ConditionalWeakTable<RoomCamera.SpriteLeaser, List<Swap>> Swaps = new ConditionalWeakTable<RoomCamera.SpriteLeaser, List<Swap>>();

        internal static Textures.Scope Use(AbstractCreature creature) => Textures.Use(ContentDb.Obj(MonsterDefs.Of(creature)?.Raw, "textures"));
        internal static Textures.Scope Use(string monster) => Textures.Use(ContentDb.Obj(MonsterDefs.Get(monster)?.Raw, "textures"));
        internal static void Bind(IDrawable visual, string monster)
        {
            Owners.Remove(visual);
            Owners.Add(visual, new StrongBox<string>(monster));
        }

        internal static void Enable()
        {
            On.RoomCamera.SpriteLeaser.Update += (orig, self, time, camera, pos) =>
            {
                if (Swaps.TryGetValue(self, out List<Swap> previous))
                    foreach (Swap swap in previous) swap?.Restore();
                AbstractCreature creature = (self.drawableObject as GraphicsModule)?.owner is Creature c ? c.abstractCreature : null;
                Dictionary<string, object> local = ContentDb.Obj(MonsterDefs.Of(creature)?.Raw, "textures");
                if (creature == null && Owners.TryGetValue(self.drawableObject, out StrongBox<string> owner)) local = ContentDb.Obj(MonsterDefs.Get(owner.Value)?.Raw, "textures");
                using (Textures.Use(local))
                {
                    orig(self, time, camera, pos);
                    if (self.deleteMeNextFrame || self.sprites == null || !Textures.HasAtlasReplacements) return;
                    var swaps = previous ?? Swaps.GetValue(self, _ => new List<Swap>());
                    for (int i = 0; i < self.sprites.Length; i++)
                    {
                        FSprite sprite = self.sprites[i];
                        FAtlasElement replacement = Textures.Replacement(sprite?.element);
                        if (replacement == null || replacement == sprite.element) continue;
                        while (swaps.Count <= i) swaps.Add(null);
                        if (swaps[i]?.Sprite != sprite) swaps[i] = new Swap(sprite);
                        swaps[i].Apply(replacement);
                    }
                    if (swaps.Count > self.sprites.Length) swaps.RemoveRange(self.sprites.Length, swaps.Count - self.sprites.Length);
                }
            };
        }

        private sealed class Swap
        {
            internal readonly FSprite Sprite;
            private FAtlasElement _original;
            private Vector2[] _uv;
            private Vector2 _scale;
            private bool _active;
            internal Swap(FSprite sprite) { Sprite = sprite; }
            internal void Restore()
            {
                if (!_active) return;
                Sprite.element = _original;
                Sprite.scaleX = _scale.x; Sprite.scaleY = _scale.y;
                if (Sprite is TriangleMesh mesh && _uv != null && mesh.UVvertices.Length == _uv.Length)
                {
                    Array.Copy(_uv, mesh.UVvertices, _uv.Length);
                    if (mesh.vertices.Length > 0) mesh.MoveVertice(0, mesh.vertices[0]);
                }
                _active = false;
            }
            internal void Apply(FAtlasElement replacement)
            {
                _original = Sprite.element; _scale = new Vector2(Sprite.scaleX, Sprite.scaleY); _active = true;
                if (Sprite is TriangleMesh mesh)
                {
                    if (_uv == null || _uv.Length != mesh.UVvertices.Length) _uv = new Vector2[mesh.UVvertices.Length];
                    Array.Copy(mesh.UVvertices, _uv, _uv.Length);
                    Sprite.element = replacement;
                    Rect old = _original.uvRect, next = replacement.uvRect;
                    for (int i = 0; i < _uv.Length; i++)
                        mesh.UVvertices[i] = new Vector2(next.x + (_uv[i].x - old.x) / old.width * next.width, next.y + (_uv[i].y - old.y) / old.height * next.height);
                    if (mesh.vertices.Length > 0) mesh.MoveVertice(0, mesh.vertices[0]);
                }
                else
                {
                    Sprite.element = replacement;
                    Sprite.scaleX *= _original.sourceSize.x / replacement.sourceSize.x;
                    Sprite.scaleY *= _original.sourceSize.y / replacement.sourceSize.y;
                }
            }
        }

        internal static string Element(string monster, string name)
        {
            if (string.IsNullOrEmpty(monster)) return null;
            using (Use(monster))
            {
                string path = ContentDb.Str(ContentDb.Obj(MonsterDefs.Get(monster)?.Raw, "textures"), name);
                if (path != null) return Textures.Element(path);
                path = ContentLayers.MonsterDir(monster) + "/sprites/" + name + ".png";
                return Textures.Exists(path) ? Textures.Element(path) : null;
            }
        }
    }
}
