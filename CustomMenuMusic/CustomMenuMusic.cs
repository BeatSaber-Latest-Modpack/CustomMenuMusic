using CustomMenuMusic.Configuration;
using CustomMenuMusic.Interfaces;
using CustomMenuMusic.Util;
using CustomMenuMusic.Views;
using IPA.Utilities;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Zenject;

namespace CustomMenuMusic
{
    public class CustomMenuMusic : MonoBehaviour, ICustomMenuMusicable
    {
        private volatile bool _isLoadingAudioClip = false;
        private volatile bool _isChangeing = false;
        private bool _overrideCustomSongsList = false;
        private RandomObjectPicker<string> filePathPicker;
        public static AudioClip MenuMusic { get; set; }
        public static bool IsMenuSongPlaying { get; internal set; } = false;
        public static bool IsPauseOrFadeOut { get; internal set; } = true;
        public static bool IsQuitting { get; private set; } = false;
        public int ActiveChannel => this.PreviewPlayer.GetField<int, SongPreviewPlayer>("_activeChannel");
        public AudioSource ActiveAudioSource
        {
            get
            {
                try {
                    return this.AudioSources?.Length > (uint)this.ActiveChannel ? this.AudioSources[this.ActiveChannel].audioSource : null;
                }
                catch (Exception e) {
                    Logger.logger.Error(e);
                    return null;
                }
            }
        }
        public SongPreviewPlayer.AudioSourceVolumeController[] AudioSources => !this.PreviewPlayer
                    ? null
                    : this.PreviewPlayer.GetField<SongPreviewPlayer.AudioSourceVolumeController[], SongPreviewPlayer>("_audioSourceControllers");
        [Inject]
        private readonly INowPlayable nowPlay;
        [Inject]
        private readonly CMMTabViewController tabViewController;
        [Inject]
        private SongPreviewPlayer PreviewPlayer { get; }
        [Inject]
        private ResultsViewController ResultsViewController { get; }

        private WaitWhile waitWhileMenuMusic;
        private WaitWhile waitWhileLoading;

        public string CurrentSongPath { get; private set; }
        private static readonly string CustomSongsPath = Path.Combine(Environment.CurrentDirectory, "Beat Saber_Data", "CustomLevels");
        private static readonly string UserDataPath = Path.Combine(Environment.CurrentDirectory, "UserData", "CustomMenuMusic");
        private static readonly string MenuSongsPath = "MenuSongs";
        private static readonly string ResultSongsPath = "ResultSound";
        #region Unity Message
        private void OnDisable()
        {
            if (IsQuitting) {
                return;
            }
            MainThreadInvoker.Instance.Enqueue(this.LoadAudioClip());
        }

        /// <summary>
        /// The game only fades the screen before quitting, so the menu song keeps playing while Unity tears down
        /// the scenes and its audio system. During that teardown the song is no longer attenuated by the game's
        /// volume settings and blasts at full volume for a moment. Muting the listener alone is not enough, so
        /// stop every audio source as soon as the quit starts so there is nothing left to play.
        /// </summary>
        internal static void HandleApplicationQuitting()
        {
            IsQuitting = true;
            try {
                AudioListener.volume = 0f;
                AudioListener.pause = true;
                var sources = Resources.FindObjectsOfTypeAll<AudioSource>();
                foreach (var source in sources) {
                    if (source) {
                        source.Stop();
                        source.mute = true;
                    }
                }
                Logger.Log($"Application quitting, stopped {sources.Length} audio sources");
            }
            catch (Exception ex) {
                Logger.Log($"{ex}", Logger.LogLevel.Error);
            }
        }

        private async void Awake()
        {
            Logger.Log("Awake call");

            this.waitWhileMenuMusic = new WaitWhile(() => MenuMusic == null || !MenuMusic);
            this.waitWhileLoading = new WaitWhile(() => this._isLoadingAudioClip);
            if (!Directory.Exists(UserDataPath)) {
                _ = Directory.CreateDirectory(UserDataPath);
            }
            await this.GetSongsListAsync();
        }

