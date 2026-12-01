using UnityEngine;
using System.Collections.Generic;

namespace KillingMahjong.Managers
{
    public partial class AudioManager : MonoBehaviour
    {
        // partial の責務:
        // - AudioManager.Initialization.cs: AudioSourceとAudioSynthの準備
        // - AudioManager.Filter.cs: 対局中のBGMフィルター遷移
        // - AudioManager.Playback.cs: BGM・通常SE・打牌SEの再生
        // - AudioManager.Gameplay.cs: 対局結果とスキルの合成SE
        // - AudioManager.Voices.cs: 役名・ランク・ロンのボイス

        public static AudioManager Instance { get; private set; }

        [Header("Audio Sources")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource seSource;
        [SerializeField] private AudioSource voiceSource;
        private AudioSource discardSeSource; // 打牌専用のAudioSource

        private AudioLowPassFilter bgmLowPassFilter; // BGMのこもり（重低音）表現用フィルター
        private Coroutine filterFadeCoroutine;

        [Header("Discard Pitch Settings")]
        [Tooltip("打牌1回あたり何半音ピッチを上げるか。1.0=半音ずつ、0.5=四分音ずつ（ゆっくり）")]
        [SerializeField, Range(0.1f, 2f)] private float discardPitchStepSemitones = 0.5f;

        private float currentDiscardPitch = 1.0f;
        private float lastDiscardTime = 0f;
        private const float PITCH_RESET_TIME = 2.5f; // 2.5秒間打牌がなければピッチリセット
        private const float MAX_PITCH = 2.0f; // 1オクターブ上まで

        [Header("Volume Settings")]
        [Range(0f, 1f)] public float masterVolume = 1f;
        [Range(0f, 1f)] public float bgmVolume = 1f;
        [Range(0f, 1f)] public float seVolume = 1f;
        [Range(0f, 1f)] public float voiceVolume = 1f;

        [Header("Audio Clips - Setup in Inspector")]
        [Tooltip("デフォルトのBGM（タイトルや日常会話など）")]
        public AudioClip defaultBgm;
        [Tooltip("対局中のBGM")]
        public AudioClip battleBgm;
        [Tooltip("打牌した時のSE")]
        public AudioClip discardSE;
        [Tooltip("牌を選択・移動した時のSE（旧）")]
        public AudioClip selectTileSE;
        [Tooltip("ロンした時のボイス（声）")]
        public AudioClip ronVoice;

        [Header("ASMR Sound Clips")]
        [Tooltip("牌やボタンにカーソルを乗せた時の音（スッ…）")]
        public AudioClip hoverSE;
        [Tooltip("牌を選択（クリック）した時の音（カチャッ）")]
        public AudioClip pickTileSE;
        [Tooltip("山から牌をツモってきた時の音（スチャッ）")]
        public AudioClip drawTileSE;
        [Tooltip("UIやダイアログがポップアップした時の音（ポポンッ）")]
        public AudioClip uiPopupSE;
        
        [Header("Paper UI Sound Clips")]
        [Tooltip("紙のUIがスライドしてくる/戻る時の音")]
        public AudioClip paperSlideSE;

        // 今後の「音ハメ」拡張用プロパティ
        public float CurrentBgmTime => bgmSource != null ? bgmSource.time : 0f;
        public int CurrentBgmTimeSamples => bgmSource != null ? bgmSource.timeSamples : 0;
        public bool IsBgmPlaying => bgmSource != null && bgmSource.isPlaying;

        [Header("シーン遷移時のBGM")]
        [Tooltip("このシーンへ移ったら BGM を自動で止める。タイトルへ戻ったとき対局のBGMが鳴り続けるのを防ぐ")]
        [SerializeField] private string[] stopBgmOnScenes = { "タイトルシーン" };

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                InitializeSources();
                // AudioManager は DontDestroyOnLoad で生き残るため、
                // シーンを変えても BGM は鳴り続ける。タイトルへ戻る導線は
                // TutorialManager / InGameMenuUI / OptionUI / TitleUIManager と複数あるので、
                // 各所で止めると必ず漏れる。ここで一括して面倒を見る。
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (scene.name == "メインメニューシーン" || scene.name == "部屋シーン")
            {
                PlayRoomBgm();
                return;
            }
            if (stopBgmOnScenes == null) return;
            foreach (var n in stopBgmOnScenes)
            {
                if (!string.IsNullOrEmpty(n) && scene.name == n)
                {
                    StopBGM();
                    // 止めたままだとタイトルが無音になる。部屋へ直行する場合は
                    // TitleUIManager が部屋の曲へ切り替える
                    PlayTitleBgm();
                    return;
                }
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
                // 破棄済みオブジェクトを指したままにしない
                Instance = null;
            }
        }

