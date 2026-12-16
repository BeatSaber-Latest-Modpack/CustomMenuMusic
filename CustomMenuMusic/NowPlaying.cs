using CustomMenuMusic.Configuration;
using CustomMenuMusic.Interfaces;
using CustomMenuMusic.Views;
using HMUI;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;
using static CustomMenuMusic.Views.ConfigViewController;

namespace CustomMenuMusic
{
    public class NowPlaying : MonoBehaviour, INowPlayable
    {
        private GameObject rootObject;
        private Canvas _canvas;
        private CurvedCanvasSettings _curvedCanvasSettings;
        private CurvedTextMeshPro _nowPlayingText;
        private string songName;
        private static readonly Vector3 LeftPosition = new Vector3(-2.8f, 3f, 1);
        private static readonly Vector3 CenterPosition = new Vector3(0, 3.1f, 4.2f);
        private static readonly Vector3 RightPosition = new Vector3(2.8f, 3f, 1);
        private static readonly Vector3 LeftRotation = new Vector3(0, -60, 0);
        private static readonly Vector3 CenterRotation = new Vector3(0, 0, 0);
        private static readonly Vector3 RightRotation = new Vector3(0, 60, 0);
        private const float ScreenTopMargin = 0.12f;
        private const float TowardPlayerOffset = 0.15f;

        private static readonly Vector3 scale = new Vector3(0.01f, 0.01f, 0.01f);
        private static readonly Vector2 CanvasSize = new Vector2(100, 50);
        private static readonly string LabelText = "Now Playing - ";

        [Inject]
        private readonly CMMTabViewController tabViewController;
        [InjectOptional]
        private readonly HierarchyManager hierarchyManager;

        public void SetCurrentSong(string newSong, bool isPath = true)
        {
            if (newSong == null || newSong == string.Empty) {
                this._nowPlayingText.text = string.Empty;
                if (PluginConfig.Instance.ShowNowPlaying) {
                    Logger.Log("newSong was invalid", Logger.LogLevel.Warning);
                }

                return;
            }

            if (isPath) {
                if (new DirectoryInfo(Path.GetDirectoryName(newSong)).Name.Equals("MenuSongs")) {
                    this.songName = Path.GetFileNameWithoutExtension(newSong);
                }
                else {
                    try {
                        var songDirectory = Path.GetDirectoryName(newSong);
                        var infoFileName = File.Exists(Path.Combine(songDirectory, "info.json")) ? "info.json" : "info.dat";
                        var songInfo = JObject.Parse(File.ReadAllText(Path.Combine(songDirectory, infoFileName)));
                        // v2 and v3 maps use _songName, v4 maps song.title
                        this.songName = (string)(songInfo["_songName"] ?? songInfo["song"]?["title"] ?? songInfo["songName"]);

                    }
                    catch (Exception e) {
                        Logger.Log(e.StackTrace, Logger.LogLevel.Error);
                        this.songName = Path.GetFileNameWithoutExtension(newSong);
                    }
                }
            }
            else {
                this.songName = newSong;
            }

            if (string.IsNullOrWhiteSpace(this.songName) && isPath) {
                this.songName = Path.GetFileNameWithoutExtension(newSong);
            }

            this._nowPlayingText.text = string.IsNullOrWhiteSpace(this.songName) ? string.Empty : $"{LabelText}{this.songName}";
            this.RefreshText();

            this.tabViewController.SongName = this.songName;
        }

        public void SetLocation(ConfigViewController.Location location)
        {
            Vector3 position;
            Vector3 rotation;

            switch (location) {
                case ConfigViewController.Location.LeftPanel:
                    position = LeftPosition;
                    rotation = LeftRotation;
                    break;
                case ConfigViewController.Location.CenterPanel:
                    position = CenterPosition;
                    rotation = CenterRotation;
                    break;
                case ConfigViewController.Location.RightPanel:
                    position = RightPosition;
                    rotation = RightRotation;
                    break;
                default:
                    Destroy(this.rootObject);
                    return;
            }

            this.rootObject.transform.localScale = scale;

            var worldRotation = Quaternion.Euler(rotation);
            var screen = this.GetScreen(location);
            if (screen != null && screen.transform is RectTransform screenTransform && TryGetPoseAboveScreen(screenTransform, out var screenPosition, out var screenRotation)) {
                position = screenPosition;
                worldRotation = screenRotation;
            }
            else {
                Logger.Log("Menu screens not found, using the default Now Playing position", Logger.LogLevel.Warning);
            }

            this.rootObject.transform.SetPositionAndRotation(ApplyPlayerOffset(position), worldRotation);
        }

