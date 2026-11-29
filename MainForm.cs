using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using DisCatSharp;
using DisCatSharp.ApplicationCommands;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using DisCatSharp.Voice;

// Layout built only from standard controls (no custom painting).
sealed class MainForm : Form
{
    // Palette (dark, Discord-like)
    static readonly Color Bg = Color.FromArgb(30, 31, 34);
    static readonly Color Card = Color.FromArgb(43, 45, 49);
    static readonly Color Input = Color.FromArgb(56, 58, 64);
    static readonly Color TextMain = Color.FromArgb(219, 222, 225);
    static readonly Color TextMuted = Color.FromArgb(148, 155, 164);
    static readonly Color Accent = Color.FromArgb(88, 101, 242);
    static readonly Color Green = Color.FromArgb(35, 165, 90);
    static readonly Color Amber = Color.FromArgb(240, 178, 50);
    static readonly Color Red = Color.FromArgb(218, 55, 60);
    static readonly Color Gray = Color.FromArgb(128, 132, 142);

    const int CardWidth = 540;
    const int Inner = CardWidth - 32;   // content width inside a card

    readonly Settings _settings = Settings.Load();
    DiscordClient? _client;

    // Header status pill
    readonly Label _statusDot = new() { Text = "●", AutoSize = true, ForeColor = Gray };
    readonly Label _statusText = new()
    {
        Text = "Not connected", AutoSize = false, Width = 170, Height = 22,
        TextAlign = ContentAlignment.MiddleRight, ForeColor = TextMuted
    };

    // Bot card
    readonly Panel _tokenPanel = new() { BackColor = Input, Padding = new Padding(10, 8, 10, 4) };
    readonly TextBox _tokenBox = new()
    {
        UseSystemPasswordChar = true, BorderStyle = BorderStyle.None,
        BackColor = Input, ForeColor = TextMain, Dock = DockStyle.Fill
    };
    readonly CheckBox _showToken = new() { Text = "Show", AutoSize = true, ForeColor = TextMuted };
    readonly Button _connectBtn = new FlatButton { Text = "Connect bot" };
    readonly Label _botLabel = new()
    {
        AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI Semibold", 10.5F), Visible = false
    };

    // Channel card
    readonly ComboBox _guildBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", Enabled = false };
    readonly ComboBox _channelBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", Enabled = false };
    readonly Button _startBtn = new FlatButton { Text = "Start", Enabled = false };
    readonly Button _stopBtn = new FlatButton { Text = "Stop", Enabled = false };
    object? _lockedGuild, _lockedChannel;   // selection frozen while the bridge is running

