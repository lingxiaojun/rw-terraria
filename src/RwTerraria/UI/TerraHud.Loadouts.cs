using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 三套配装：装备栏左侧竖排的切换按钮与随配装变色的装备格。
    internal sealed partial class TerraHud
    {
        private const string LoadoutTex = "Images/Extra_259";
        private const float LoadoutSize = 32f, LoadoutGap = 4f;

        // 每套依次为盔甲与饰品栏、外观栏的底色
        private static readonly Color32[,] LoadoutSlotColors =
        {
            { new Color32(50, 106, 64, 255), new Color32(46, 106, 98, 255) },
            { new Color32(35, 106, 126, 255), new Color32(50, 89, 140, 255) },
            { new Color32(122, 63, 83, 255), new Color32(104, 46, 85, 255) },
        };

        private readonly FSprite[] _loadoutIcons = new FSprite[PlayerInventory.Loadouts], _loadoutGlows = new FSprite[PlayerInventory.Loadouts];
        private int _loadoutHover = -1;
        private static float _loadoutChangedAt = -10f;

        private bool LoadoutsShown => Inv.Open && !EquipHidden && !ShowMisc;

        private static Vector2 LoadoutPos(int i) => new Vector2(Ui.W - 40f, Ui.EquipTop + (LoadoutSize + LoadoutGap) * i);

        private int LoadoutHover(Vector2 m)
        {
            if (!LoadoutsShown) return -1;
            for (int i = 0; i < PlayerInventory.Loadouts; i++)
                if (Ui.In(m, LoadoutPos(i).x, LoadoutPos(i).y, LoadoutSize, LoadoutSize)) return i;
            return -1;
        }

        private string DrawLoadouts(bool show, Vector2 m)
        {
            int hover = show ? LoadoutHover(m) : -1;
            if (hover >= 0 && hover != _loadoutHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _loadoutHover = hover;
            Vector2 size = Textures.Size(LoadoutTex);
            int fw = (int)size.x / 3, fh = (int)size.y / 3;
            for (int i = 0; i < PlayerInventory.Loadouts; i++)
            {
                if (_loadoutIcons[i] == null) { _loadoutIcons[i] = Ui.Sprite(_icons); _loadoutGlows[i] = Ui.Sprite(_icons); }
                if (!show) { _loadoutIcons[i].isVisible = _loadoutGlows[i].isVisible = false; continue; }
                Vector2 p = LoadoutPos(i) + new Vector2((LoadoutSize - fw) / 2f, (LoadoutSize - fh) / 2f);
                Ui.Stretch(_loadoutIcons[i], Textures.Part(LoadoutTex, (i == Inv.Loadout ? 1 : 0) * fw, i * fh, fw, fh), p.x, p.y, fw, fh, Color.white);
                if (i == hover) Ui.Stretch(_loadoutGlows[i], Textures.Part(LoadoutTex, 2 * fw, i * fh, fw, fh), p.x, p.y, fw, fh, new Color(1f, 231f / 255f, 69f / 255f));
                else _loadoutGlows[i].isVisible = false;
            }
            return hover >= 0 ? VanillaDataSys.TerraLang.Get("UI.Loadout" + (hover + 1)) : null;
        }

        /// <summary>装备格底色；切换配装后半秒内从白色褪回。</summary>
        private Color EquipBack(bool vanity)
        {
            Color32 c = LoadoutSlotColors[Inv.Loadout, vanity ? 1 : 0];
            Color back = Ui.Pm(c.r * 220f / 255f, c.g * 220f / 255f, c.b * 220f / 255f, 220f);
            float k = Mathf.Lerp(0.5f, 0f, (Time.realtimeSinceStartup - _loadoutChangedAt) * 60f / 30f);
            return Color.Lerp(back, Color.white, k * k * k);
        }

        internal static bool TrySwitchLoadout(Player p, int k)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            if (k == inv.Loadout || k < 0 || k >= PlayerInventory.Loadouts) return false;
            if (ItemUser.For(p).ItemAnimation > 0 || PlayerStats.Of(p).CCed || p.dead || PlayerHealth.For(p).Dead) return false;
            inv.SwitchLoadout(k);
            PlayerStats.Invalidate(p);
            _loadoutChangedAt = Time.realtimeSinceStartup;
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            LoadoutDust(p);
            return true;
        }

        private static void LoadoutDust(Player p)
        {
            if (p.room == null) return;
            Rect r = ItemUser.For(p).Hitbox;
            int grav = TerraPlayerState.For(p).GravDir;
            r.height -= 6f;
            if (grav == 1) r.y += 6f;
            TileFeedback fx = TileFeedback.For(p.room);
            Vector2 vel = ItemUser.For(p).Velocity;
            for (int i = 0; i < 45; i++)
            {
                bool spark = i >= 40;
                Vector2 at = new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));
                Color color = spark ? (Color)Projectiles.MagicFx.Hsl(Random.value, 0.3f, 0.8f) : default;
                TerraDust d = fx.NewDustPerfect(at, spark ? 43 : 16, null, spark ? 254 : 120, color, Random.value * 0.8f + 0.8f);
                float turn = Random.Range(-1f, 1f) * Mathf.PI * 2f * 0.1f;
                Vector2 up = new Vector2(0f, -r.height * Random.value * 0.04f);
                d.Velocity = new Vector2(up.x * Mathf.Cos(turn) - up.y * Mathf.Sin(turn), up.x * Mathf.Sin(turn) + up.y * Mathf.Cos(turn)) + vel * 2f * Random.value;
                d.NoGravity = true;
                d.NoLight = d.NoLightEmittance = true;
            }
        }
    }
}
