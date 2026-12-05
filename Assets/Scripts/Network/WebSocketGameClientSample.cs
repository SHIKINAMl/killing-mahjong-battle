using System;
using System.Text;
using System.Threading.Tasks;
using NativeWebSocket;
using UnityEngine;

/// <summary>
/// Unity 用の最小 WebSocket クライアントサンプル。
///
/// 目的:
/// - 接続
/// - 送信
/// - 受信
/// - 切断
/// の基本フローだけを確認するためのコンポーネントです。
///
/// 通信ライブラリには NativeWebSocket（com.endel.nativewebsocket）を使用します。
/// これによりエディタ / Windows / WebGL のすべてで同一 API で動作します。
/// （標準の System.Net.WebSockets.ClientWebSocket は WebGL では動作しません）
///
/// 使い方:
/// 1) GameObject にアタッチ
/// 2) Inspector の serverUrl を設定
/// 3) autoConnectOnStart を ON にするか、ContextMenu の Connect を実行
/// 4) sampleMessage を設定して ContextMenu の Send Sample を実行
/// </summary>
public class WebSocketGameClientSample : MonoBehaviour
{
    // 接続先 URL（例: wss://jongpire.onrender.com/ws）
    [Header("Connection")]
    [SerializeField] private string serverUrl = "wss://jongpire.onrender.com/ws";
    private string myClientId = "";

    // true の場合、Start 時に自動接続
    [SerializeField] private bool autoConnectOnStart = true;

    // ContextMenu の「Send Sample」で送るテキスト
    [Header("Send")]
    [SerializeField] private string sampleMessage = "{\"type\":\"ping\"}";

    [Header("Auth")]
    [SerializeField, Tooltip("認証トークンを直接入力します。接続 URL に ?token=... として付与されます（全プラットフォーム対応）")]
    private string authToken = "";

    // true の場合、送受信ログを Console に表示
    [Header("Debug")]
    [SerializeField] private bool verboseLog = true;

    // NativeWebSocket のクライアント（全プラットフォーム共通）
    private WebSocket webSocket;

    /// <summary>
    /// 生きている接続。**シーンをまたいで1つだけ**。
    ///
    /// 合言葉で部屋に入るときは、対局シーンへ移る前に接続して結果を見る必要がある。
    /// サーバーは合言葉が当たった瞬間にその接続で対局を成立させ、部屋を消してしまうので、
    /// 「タイトルで確かめて、繋ぎ直して本番」ができない
    /// （`websocket_server.py` の `_join_private_room`）。
    /// そのため接続そのものを持ち越す。
    /// </summary>
    public static WebSocketGameClientSample Instance { get; private set; }

    /// <summary>join を二度送らないための印。</summary>
    private bool hasSentJoin;

    /// <summary>接続を張っている最中。ConnectAsync の再入を弾くのに使う。</summary>
    private bool isConnecting;
    private int connectionGeneration;

    /// <summary>
    /// UI がまだ居ないうちに届いたメッセージ。
    /// タイトルで `private_join` が通ると、対局シーンを読み込む前に `game_started` が届く。
    /// 捨てると対局が始まらないので、貯めておいて UI が現れたら流す。
    /// </summary>
    private readonly System.Collections.Generic.List<string> pendingMessages =
        new System.Collections.Generic.List<string>();

    /// <summary>サーバーからの error。タイトルが合言葉の失敗を知るために使う。</summary>
    public event Action<string> OnServerError;

    /// <summary>対局が成立した合図（game_started）。</summary>
    public event Action OnMatchStarted;
    public event Action<KillingMahjong.EngineData.GameStartedData> OnMatchStartedData;
    public event Action<string> OnConnectionError;

    /// <summary>
    /// 接続中かどうか。
    /// </summary>
    public bool IsConnected => webSocket != null && webSocket.State == WebSocketState.Open;

    /// <summary>タイトルの事前確認は明示的な操作で接続する。Startによる再試行を重ねない。</summary>
    public void UseManualStartup() { autoConnectOnStart = false; }

    private void Awake()
    {
        // タイトルで作った接続が既に居るなら、対局シーン側の実体は要らない。
        // 破棄しないと二重に繋いで join を二度送ってしまう
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        KillingMahjong.Core.PlayerProfile.NameChanged += OnLocalNameChanged;
    }

    /// <summary>名前を変えたとき。名乗り終えた接続があれば、すぐサーバーへ送る（無ければ次に名乗るときに送る）。</summary>
    private async void OnLocalNameChanged(string name)
    {
        if (!IsConnected || !KillingMahjong.Network.PlayerIdentity.IdentifiedOnThisConnection) return;
        await SendAsync(KillingMahjong.Network.PlayerIdentity.BuildSetNameJson(name));
    }