    // Sources card
    readonly FlowLayoutPanel _sources = new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Card
    };
    readonly Label _emptyHint = new()
    {
        Text = "No one has spoken yet.", AutoSize = true, ForeColor = TextMuted, Margin = new Padding(2, 4, 0, 0)
    };

    // Log card
    readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
        BackColor = Bg, ForeColor = TextMuted, Font = new Font("Consolas", 9F)
    };

    public MainForm()
    {
        Text = "Discord NDI Bridge";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }   // same icon in the title bar
        catch { /* keep the default icon */ }
        Font = new Font("Segoe UI", 9.5F);
        BackColor = Bg;
        ForeColor = TextMain;
        ClientSize = new Size(580, 720);
        MinimumSize = new Size(560, 640);
        StartPosition = FormStartPosition.CenterScreen;

        var token = _settings.GetToken();
        if (token is not null) _tokenBox.Text = token;

        BuildHeader();
        var bot = BuildBotCard(84);
        var channel = BuildChannelCard(bot.Bottom + 14);
        var sources = BuildSourcesCard(channel.Bottom + 14);
        BuildLogCard(sources.Bottom + 14);

        // Enter in the token box connects (without making Connect a "default button",
        // which Windows outlines in white).
        _tokenBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _connectBtn.Enabled)
            {
                e.SuppressKeyPress = true;
                _connectBtn.PerformClick();
            }
        };

        _connectBtn.Click += async (_, _) => await ConnectBotAsync();
        _startBtn.Click += async (_, _) => await StartAsync();
        _stopBtn.Click += (_, _) => StopBridge();
        _showToken.CheckedChanged += (_, _) => _tokenBox.UseSystemPasswordChar = !_showToken.Checked;

        _guildBox.SelectedIndexChanged += (_, _) =>
        {
            if (Bridge.IsRunning) { _guildBox.SelectedItem = _lockedGuild; return; }
            FillChannels();
        };
        _channelBox.SelectedIndexChanged += (_, _) =>
        {
            if (Bridge.IsRunning) _channelBox.SelectedItem = _lockedChannel;
        };

        Bridge.Log = AppendLog;
        Bridge.SourceAdded += name => UiThread(() => AddSource(name));

        FormClosing += (_, _) => Shutdown();
    }

    // ---------- layout ----------

    void BuildHeader()
    {
        Controls.Add(new Label
        {
            Text = "Discord NDI Bridge", Font = new Font("Segoe UI Semibold", 17F),
            ForeColor = TextMain, AutoSize = true, Location = new Point(20, 12)
        });
        Controls.Add(new Label
        {
            Text = "One NDI audio source per person in your voice channel",
            ForeColor = TextMuted, AutoSize = true, Location = new Point(22, 50)
        });

        _statusText.Top = 22;
        _statusDot.Top = 23;
        _statusText.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _statusDot.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Controls.Add(_statusText);
        Controls.Add(_statusDot);
        PositionStatus();
    }

    // Keep the dot right next to the text, whatever the text length.
    void PositionStatus()
    {
        var w = TextRenderer.MeasureText(_statusText.Text, _statusText.Font).Width + 8;
        _statusText.Width = w;
        _statusText.Left = ClientSize.Width - 20 - w;
        _statusDot.Left = _statusText.Left - 16;
    }

    Panel NewCard(int y, int height, string title, AnchorStyles anchor)
    {
        var card = new Panel { Bounds = new Rectangle(20, y, CardWidth, height), BackColor = Card, Anchor = anchor };
        card.Controls.Add(new Label
        {
            Text = title, Font = new Font("Segoe UI Semibold", 8F), ForeColor = TextMuted,
            AutoSize = true, Location = new Point(16, 12)
        });
        Controls.Add(card);
        Round(card, 10);
        return card;
    }

    Panel BuildBotCard(int y)
    {
        var card = NewCard(y, 92, "BOT", AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

        _tokenPanel.Bounds = new Rectangle(16, 38, 250, 34);
        _tokenPanel.Controls.Add(_tokenBox);
        Round(_tokenPanel, 8);
        _tokenPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _showToken.Location = new Point(280, 46);
        _showToken.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        _connectBtn.Bounds = new Rectangle(16 + Inner - 108, 38, 108, 34);
        _connectBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        StyleButton(_connectBtn, Accent);

        _botLabel.Location = new Point(16, 46);

        card.Controls.AddRange(new Control[] { _tokenPanel, _showToken, _connectBtn, _botLabel });
        return card;
    }

    Panel BuildChannelCard(int y)
    {
        var card = NewCard(y, 190, "VOICE CHANNEL", AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

        card.Controls.Add(new Label { Text = "Server", ForeColor = TextMuted, AutoSize = true, Location = new Point(16, 36) });
        StyleCombo(card, _guildBox, 56);
        card.Controls.Add(new Label { Text = "Channel", ForeColor = TextMuted, AutoSize = true, Location = new Point(16, 92) });
        StyleCombo(card, _channelBox, 112);

        _startBtn.Bounds = new Rectangle(16, 146, 120, 34);
        _stopBtn.Bounds = new Rectangle(144, 146, 120, 34);
        StyleButton(_startBtn, Green);
        StyleButton(_stopBtn, Red);
        card.Controls.AddRange(new Control[] { _startBtn, _stopBtn });
        return card;
    }

    Panel BuildSourcesCard(int y)
    {
        var card = NewCard(y, 160, "NDI SOURCES", AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        card.Controls.Add(new Label
        {
            Text = "A person appears here the first time they speak", ForeColor = TextMuted,
            AutoSize = true, Location = new Point(110, 12), Font = new Font("Segoe UI", 8.5F)
        });

        _sources.Bounds = new Rectangle(16, 38, Inner, 108);
        _sources.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _sources.Controls.Add(_emptyHint);
        card.Controls.Add(_sources);
        return card;
    }

    void BuildLogCard(int y)
    {
        var height = ClientSize.Height - y - 20;
        var card = NewCard(y, height, "LOG",
            AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
        _log.Bounds = new Rectangle(16, 36, Inner, height - 36 - 14);
        _log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(_log);
        Round(_log, 6);
    }

    void StyleCombo(Panel card, ComboBox c, int y)
    {
        c.Bounds = new Rectangle(16, y, Inner, 30);
        c.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        c.BackColor = Input;
        c.ForeColor = TextMain;
        c.Font = new Font("Segoe UI", 10F);
        card.Controls.Add(c);
        Round(c, 6);
    }

    static void StyleButton(Button b, Color color)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.2f);
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color, 0.1f);
        b.Font = new Font("Segoe UI Semibold", 10F);
        Round(b, 8);
        void Update()
        {
            b.BackColor = b.Enabled ? color : Color.FromArgb(60, 62, 68);
            b.ForeColor = b.Enabled ? Color.White : TextMuted;
            b.Cursor = b.Enabled ? Cursors.Hand : Cursors.Default;
        }
        b.EnabledChanged += (_, _) => Update();
        Update();
    }

    // ---------- helpers ----------

    // Gives a control rounded corners by clipping it to a rounded shape; re-applied on resize.
    static void Round(Control c, int radius)
    {
        void Apply()
        {
            if (c.Width <= 0 || c.Height <= 0) return;
            var d = radius * 2;
            using var path = new GraphicsPath();
            path.AddArc(0, 0, d, d, 180, 90);
            path.AddArc(c.Width - d, 0, d, d, 270, 90);
            path.AddArc(c.Width - d, c.Height - d, d, d, 0, 90);
            path.AddArc(0, c.Height - d, d, d, 90, 90);
            path.CloseFigure();
            var old = c.Region;
            c.Region = new Region(path);
            old?.Dispose();
        }
        c.SizeChanged += (_, _) => Apply();
        Apply();
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            var dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));   // dark title bar (Windows 10 20H1+ / 11)
        }
        catch { /* older Windows: keep the light title bar */ }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string? subIdList);

    // Ask Windows to draw the dropdowns and scrollbars in their dark variants
    // (removes the white frames). If this is not supported, they simply stay light.
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            SetWindowTheme(_guildBox.Handle, "DarkMode_CFD", null);
            SetWindowTheme(_channelBox.Handle, "DarkMode_CFD", null);
            SetWindowTheme(_log.Handle, "DarkMode_Explorer", null);
            SetWindowTheme(_sources.Handle, "DarkMode_Explorer", null);
        }
        catch { /* keep default look */ }
    }

    void SetStatus(string text, Color color)
    {
        _statusDot.ForeColor = color;
        _statusText.Text = text;
        PositionStatus();
    }

    void AddSource(string name)
    {
        _sources.Controls.Remove(_emptyHint);

        var row = new Panel { Width = Inner - 24, Height = 30, BackColor = Input, Margin = new Padding(0, 0, 0, 6) };
        row.Controls.Add(new Label { Text = "●", ForeColor = Green, AutoSize = true, Location = new Point(10, 6) });
        row.Controls.Add(new Label { Text = name, ForeColor = TextMain, AutoSize = true, Location = new Point(30, 5) });
        Round(row, 6);
        _sources.Controls.Add(row);
    }

    void ClearSources()
    {
        foreach (Control c in _sources.Controls.OfType<Control>().ToList())
        {
            _sources.Controls.Remove(c);
            if (c != _emptyHint) c.Dispose();
        }
        _sources.Controls.Add(_emptyHint);
    }

    void UiThread(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke(a); else a();
    }

    void AppendLog(string line) =>
        UiThread(() => _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}"));

    // ---------- behaviour ----------

    async Task ConnectBotAsync()
    {
        var token = _tokenBox.Text.Trim();
        if (token.Length == 0)
        {
            MessageBox.Show("Paste your bot token first.", "Bot token", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _connectBtn.Enabled = false;
        _tokenBox.Enabled = false;
        SetStatus("Connecting...", Amber);
        try
        {
            var client = new DiscordClient(new DiscordConfiguration
            {
                Token = token,
                TokenType = TokenType.Bot,
                Intents = DiscordIntents.AllUnprivileged | DiscordIntents.GuildVoiceStates
            });
            client.UseVoice(new VoiceConfiguration { EnableIncoming = true, EnableDebugLogging = false });
            // Slash commands: global by default (can take a while to appear the first time).
            // Set DISCORD_GUILD_ID to register them on one server instead (appears instantly, handy for testing).
            var commands = client.UseApplicationCommands();
            if (ulong.TryParse(Environment.GetEnvironmentVariable("DISCORD_GUILD_ID"), out var slashGuild))
                commands.RegisterGuildCommands<NdiCommands>(slashGuild);
            else
                commands.RegisterGlobalCommands<NdiCommands>();

            var guildsReady = new TaskCompletionSource();
            client.GuildDownloadCompleted += (_, _) => { guildsReady.TrySetResult(); return Task.CompletedTask; };

            await client.ConnectAsync();
            await Task.WhenAny(guildsReady.Task, Task.Delay(TimeSpan.FromSeconds(30)));
            _client = client;

            _settings.SetToken(token);
            _settings.Save();

            // Token UI is no longer needed: show who we are signed in as instead.
            _tokenPanel.Visible = _showToken.Visible = _connectBtn.Visible = false;
            _botLabel.Text = $"Signed in as {client.CurrentUser?.Username ?? "bot"}";
            _botLabel.Visible = true;

            _guildBox.Items.Clear();
            foreach (var guild in client.Guilds.Values.OrderBy(x => x.Name))
                _guildBox.Items.Add(guild);
            _guildBox.Enabled = true;

            var saved = _guildBox.Items.Cast<DiscordGuild>().ToList().FindIndex(x => x.Id == _settings.GuildId);
            _guildBox.SelectedIndex = saved >= 0 ? saved : (_guildBox.Items.Count > 0 ? 0 : -1);

            SetStatus("Bot online", Green);
            AppendLog("Bot connected. /ndi_start and /ndi_stop also work in Discord.");
        }
        catch (Exception ex)
        {
            AppendLog($"Connect failed: {ex.Message}");
            SetStatus("Connect failed", Red);
            _connectBtn.Enabled = true;
            _tokenBox.Enabled = true;
            MessageBox.Show(ex.Message, "Could not connect", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void FillChannels()
    {
        _channelBox.Items.Clear();
        if (_guildBox.SelectedItem is not DiscordGuild guild) return;

        foreach (var c in guild.Channels.Values.Where(c => c.Type == ChannelType.Voice).OrderBy(c => c.Position))
            _channelBox.Items.Add(c);
        _channelBox.Enabled = _channelBox.Items.Count > 0;

        var saved = _channelBox.Items.Cast<DiscordChannel>().ToList().FindIndex(c => c.Id == _settings.ChannelId);
        _channelBox.SelectedIndex = saved >= 0 ? saved : (_channelBox.Items.Count > 0 ? 0 : -1);
        _startBtn.Enabled = _channelBox.SelectedIndex >= 0 && !Bridge.IsRunning;
    }

    async Task StartAsync()
    {
        if (_channelBox.SelectedItem is not DiscordChannel channel || _guildBox.SelectedItem is not DiscordGuild guild)
            return;

        _startBtn.Enabled = false;
        ClearSources();
        SetStatus("Joining...", Amber);
        try
        {
            _settings.GuildId = guild.Id;
            _settings.ChannelId = channel.Id;
            _settings.Save();

            await Bridge.StartAsync(channel);
            _lockedGuild = guild;
            _lockedChannel = channel;   // selection stays readable but frozen while running
            _stopBtn.Enabled = true;
            SetStatus($"Running in {channel.Name}", Green);
            AppendLog($"Joined '{channel.Name}'.");
        }
        catch (Exception ex)
        {
            AppendLog($"Could not join: {ex.Message}");
            SetStatus("Join failed", Red);
            _startBtn.Enabled = true;
        }
    }

    void StopBridge()
    {
        Bridge.Stop();
        ClearSources();
        _stopBtn.Enabled = false;
        _startBtn.Enabled = _channelBox.SelectedIndex >= 0;
        SetStatus("Stopped", Gray);
        AppendLog("Stopped. NDI sources removed.");
    }

    void Shutdown()
    {
        Bridge.Stop();
        try { _client?.DisconnectAsync().Wait(TimeSpan.FromSeconds(5)); } catch { /* closing anyway */ }
    }
}

// A Button without the dotted focus box.
sealed class FlatButton : Button
{
    protected override bool ShowFocusCues => false;
}
