using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 截图：帧末用主镜头渲染整屏存成 PNG。
    internal sealed class FrameShot : MonoBehaviour
    {
        private string _file;

        internal static void Save(string file) => new GameObject("AutoTest FrameShot").AddComponent<FrameShot>()._file = file;

        private IEnumerator Start()
        {
            yield return new WaitForEndOfFrame();
            var screen = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            var buffer = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Camera camera = Camera.main ?? (Camera.allCameras.Length > 0 ? Camera.allCameras[0] : null);
                if (camera == null) throw new InvalidOperationException("no camera");
                RenderTexture oldTarget = camera.targetTexture;
                try { camera.targetTexture = screen; camera.Render(); }
                finally { camera.targetTexture = oldTarget; }
                RenderTexture.active = screen;
                buffer.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                buffer.Apply();
                File.WriteAllBytes(_file, buffer.EncodeToPNG());
            }
            catch (Exception e) { Runner.Fail("screenshot: " + e); }
            finally
            {
                RenderTexture.active = previous;
                screen.Release();
                Destroy(screen);
                Destroy(buffer);
                Destroy(gameObject);
            }
        }
    }
}