    /// <summary>
    /// **対局のあるシーン以外へ移ったら接続を畳む。**
    ///
    /// 接続がシーンをまたいで生き残るようになったので、対局を抜けてタイトルへ戻っても
    /// 繋がったままになる。サーバー側では対局中の扱いが残るため、次に対戦を始めようとすると
    /// `Already in a match` で弾かれる。
    ///
    /// 判定は「新しいシーンに GameUIManager が居るか」。sceneLoaded は
    /// そのシーンの Awake が全部済んでから呼ばれるので、ここで見れば確実。
    /// タイトルで合言葉を確認している最中はシーンを読み込まないので、巻き添えにはならない。
    /// </summary>
    private async void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene,
                                     UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (Instance != this) return;
        if (FindFirstObjectByType<KillingMahjong.UI.GameUIManager>() != null) return;

        Log($"[WebSocket] 対局シーンを離れたので接続を閉じます (scene={scene.name})");
        await ResetConnectionAsync();
    }

    /// <summary>
    /// 起動時。必要なら自動接続する。
    /// </summary>
    private async void Start()
    {
        if (Instance != this)
        {
            return;
        }

        if (!autoConnectOnStart || IsConnected)
        {
            return;
        }

        await ConnectAsync();
    }

    /// <summary>
    /// メインスレッド側で受信メッセージのディスパッチを行う。
    ///
    /// 注意: DispatchMessageQueue() は NativeWebSocket の「非WebGL版」にしか
    /// 存在しないメソッドです（WebGL ではブラウザが受信コールバックを自動で呼ぶため不要）。
    /// そのため、この 1 行だけは #if で分岐しないと WebGL ビルドがコンパイルできません。
    /// これは通信を「WebGLで除外する」のではなく、WebGLで正しく動かすための公式パターンです。
    /// </summary>
    private void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        webSocket?.DispatchMessageQueue();
