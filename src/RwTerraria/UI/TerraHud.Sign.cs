using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;
namespace RwTerraria.UI
{
    internal sealed partial class TerraHud
    {
        private FSprite _signPanel;private TextView _signTitle,_signBody,_signHint;
        private void DrawSign()
        {
            if(_signPanel==null)
            {
                _signPanel=new FSprite("pixel");Modal.AddChild(_signPanel);
                _signTitle=new TextView(Modal,TerraFontId.MouseText);_signBody=new TextView(Modal,TerraFontId.MouseText);_signHint=new TextView(Modal,TerraFontId.MouseText);
            }
            _signPanel.isVisible=Signs.IsOpen;
            if(!Signs.IsOpen){_signTitle.Hide();_signBody.Hide();_signHint.Hide();return;}
            float x=Ui.W*.5f-260,y=Ui.H*.28f;
            Ui.Stretch(_signPanel,Futile.atlasManager.GetElementWithName("pixel"),x,y,520,150,new Color(.1f,.13f,.19f,.96f));
            _signTitle.Show(Lang.Get("building.sign.title"),x+20,y+15,1,Color.white);
            string value=Signs.Display;
            while(value.Length>0&&_signBody.Measure(value,1).x>480)value=value.Substring(1);
            _signBody.Show(value,x+20,y+57,1,new Color(1,.93f,.7f));
            _signHint.Show(Lang.Get("building.sign.hint"),x+20,y+114,.8f,new Color(.75f,.8f,.87f));
        }
    }
}