        private void Start()
        {
            MainThreadInvoker.Instance.Enqueue(this.SetResultSong());
            this.Restart();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Period)) {
                this.Next();
            }
        }

        private void LateUpdate()
        {
            if (IsQuitting || PluginConfig.Instance.Loop) {
                return;
            }
            if (IsPauseOrFadeOut || this._isChangeing || this._isLoadingAudioClip || this.PreviewPlayer.isActiveAndEnabled != true) {
                return;
            }
            if (this.ActiveAudioSource?.isPlaying != true) {
                this.Next();
            }
        }
        #endregion
        public Task GetSongsListAsync()
        {
            return this.GetSongsListAsync(PluginConfig.Instance.UseCustomMenuSongs);
        }

        public Task GetSongsListAsync(bool useCustomMenuSongs)
        {
            return Task.Run(() =>
                         {
                             if (!Directory.Exists(Path.Combine(UserDataPath, MenuSongsPath))) {
                                 _ = Directory.CreateDirectory(Path.Combine(UserDataPath, MenuSongsPath));
                             }
                             var songs = useCustomMenuSongs && this.GetAllCustomMenuSongsAsync().Any()
                                 ? this.GetAllCustomMenuSongsAsync().ToArray()
                                 : this.GetAllCustomSongsAsync().ToArray();
                             // Set the flag before the picker so LoadAudioClip never sees a picker without knowing it is empty.
                             this._overrideCustomSongsList = songs.Length == 0;
                             this.filePathPicker = new RandomObjectPicker<string>(songs, 0f);
                         });
        }

        private IEnumerable<string> GetAllCustomMenuSongsAsync()
        {
            return Directory.EnumerateFiles(Path.Combine(UserDataPath, MenuSongsPath), "*.ogg", SearchOption.AllDirectories);
        }

        private IEnumerable<string> GetAllCustomSongsAsync()
        {
            return this.DirSearch(CustomSongsPath);
        }

        private string GetResultSongPath()
        {
            if (!Directory.Exists(Path.Combine(UserDataPath, ResultSongsPath))) {
                _ = Directory.CreateDirectory(Path.Combine(UserDataPath, ResultSongsPath));
            }
            return Directory.EnumerateFiles(Path.Combine(UserDataPath, ResultSongsPath), "*.wav", SearchOption.AllDirectories).FirstOrDefault();
        }

        private IEnumerator SetResultSong()
        {
            var resultSound = this.GetResultSongPath();
            if (!PluginConfig.Instance.CustomResultSound) {
                yield break;
            }
            if (string.IsNullOrEmpty(resultSound)) {
                yield break;
            }
            Logger.Log("Loading file @ " + resultSound);
            var clipResponse = UnityWebRequestMultimedia.GetAudioClip(ToFileUri(resultSound), AudioType.WAV);
            yield return clipResponse.SendWebRequest();
            if (clipResponse.error != null) {
                Logger.Log($"Unity Web Request Failed! Error: {clipResponse.error}", Logger.LogLevel.Error);
                yield break;
            }
            else {
                this.ResultsViewController.SetField("_levelClearedAudioClip", DownloadHandlerAudioClip.GetContent(clipResponse));
            }
        }

        private IEnumerable<string> DirSearch(string sDir)
        {
            return Directory.EnumerateFiles(sDir, "*.egg", SearchOption.AllDirectories);
        }

        private bool HasSongs => this.filePathPicker != null && !this._overrideCustomSongsList;

        private string GetNewSong()
        {
            UnityEngine.Random.InitState(Plugin.Instance.Seed);
            return this.filePathPicker.PickRandomObject();
        }

        private IEnumerator LoadAudioClip()
        {
            if (IsQuitting || this._isLoadingAudioClip) {
                yield break;
            }

            this._isLoadingAudioClip = true;
            yield return new WaitUntil(() => this.filePathPicker != null || this._overrideCustomSongsList);

            if (!this.HasSongs) {
                // No menu or custom songs to pick from (e.g. a fresh install): keep the game's own menu music.
                Logger.Log("No songs found, keeping the default menu music");
                this._isLoadingAudioClip = false;
                yield break;
            }

            this.CurrentSongPath = this.GetNewSong();
            this.tabViewController.CurrentSongPath = PluginConfig.Instance.UseCustomMenuSongs ? "" : this.CurrentSongPath;
            Logger.Log("Loading file @ " + this.CurrentSongPath);
            var clipResponse = UnityWebRequestMultimedia.GetAudioClip(ToFileUri(this.CurrentSongPath), AudioType.OGGVORBIS);
            yield return clipResponse.SendWebRequest();
            if (clipResponse.error != null) {
                Logger.Log($"Unity Web Request Failed! Error: {clipResponse.error}", Logger.LogLevel.Error);
                this._isLoadingAudioClip = false;
                yield break;
            }
            else {
                if (MenuMusic != null) {
                    Destroy(MenuMusic);
                    MenuMusic = null;
                }
                MenuMusic = DownloadHandlerAudioClip.GetContent(clipResponse);
                MenuMusic.name = Path.GetFileName(this.CurrentSongPath);
            }
            yield return this.waitWhileMenuMusic;
            if (this._overrideCustomSongsList) {
                this.nowPlay.SetCurrentSong(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(MenuMusic.name), false);
            }
            else if (PluginConfig.Instance.ShowNowPlaying) {
                this.nowPlay.SetCurrentSong(this.CurrentSongPath);
            }
            this._isLoadingAudioClip = false;
        }

        private void Restart()
        {
            MainThreadInvoker.Instance.Enqueue(this.LoadAudioClip());
            MainThreadInvoker.Instance.Enqueue(this.StopActiveAudioSource);
            MainThreadInvoker.Instance.Enqueue(this.StartAudioSource());
        }

        public void Next()
        {
            MainThreadInvoker.Instance.Enqueue(this.LoadAudioClip());
            MainThreadInvoker.Instance.Enqueue(this.StartAudioSource());
        }

        private void StopActiveAudioSource()
        {
            if (!this.HasSongs) {
                return;
            }
            this.PreviewPlayer.gameObject.SetActive(false);
        }

        private IEnumerator StartAudioSource()
        {
            if (IsQuitting || this._isChangeing || !this.PreviewPlayer) {
                yield break;
            }
            this._isChangeing = true;
            yield return this.waitWhileLoading;
            try {
                if (this.PreviewPlayer && MenuMusic) {
                    this.PreviewPlayer.gameObject.SetActive(true);
                    this.PreviewPlayer.CrossfadeTo(MenuMusic, AudioManager.kDefaultMusicVolume, 0f, -1f, true, null);
                }
            }
            catch (Exception ex) {
                Logger.Log($"{ex}");
            }
            finally {
                this._isChangeing = false;
            }
        }

        /// <summary>
        /// Builds a percent-encoded file URI so UnityWebRequest can open paths with unusual characters
        /// (e.g. a song folder containing U+FFFD), which fail with 404 when the raw path is passed.
        /// </summary>
        private static string ToFileUri(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Contains("://")) {
                return path;
            }
            var segments = Path.GetFullPath(path).Replace('\\', '/').Split('/');
            for (var i = 0; i < segments.Length; i++) {
                // Keep the drive ("C:") as is, escape every other segment
                if (i == 0 && segments[i].EndsWith(":")) {
                    continue;
                }
                segments[i] = Uri.EscapeDataString(segments[i]);
            }
            return "file:///" + string.Join("/", segments);
        }
    }
}