#endif
        FlushPendingIfUIReady();
    }

    /// <summary>
    /// 破棄時に安全に切断する。
    /// </summary>
    private async void OnDestroy()
    {
        if (Instance != this)
        {
            // Awake で弾かれた重複。生きている接続を巻き添えに切らないこと
            return;
        }

        Instance = null;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        KillingMahjong.Core.PlayerProfile.NameChanged -= OnLocalNameChanged;
        await DisconnectAsync();
    }

    /// <summary>
    /// 接続を捨てて、次の join をやり直せる状態に戻す。
    /// 合言葉を間違えてタイトルに留まったときに使う。
    /// </summary>
    public async Task ResetConnectionAsync()
    {
        connectionGeneration++;
        hasSentJoin = false;
        isConnecting = false;
        pendingMessages.Clear();
        await DisconnectAsync();
    }

    /// <summary>
    /// アプリ終了時にも安全に切断する。
    /// </summary>
    private async void OnApplicationQuit()
    {
        await DisconnectAsync();
    }

    /// <summary>
    /// サーバーへ接続して、受信コールバックを開始する。
    /// </summary>
    public async Task ConnectAsync()
    {
        if (IsConnected)
        {
            return;
        }

        // **接続中の再入を弾く。**
        // タイトルから合言葉で入るときは、こちらから ConnectAsync を呼んだ直後に
        // Prefab の Start（autoConnectOnStart）が走る。IsConnected はまだ false なので、
        // この番人が無いと張りかけの接続を DisconnectAsync で切って張り直してしまい、
        // 最初の connected と join が宙に浮く
        if (isConnecting)
        {
            return;
        }

        isConnecting = true;
        int connectGeneration = ++connectionGeneration;

        // 既存インスタンスが残っていれば破棄
        if (webSocket != null)
        {
            await DisconnectAsync();
        }
        if (connectGeneration != connectionGeneration) return;

        string normalizedUrl = NormalizeServerUrl(serverUrl);
        string connectUrl = BuildConnectUrl();

        webSocket = new WebSocket(connectUrl);
        var connectingSocket = webSocket;

        webSocket.OnOpen += () =>
        {
            if (webSocket != connectingSocket) return;
            Log($"Connected: {normalizedUrl}");
        };

        webSocket.OnError += (errMsg) =>
        {
            if (webSocket != connectingSocket) return;
            Debug.LogError($"WebSocket error: {errMsg}");
            OnConnectionError?.Invoke("接続できませんでした。もう一度お試しください");
        };

        webSocket.OnClose += (closeCode) =>
        {
            if (webSocket != connectingSocket) return;
            Log($"Closed: {closeCode}");
            OnConnectionError?.Invoke("接続が切れました。もう一度お試しください");
        };

        webSocket.OnMessage += (bytes) =>
        {
            if (webSocket != connectingSocket) return;
            // NativeWebSocket はメインスレッドでコールバックするため直接処理して問題ない
            var message = Encoding.UTF8.GetString(bytes);
            HandleServerMessage(message);
        };

        try
        {
            // Connect() は接続がクローズされるまで完了しない（ネイティブ）ので await しっぱなしにする
            await connectingSocket.Connect();
        }
        catch (Exception ex)
        {
            Debug.LogError($"WebSocket connect failed: {ex.Message}");
            if (webSocket == connectingSocket) OnConnectionError?.Invoke("接続できませんでした。もう一度お試しください");
        }
        finally
        {
            // Connect() は閉じるまで戻らないので、ここに来た時点で接続は終わっている
            if (connectGeneration == connectionGeneration) isConnecting = false;
        }
    }

    /// <summary>
    /// 繋ぐ先の URL（トークン付き）。**ログに出さないこと**（トークンが入る）。
    ///
    /// 認証トークンはクエリパラメータ ?token= で渡す。
    /// ブラウザ(WebGL)は WebSocket にヘッダーを付けられないが、URL のクエリなら
    /// 全プラットフォーム（エディタ / Windows / WebGL）で送れる。
    /// 本番サーバーは ?token= でのトークン受付に対応済み。
    ///
    /// タイトルのランキング（<see cref="KillingMahjong.Network.RankingFetcher"/>）も、
    /// Prefab に置いてあるこの設定を読んで同じサーバーへ繋ぐ（実体は作らない）。
    /// </summary>
    public string BuildConnectUrl()
    {
        string normalizedUrl = NormalizeServerUrl(serverUrl);
        if (string.IsNullOrEmpty(authToken)) return normalizedUrl;
        string separator = normalizedUrl.Contains("?") ? "&" : "?";
        return $"{normalizedUrl}{separator}token={Uri.EscapeDataString(authToken)}";
    }

    /// <summary>
    /// 接続を閉じてリソースを解放する。
    /// </summary>
    public async Task DisconnectAsync()
    {
        if (webSocket == null)
        {
            return;
        }

        var socket = webSocket;
        webSocket = null;

        try
        {
            if (socket.State == WebSocketState.Open || socket.State == WebSocketState.Connecting)
            {
                await socket.Close();
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"WebSocket close warning: {ex.Message}");
        }
    }

    /// <summary>
    /// 任意文字列を送信する。
    /// </summary>
    /// <param name="message">送信するテキスト（通常は JSON 文字列）</param>
    public async Task SendAsync(string message)
    {
        await SendTextAsync(message);
    }

    /// <summary>
    /// 相手をもう一度探しに行く（2026-09-30）。
    ///
    /// **放置でマッチを捨てられたときに使う。** サーバーは無操作が続いたマッチを
    /// 破棄して `match_cancelled` / `reason: "idle_timeout"` を送ってくるが、
    /// **そのとき待機列へは戻してくれない**（`_cancel_idle_matches` は
    /// `cleanup_match_locked` を呼ぶだけ）。繋ぎっぱなしのまま誰とも組まれないので、
    /// こちらから `join` を送り直す必要がある。
    ///
    /// **相手の切断のときは呼ばないこと。** あちらはサーバーが
    /// `_waiting_queue.append` で並べ直してくれるので、送ると二重に並ぶ。
    ///
    /// 合言葉の部屋だった場合、入り直しは失敗することがある（相手の部屋ごと
    /// 消えているため）。そのときはサーバーが `error` を返し、
    /// 既存の経路がタイトルへ知らせる。
    /// </summary>
    public async void RequestRejoin()
    {
        if (!IsConnected)
        {
            Debug.LogWarning("[WebSocket] RequestRejoin: まだ繋がっていない");
            return;
        }

        hasSentJoin = true;
        string joinJson = KillingMahjong.Network.MatchJoinRequest.BuildJoinJson();
        Log($"[WebSocket] rejoin mode={KillingMahjong.Network.MatchJoinRequest.Mode}");
        await SendAsync(joinJson);
    }

    /// <summary>
    /// テキストメッセージを送信する。
    /// </summary>
    private async Task SendTextAsync(string message)
    {
        if (!IsConnected)
        {
            Debug.LogWarning("WebSocket is not connected.");
            return;
        }

        try
        {
            await webSocket.SendText(message);
            // identify には秘密の文字列が入る。ログに出さない
            Log($"Send: {KillingMahjong.Network.PlayerIdentity.Redact(message)}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"WebSocket send failed: {ex.Message}");
            OnConnectionError?.Invoke("送信できませんでした。もう一度お試しください");
        }
    }

    /// <summary>
    /// 受信メッセージの処理。
    /// </summary>
    private async void HandleServerMessage(string raw)
    {
        // registered には秘密の文字列が入る。ログに出さない
        Log($"Recv: {KillingMahjong.Network.PlayerIdentity.Redact(raw)}");

        try
        {
            var baseMsg = UnityEngine.JsonUtility.FromJson<KillingMahjong.EngineData.ServerMessageBase>(raw);
            if (baseMsg == null || string.IsNullOrEmpty(baseMsg.type))
            {
                return;
            }

            string msgType = baseMsg.type;

            if (msgType == "connected")
            {
                var connectedMsg = UnityEngine.JsonUtility.FromJson<KillingMahjong.EngineData.ConnectedMessage>(raw);
                if (connectedMsg != null && connectedMsg.data != null)
                {
                    myClientId = connectedMsg.data.client_id ?? "";
                }
                Log($"[WebSocket] Connection confirmed! Client ID: {myClientId}");

                // **join より前に名乗る**（2026-10-20、名前・ランキングのデータベース対応）。
                // 起動して最初の接続は register、2回目からは identify で同じプレイヤーに戻る。
                // 名乗らなくても遊べる（ランキングに入らないだけ）ので、返事は待たずに join へ進む
                KillingMahjong.Network.PlayerIdentity.OnConnected();
                setNameRetries = 0;
                await SendAsync(KillingMahjong.Network.PlayerIdentity.HasIdentity
                    ? KillingMahjong.Network.PlayerIdentity.BuildIdentifyJson()
                    : KillingMahjong.Network.PlayerIdentity.BuildRegisterJson());

                // 野良か、部屋を作るか、合言葉で入るか。タイトル側が MatchJoinRequest に入れておく。
                // 繋ぎ直し（match_cancelled のあとなど）で二度送らないよう印を立てる
                if (!hasSentJoin)
                {
                    hasSentJoin = true;
                    string joinJson = KillingMahjong.Network.MatchJoinRequest.BuildJoinJson();
                    Log($"[WebSocket] join mode={KillingMahjong.Network.MatchJoinRequest.Mode}");
                    await SendAsync(joinJson);
                }
                return;
            }

            if (KillingMahjong.Network.PlayerIdentity.IsIdentityMessage(msgType))
            {
                // 名乗りと名前の返事。対局の UI には流さない
                string reply = KillingMahjong.Network.PlayerIdentity.Handle(msgType, raw, out bool retryLater);
                if (!string.IsNullOrEmpty(reply)) await SendAsync(reply);
                if (retryLater) StartCoroutine(RetrySetNameLater());
                return;
            }

            if (msgType == "error")
            {
                // 合言葉が無い部屋、既に対局中、など。タイトルが受けて画面に留まる
                var errMsg = UnityEngine.JsonUtility.FromJson<KillingMahjong.EngineData.ErrorMessage>(raw);
                string text = errMsg != null && !string.IsNullOrEmpty(errMsg.message) ? errMsg.message : "サーバーエラー";
                Debug.LogWarning($"[WebSocket] server error: {text}");

                // 弾かれたので join はまだ成立していない。次の試行で送り直せるようにする
                hasSentJoin = false;
                OnServerError?.Invoke(text);
            }

            if (msgType == "game_started")
            {
                var started = JsonUtility.FromJson<KillingMahjong.EngineData.GameStartedMessage>(raw);
                OnMatchStartedData?.Invoke(started != null ? started.data : null);
                OnMatchStarted?.Invoke();
            }

            DeliverToUI(raw);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[WebSocket] Failed to parse message: {ex.Message}");
        }
    }

    /// <summary>名前をデータベースに書けなかった（unavailable）とき、少し待って3回まで送り直す。</summary>
    private int setNameRetries;
    private System.Collections.IEnumerator RetrySetNameLater()
    {
        if (++setNameRetries > 3) yield break;
        yield return new WaitForSecondsRealtime(5f * setNameRetries);
        string json = KillingMahjong.Network.PlayerIdentity.NameJsonIfAny();
        if (json != null && IsConnected && KillingMahjong.Network.PlayerIdentity.IdentifiedOnThisConnection)
            _ = SendAsync(json);
    }

    /// <summary>
    /// 受信メッセージを UI へ渡す。
    ///
    /// **UI がまだ居ないときは捨てずに貯める。** タイトルで合言葉が通ると、
    /// 対局シーンを読み込むより先に `game_started` や `phase_change` が届く。
    /// 捨てると盤面が初期化されないまま対局だけが進む。
    /// </summary>
    private void DeliverToUI(string raw)
    {
        // **「居る」だけでは足りない。初期化が終わるまで待つ。**
        // 山牌などを描く購読は GameUIManager の Start で張られる。Awake と Start の
        // 隙間に流すと、盤面の状態は入るのに誰も描き直さないまま終わる
        // （2026-09-30、サーバーの配牌高速化で実際に踏んだ）。
        var gameUIManager = FindFirstObjectByType<KillingMahjong.UI.GameUIManager>();
        if (gameUIManager == null || !gameUIManager.IsReadyForServerMessages)
        {
            pendingMessages.Add(raw);
            return;
        }

        if (pendingMessages.Count > 0)
        {
            // 貯めた順に流してから今の1件を渡す。順番が入れ替わるとフェーズが飛ぶ
            var queued = pendingMessages.ToArray();
            pendingMessages.Clear();
            Log($"[WebSocket] UI が現れたので保留 {queued.Length} 件を流します");
            foreach (var q in queued)
            {
                gameUIManager.ApplyGameStateFromJSON(q, myClientId);
            }
        }

        gameUIManager.ApplyGameStateFromJSON(raw, myClientId);
    }

    /// <summary>
    /// 貯めたメッセージを、UI が現れたタイミングで流す。
    /// シーン読み込みの直後は GameUIManager がまだ Awake していないことがあるため、
    /// 受信が無い間も毎フレーム見にいく。
    /// </summary>
    private void FlushPendingIfUIReady()
    {
        if (pendingMessages.Count == 0) return;

        var gameUIManager = FindFirstObjectByType<KillingMahjong.UI.GameUIManager>();
        if (gameUIManager == null || !gameUIManager.IsReadyForServerMessages) return;

        var queued = pendingMessages.ToArray();
        pendingMessages.Clear();
        Log($"[WebSocket] UI が現れたので保留 {queued.Length} 件を流します");
        foreach (var q in queued)
        {
            gameUIManager.ApplyGameStateFromJSON(q, myClientId);
        }
    }

    private string NormalizeServerUrl(string rawUrl)
    {
#if UNITY_EDITOR
        // エディタでだけ、繋ぐ先を一時的に差し替えられる（EditorPrefs "KM.ServerUrlOverride"）。
        // 手元で動かしたサーバー（ws://127.0.0.1:8765）で画面を録るときに使う。
        // シーンや Prefab の serverUrl を書き換えずに済み、消し忘れても本番ビルドには入らない。
        string editorOverride = UnityEditor.EditorPrefs.GetString("KM.ServerUrlOverride", "");
        if (!string.IsNullOrWhiteSpace(editorOverride)) rawUrl = editorOverride;
#endif
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return "wss://jongpire.onrender.com/ws";
        }

        string url = rawUrl.Trim();

        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "wss://" + url.Substring("https://".Length);
        }
        else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            url = "ws://" + url.Substring("http://".Length);
        }

        if (url.EndsWith("/"))
        {
            url = url.TrimEnd('/');
        }
        if (!url.EndsWith("/ws", StringComparison.OrdinalIgnoreCase))
        {
            url += "/ws";
        }

        return url;
    }

    /// <summary>
    /// ログ出力ヘルパー。
    /// </summary>
    private void Log(string message)
    {
        if (verboseLog)
        {
            Debug.Log($"[WebSocketGameClientSample] {message}");
        }
    }

    /// <summary>
    /// Inspector のコンテキストメニューから接続する。
    /// </summary>
    [ContextMenu("Connect")]
    private async void ConnectFromContextMenu()
    {
        await ConnectAsync();
    }

    /// <summary>
    /// Inspector のコンテキストメニューから sampleMessage を送信する。
    /// </summary>
    [ContextMenu("Send Sample")]
    private async void SendSampleFromContextMenu()
    {
        await SendAsync(sampleMessage);
    }

    /// <summary>
    /// Inspector のコンテキストメニューから切断する。
    /// </summary>
    [ContextMenu("Disconnect")]
    private async void DisconnectFromContextMenu()
    {
        await DisconnectAsync();
    }
}
