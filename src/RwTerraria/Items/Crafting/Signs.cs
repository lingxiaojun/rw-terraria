using System;
using RwTerraria.Core;
using RwTerraria.UI;
using UnityEngine;

namespace RwTerraria.Items
{
    internal static class Signs
    {
        internal static PlacedObject Opened { get; private set; }
        private static Player _player;private static Room _room;
        private static TextInput _edit;
        internal static bool IsOpen=>Opened!=null;
        internal static string Display=>_edit?.Display(Time.realtimeSinceStartup)??"";
        internal static event Action<Room,PlacedObject> Changed;
        internal static void Open(Player p,PlacedObject o)
        {
            Close(false);UI.TerraHud.Current?.CloseInventory(true);if(UI.NpcUi.Talk!=null)UI.NpcUi.Close(p,false);_player=p;_room=p.room;Opened=o;_edit=new TextInput{Text=o.Name,MaxLength=120};
        }
        internal static void SetText(Room room,PlacedObject o,string value)
        {o.Name=value??"";if(o.Name.Length>120)o.Name=o.Name.Substring(0,120);Changed?.Invoke(room,o);}
        internal static void Update(Player p)
        {
            if(!IsOpen)return;
            if(p!=_player||p.dead||p.room!=_room||!FurnitureGrid.For(WorldSys.FineGrid.For(_room)).Objects.Contains(Opened)){Close(false);return;}
            _edit.Update();if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))Close(true);else if(Input.GetKeyDown(KeyCode.Escape))Close(false);
        }
        internal static void Close(bool save)
        {
            if(!IsOpen)return;
            if(save)SetText(_room,Opened,_edit.Text);
            Opened=null;_edit=null;_room=null;_player=null;TextInput.Release();
        }
    }
}
