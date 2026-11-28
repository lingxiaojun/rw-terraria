using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    // 半透明幻影的合成层：部件先不透明地画进屏幕大小的贴图，再整体按透明度贴回场景，叠着时不会叠出更实的方块。
    internal static class PhantomLayer
    {
        internal const string Element = "rwterraria_phantom";
        private static FStage _stage;
        private static Camera _cam;

        internal static FStage Stage
        {
            get
            {
                if (_stage == null) Create();
                return _stage;
            }
        }

        private static void Create()
        {
            int layer = 31;
            while (layer > 8 && LayerMask.LayerToName(layer) != "") layer--;
            _stage = new FStage(Element) { layer = layer };
            Futile.AddStage(_stage);
            Camera main = Futile.instance.camera;
            main.cullingMask &= ~(1 << layer);
            if (Futile.instance.camera2 != null) Futile.instance.camera2.cullingMask &= ~(1 << layer);
            RenderTexture screen = Futile.screen.renderTexture;
            var rt = new RenderTexture(screen.width, screen.height, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            var go = new GameObject(Element);
            Object.DontDestroyOnLoad(go);
            _cam = go.AddComponent<Camera>();
            _cam.CopyFrom(main);
            _cam.cullingMask = 1 << layer;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Color.clear;
            _cam.depth = main.depth - 1f;
            _cam.targetTexture = rt;
            _cam.enabled = false;
            Futile.atlasManager.LoadAtlasFromTexture(Element, rt, false);
        }

        internal static void Sync(bool draw)
        {
            if (_stage == null) return;
            _stage.SetPosition(Futile.stage.GetPosition());
            _stage.scale = Futile.stage.scale;
            Camera main = Futile.instance.camera;
            _cam.transform.position = main.transform.position;
            _cam.orthographicSize = main.orthographicSize;
            _cam.enabled = draw;
        }
    }
}
