using System.Linq;
using System.Text.Json;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 套用共用 content 配方表里涉及雨世界物品的配方。
    public class RwRecipes : ModSystem
    {
        public override void AddRecipes()
        {
            using JsonDocument doc = JsonDocument.Parse(Mod.GetFileBytes("Data/recipes.json"));
            var rows=doc.RootElement.GetProperty("add").EnumerateArray().Select(row=>(row,edited:false)).ToList();
            if(doc.RootElement.TryGetProperty("edit",out JsonElement edits))rows.AddRange(edits.EnumerateArray().Select(row=>(row,edited:true)));
            foreach (var (r,edited) in rows)
            {
                string result = r.GetProperty("item").GetString();
                var req = r.GetProperty("req").EnumerateArray().Select(q => (name: q[0].GetString(), n: q[1].GetInt32())).ToList();
                if (!Find(result, out int type) || req.Any(q => !Find(q.name, out _))){if(edited)Mod.Logger.Warn("Recipe edit unavailable in this Terraria version: "+result);continue;}
                int count=r.TryGetProperty("stack",out JsonElement output)?output.GetInt32():1;
                int station=r.TryGetProperty("tile",out JsonElement at)?at.GetInt32():-1;
                if(Main.recipe.Take(Recipe.numRecipes).Any(existing=>!existing.Disabled && existing.createItem.type==type && existing.createItem.stack==count && existing.requiredItem.Count==req.Count && req.All(q=>{Find(q.name,out int id);return existing.requiredItem.Any(i=>i.type==id&&i.stack==q.n);}) && (station<0?existing.requiredTile.Count==0:existing.requiredTile.Count==1&&existing.requiredTile[0]==station)))continue;
                Recipe recipe = Recipe.Create(type, r.TryGetProperty("stack", out JsonElement s) ? s.GetInt32() : 1);
                foreach (var (name, n) in req)
                {
                    Find(name, out int t);
                    recipe.AddIngredient(t, n);
                }
                if (r.TryGetProperty("tile", out JsonElement tile) && tile.GetInt32() >= 0) recipe.AddTile(tile.GetInt32());
                if (recipe.createItem.ModItem is Items.CentiMailBase) recipe.AddConsumeIngredientCallback(Items.CentiMailBase.TakeCords);
                recipe.Register();
            }
        }

        public override void PostAddRecipes()
        {
            using var doc=JsonDocument.Parse(Mod.GetFileBytes("Data/recipes.json"));
            foreach(var edit in doc.RootElement.GetProperty("edit").EnumerateArray())
            {
                if(edit.GetProperty("req").EnumerateArray().Any(q=>!Find(q[0].GetString(),out _)))continue;
                if(!Find(edit.GetProperty("item").GetString(),out int type))continue;
                var keep=edit.GetProperty("req").EnumerateArray().Select(q=>{Find(q[0].GetString(),out int id);return(id,n:q[1].GetInt32());}).ToArray();
                for(int k=0;k<Recipe.numRecipes;k++)
                {
                    Recipe r=Main.recipe[k];if(r.createItem.type!=type)continue;
                    if(!keep.All(q=>r.requiredItem.Any(i=>i.type==q.id&&i.stack==q.n))||r.requiredItem.Count!=keep.Length)r.DisableRecipe();
                }
            }
            if(Find("rw:InkSac",out int inkSac))Recipe.Create(inkSac).AddIngredient(ItemID.BlackInk).Register();
            if(Find("rw:Masonry",out int masonry))Recipe.Create(masonry).AddIngredient(ItemID.StoneBlock).Register();
            if(Find("rw:Scrap",out int scrap))Recipe.Create(scrap,8).AddRecipeGroup(RecipeGroupID.IronBar).Register();
        }
        public static bool Find(string name, out int type)
        {
            if (name.StartsWith("rw:"))
            {
                bool ok = ModContent.TryFind("RwTerraria", name[3..], out ModItem m);
                type = ok ? m.Type : 0;
                return ok;
            }
            return ItemID.Search.TryGetId(name, out type);
        }
    }
}