        /// <summary>
        /// 起動時にタイトル曲を流さない（2026-09-23）。
        ///
        /// **チュートリアルの冒頭を無音にするために要る。** `OpeningSequenceManager` は
        /// Awake で `StopBGM()` を呼ぶが、こちらの `Start` はそのあとに走るので、
        /// 止めた直後にタイトル曲が鳴り出していた。Awake でこの旗を立ててもらう。
        ///
        /// **旗は static で持つ（2026-10-10）。** 前は部品ごとの旗で、立てる側は
        /// `AudioManager.Instance` が居るときだけ立てていた。Awake の順番は決まっておらず、
        /// エディタではこちらが先に Awake していたが、**ビルドでは向こうが先になり、旗が立たなかった。**
        /// 契約書を取る前からタイトル曲が鳴っていた（公開したページでユーザーが見つけた）。
        /// static なら、こちらがまだ居なくても立てられる。
        /// </summary>
        public static bool StartupBgmSuppressed;

        /// <summary><see cref="StartupBgmSuppressed"/> と同じ物。前からの呼び方を残してある。</summary>
        public bool SuppressStartupBgm
        {
            get { return StartupBgmSuppressed; }
            set { StartupBgmSuppressed = value; }
        }

        private void Start()
        {
            if (StartupBgmSuppressed)
            {
                Debug.Log("[AudioManager] 起動時のBGMは流さない（チュートリアルの冒頭を無音にするため）");
                return;
            }
            if (IsBgmPlaying) return;

            // 起動時はシーンに応じたBGM（メインメニュー・部屋なら部屋BGM、それ以外はタイトルBGM）。
            if (UsePhaseBgm)
            {
                var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (activeScene == "メインメニューシーン" || activeScene == "部屋シーン")
                    PlayRoomBgm();
                else if (activeScene != "UIテストシーン")
                    PlayTitleBgm();
            }
            else if (defaultBgm != null)
            {
                PlayBGM(defaultBgm);
            }
        }

        private AudioSynth synth; // 追加

        public void ApplyVolumes()
        {
            // 曲の差し替え中は音量を一瞬 0 まで落としている最中なので触らない。
            // ここで上書きすると、その 50ms のあいだに設定を変えられたとき
            // 落としたはずの音量が戻ってプツッと鳴る。差し替えが終われば向こうが戻す。
            //
            // 第3案へ移るために既存案の音を下げている最中（0.25 秒）も同じ理由で触らない。
            ApplyBgmVolumes();
            if (seSource != null) seSource.volume = seVolume * masterVolume;
            if (voiceSource != null) voiceSource.volume = voiceVolume * masterVolume;
            if (discardSeSource != null) discardSeSource.volume = seVolume * masterVolume;
        }

        /// <summary>
        /// 鳴っている BGM の音源すべてに、いまの音量（<see cref="BgmMaster"/>）を当て直す。
        /// 設定の音量が変わったときと、スキルの「沈み」で倍率が動いているあいだに呼ぶ。
        /// </summary>
        private void ApplyBgmVolumes()
        {
            if (!_p3FadingLegacy)
            {
                if (bgmSource != null && !IsSwappingPhaseBgm && !_bgmFadingOut) bgmSource.volume = BgmMaster;
                ApplyLayerVolumes();
                ApplyPairVolumes();
            }
            ApplyProposal3Volumes();
            ApplyDrumVolume();
        }

        // --- BGM Filter Control ---
        //
        // 打牌フェイズだけ BGM のこもりを外して前に出す。
        //
        // **カットオフは Hz で直線に動かしてはいけない（2026-08-24）。**
        // 1000→22000 を直線で 1.5 秒かけても、0.15 秒で 3100Hz、0.4 秒で 6600Hz まで開く。
        // こもりが取れて聞こえるのはこのあたりまでなので、**残りの1秒は耳に何も起きない**。
        // 結果、「いきなりクリアになった」という聞こえ方になる。
        //
        // 人の耳は周波数を対数（オクターブ）で聞くので、**log 空間で補間する**。
        // 1000→22000 は約 4.5 オクターブで、これを均等に配れば端から端まで動き続けて聞こえる。

        /// <summary>こもった状態のカットオフ。</summary>
        private const float MuffledCutoff = 1000f;

        /// <summary>開き切った状態。事実上フィルターオフ（48kHz のナイキストは 24000）。</summary>
        private const float OpenCutoff = 22000f;

        /// <summary>打牌フェイズに入るとき、こもりが取れるまでの秒数。</summary>
        public const float FilterOpenDuration = 2.0f;

        /// <summary>打牌フェイズを抜けるとき、こもるまでの秒数。</summary>
        public const float FilterMuffleDuration = 1.5f;

        /// <summary>いま向かっている先。同じ行き先の再依頼を無視するために持つ。</summary>
        private float _filterTargetFreq = float.NaN;

        // --- 役名ボイス・ランクボイス ---
        private Dictionary<string, AudioClip> yakuVoiceClips;
        private Dictionary<string, AudioClip> rankVoiceClips;
        private AudioClip ronVoiceClip;

    }
}