        private static Vector3 ApplyPlayerOffset(Vector3 position)
        {
            var away = new Vector3(position.x, 0f, position.z);
            away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, away);
            var config = PluginConfig.Instance;
            return position + (right * config.NowPlayingOffsetX) + (Vector3.up * config.NowPlayingOffsetY) + (away * config.NowPlayingOffsetZ);
        }

        private static bool TryGetPoseAboveScreen(RectTransform screenTransform, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;

            var canvases = screenTransform.GetComponentsInParent<Canvas>(true);
            if (canvases.Length == 0) {
                return false;
            }
            var canvas = canvases[0];
            var curve = canvas.GetComponent<CurvedCanvasSettings>();
            if (curve == null) {
                canvas = canvases[canvases.Length - 1];
                curve = canvas.GetComponent<CurvedCanvasSettings>();
            }
            var canvasTransform = canvas.transform;

            var corners = new Vector3[4];
            screenTransform.GetWorldCorners(corners);
            var topCenter = canvasTransform.InverseTransformPoint((corners[1] + corners[2]) / 2f);
            topCenter.y += ScreenTopMargin / Mathf.Max(canvasTransform.lossyScale.y, 0.0001f);

            if (curve != null && curve.radius > 0f) {
                var curved = curve.TransformPointFromCanvasTo3D(new Vector2(topCenter.x, topCenter.y));
                curved.z += topCenter.z;
                position = canvasTransform.TransformPoint(curved);
                rotation = canvasTransform.rotation * Quaternion.Euler(0f, topCenter.x / curve.radius * Mathf.Rad2Deg, 0f);
            }
            else {
                position = canvasTransform.TransformPoint(topCenter);
                rotation = canvasTransform.rotation;
            }
            var towardPlayer = new Vector3(-position.x, 0f, -position.z);
            if (towardPlayer.magnitude > TowardPlayerOffset) {
                position += towardPlayer.normalized * TowardPlayerOffset;
            }
            Logger.Log($"Now Playing placed above {screenTransform.name} at {position}, rotation {rotation.eulerAngles}", Logger.LogLevel.Debug);
            return true;
        }

        private HMUI.Screen GetScreen(ConfigViewController.Location location)
        {
            var screenSystem = this.hierarchyManager != null ? this.hierarchyManager.GetComponent<ScreenSystem>() : null;
            if (screenSystem == null) {
                screenSystem = FindObjectOfType<ScreenSystem>();
            }
            if (screenSystem == null) {
                return null;
            }
            switch (location) {
                case ConfigViewController.Location.LeftPanel:
                    return screenSystem.leftScreen;
                case ConfigViewController.Location.CenterPanel:
                    return screenSystem.mainScreen;
                case ConfigViewController.Location.RightPanel:
                    return screenSystem.rightScreen;
                default:
                    return null;
            }
        }

        private void Awake()
        {
            Logger.Log("Awake call");
            this.rootObject = new GameObject("Nowplay Canvas", typeof(Canvas), typeof(CurvedCanvasSettings), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));

