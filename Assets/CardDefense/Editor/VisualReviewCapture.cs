using System.IO;
using CardDefense.Cards;
using CardDefense.Core;
using CardDefense.Enemies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CardDefense.Editor
{
    public static class VisualReviewCapture
    {
        public static void Capture()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("ReviewCamera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.orthographic = true;
            camera.orthographicSize = 3.1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.065f, 0.075f);
            for (int i = 0; i < 10; i++)
            {
                var card = new GameObject("ReviewCard_" + i);
                card.transform.position = new Vector3((i % 5 - 2) * 1.6f, 2.05f - (i / 5) * 1.55f, 0f);
                var visual = card.AddComponent<PrototypeVisual>();
                visual.SetCard(new PlayingCard((CardSuit)(i % 4), i == 9 ? CardRank.Ace : CardRank.Seven), (PokerHand)i, true,
                    i == 2 ? "7 / 3" : i == 6 ? "7 / K" : null);
                if (i == 1) visual.SetSelected(true);
            }
            for (int i = 0; i < 5; i++)
            {
                var monster = new GameObject("ReviewMonster_" + i);
                monster.transform.position = new Vector3((i - 2) * 1.6f, -1.75f, 0f);
                var visual = monster.AddComponent<PrototypeVisual>();
                visual.SetMonsterStyle((MonsterArchetype)i);
                typeof(PrototypeVisual).GetField("spawnAnimationTimer", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).SetValue(visual, 0f);
                visual.SendMessage("Update");
                var bar = monster.AddComponent<MonsterHealthBar>();
                typeof(MonsterHealthBar).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).Invoke(bar, null);
                bar.Show((MonsterArchetype)i);
            }
            var target = new RenderTexture(1600, 1100, 24);
            camera.targetTexture = target;
            camera.aspect = 1600f / 1100f;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1600, 1100, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0,0,1600,1100),0,0);
            image.Apply();
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../CardDefense-VisualReview-20260926.png"));
            File.WriteAllBytes(output, image.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            Debug.Log("VISUAL_REVIEW_CAPTURE: " + output);
        }
    }
}