            var sizeFitter = this.rootObject.GetComponent<ContentSizeFitter>();
            sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            this._canvas = this.rootObject.GetComponent<Canvas>();
            this._canvas.sortingOrder = 3;
            this._curvedCanvasSettings = this.rootObject.GetComponent<CurvedCanvasSettings>();
            this._curvedCanvasSettings.SetRadius(0);
            this._canvas.renderMode = RenderMode.WorldSpace;
            var rectTransform = this._canvas.transform as RectTransform;
            rectTransform.sizeDelta = CanvasSize;
            this._nowPlayingText = this.CreateText(this._canvas.transform as RectTransform, string.Empty, new Vector2(10, 31));
            rectTransform = this._nowPlayingText.transform as RectTransform;
            rectTransform.anchoredPosition = Vector2.one / 2;
            this._nowPlayingText.text = string.Empty;
            this._nowPlayingText.fontSize = 14;
            this.SetTextColor();
        }

        // The menu is turned off while a map plays, and the text can be changed in the meantime
        private void OnEnable()
        {
            this.RefreshText();
        }

        private void RefreshText()
        {
            if (this._nowPlayingText == null || this.rootObject == null || !this.rootObject.activeInHierarchy) {
                return;
            }
            this._nowPlayingText.ForceMeshUpdate();
            LayoutRebuilder.ForceRebuildLayoutImmediate(this.rootObject.transform as RectTransform);
        }

        private void Start()
        {
            this.SetLocation((Location)PluginConfig.Instance.NowPlayingLocation);
        }

        private void OnDestroy()
        {
            Destroy(this.rootObject);
        }

        private CurvedTextMeshPro CreateText(RectTransform parent, string text, Vector2 anchoredPosition)
        {
            return this.CreateText(parent, text, anchoredPosition, new Vector2(0, 0));
        }

        private CurvedTextMeshPro CreateText(RectTransform parent, string text, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            var gameObj = new GameObject("CustomUIText");
            gameObj.SetActive(false);

            var textMesh = gameObj.AddComponent<CurvedTextMeshPro>();
            var font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(t => t.name == "Teko-Medium SDF");
            if (font != null) {
                textMesh.font = font;
            }
            textMesh.rectTransform.SetParent(parent, false);
            textMesh.text = text;
            textMesh.fontSize = 4;
            textMesh.overrideColorTags = true;
            // A long song name would otherwise wrap onto lines that end up hidden behind the menu screen
            textMesh.enableWordWrapping = false;
            textMesh.color = Color.white;

            textMesh.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            textMesh.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            textMesh.rectTransform.sizeDelta = sizeDelta;
            textMesh.rectTransform.anchoredPosition = anchoredPosition;

            gameObj.SetActive(true);
            return textMesh;
        }

        public void SetTextColor()
        {
            this.SetTextColor(PluginConfig.Instance.NowPlayingColor);
        }

        public void SetTextColor(int colorIndex)
        {
            this._nowPlayingText.color = colors[colorIndex].Item1;
        }

        internal static readonly List<(Color color, string colorName)> colors = new List<(Color color, string colorName)>
        {
            (Color.white, "White"),
            (Color.red, "Red"),
            (Color.blue, "Blue"),
            (Color.green, "Green"),
            (Color.gray, "Gray"),
            (Color.cyan, "Cyan"),
            (Color.magenta, "Magenta"),
            (Color.yellow, "Yellow"),
            (Color.black, "Black"),
            (MyColors.KlouderBlue, "Klouder Blue"),
            (MyColors.ElectricBlue, "Electric Blue"),
            (MyColors.MintGreen, "Mint Green"),
            (MyColors.Mauve, "Mauve"),
            (MyColors.Melrose, "Melrose"),
            (MyColors.Pink, "Pink"),
            (MyColors.Carnation, "Carnation"),
            (MyColors.CarnationPink, "Carnation Pink"),
            (MyColors.DabDab, "DabDab"),
            (MyColors.HintOfGreen, "Hint of Green"),
            (MyColors.BestGirl, "Best Girl")
        };
    }

    internal struct MyColors
    {
        internal static Color KlouderBlue => new Color(0.349f, 0.69f, 0.957f, 1);
        internal static Color ElectricBlue => new Color(0, .98f, 2.157f);
        internal static Color Pink => new Color(1f, 0.388f, 0.7724f);
        internal static Color MintGreen => new Color(0.031f, 0.431f, 0.929f);
        internal static Color Melrose => new Color(0.686f, 0.647f, 0.992f);
        internal static Color Mauve => new Color(0.784f, 0.596f, 1);
        internal static Color CarnationPink => new Color(1, 0.631f, 0.831f);
        internal static Color Carnation => new Color(0.992f, 0.365f, 0.365f);
        internal static Color DabDab => new Color(0.855f, 0.741f, 0.671f);
        internal static Color HintOfGreen => new Color(0.875f, 1, 0.894f);
        internal static Color BestGirl => new Color(0.929f, 0.933f, 0.659f);
    }
}
