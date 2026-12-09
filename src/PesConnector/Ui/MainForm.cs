using PesConnector.Input;
using PesConnector.Pages;

namespace PesConnector.Ui;

internal sealed class MainForm : Form
{
    private readonly AppServices services;
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly FlowLayoutPanel nav = new()
    {
        Dock = DockStyle.Left,
        Width = 220,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        BackColor = Theme.SurfaceDeep,
        Padding = new Padding(0, 7, 0, 0),
    };
    private readonly Label statusLabel = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.Muted,
        Font = Theme.Small,
        Padding = new Padding(16, 0, 0, 0),
        UseMnemonic = false,
    };
    private readonly Label headerStatus = new()
    {
        AutoSize = false,
        Width = 380,
        Dock = DockStyle.Right,
        TextAlign = ContentAlignment.MiddleRight,
        ForeColor = Theme.Muted,
        Font = Theme.Small,
        Padding = new Padding(0, 0, 20, 0),
        UseMnemonic = false,
    };
    private readonly Dictionary<string, PageBase> pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NavButton> navButtons = new(StringComparer.Ordinal);
    private PageBase? current;

    public MainForm(AppServices services)
    {
        this.services = services;
        Text = "PES Connector — offline local play companion";
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1200, 720);
        MinimumSize = new Size(980, 600);
        KeyPreview = true;

        BuildChrome();
        RegisterPages();

        nav.Resize += (_, _) => ResizeNav();
        services.Changed += (_, _) => UpdateStatus();
        Navigate("home");
        UpdateStatus();
    }

    private void BuildChrome()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Theme.Surface };
        var mark = new LogoControl { Location = new Point(22, 15), Size = new Size(36, 36) };
        var name = new Label
        {
            Text = "PES",
            AutoSize = true,
            Font = new Font("Segoe UI", 17f, FontStyle.Bold),
            ForeColor = Theme.Text,
            Location = new Point(70, 18),
        };
        var nameAccent = new Label
        {
            Text = "CONNECTOR",
            AutoSize = true,
            Font = new Font("Segoe UI", 17f, FontStyle.Bold),
            ForeColor = Theme.Cyan,
            Location = new Point(122, 18),
        };
        header.Controls.AddRange([mark, name, nameAccent, headerStatus]);

        var statusBar = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = Theme.SurfaceDeep };
        statusBar.Controls.Add(statusLabel);
        Controls.Add(content);
        Controls.Add(nav);
        Controls.Add(statusBar);
        Controls.Add(header);

        // The keyboard reaches the page navigation first, then the page content.
        nav.TabIndex = 0;
        content.TabIndex = 1;
    }

    private void RegisterPages()
    {
        Add("home", "Home", new HomePage(services, Navigate));
        Add("host", "Host match", new HostPage(services));
        Add("join", "Join match", new JoinPage(services));
        Add("setup", "Game setup", new SetupPage(services));
        Add("controllers", "Controllers", new ControllersPage(services));
        Add("network", "Network status", new NetworkPage(services));
        Add("settings", "Settings", new SettingsPage(services));
        Add("about", "About", new AboutPage(services));

        void Add(string key, string label, PageBase page)
        {
            pages[key] = page;
            page.Visible = false;
            content.Controls.Add(page);

            var button = new NavButton(label);
            button.Click += (_, _) => Navigate(key);
            nav.Controls.Add(button);
            navButtons[key] = button;
        }

        ResizeNav();
    }

    private void ResizeNav()
    {
        var width = Math.Max(120, nav.ClientSize.Width - nav.Padding.Horizontal);
        foreach (Control control in nav.Controls)
        {
            control.Width = width;
            control.Height = 42;
        }
    }

    public IReadOnlyList<string> PageKeys => pages.Keys.ToArray();

    internal string LayoutReport()
    {
        var builder = new System.Text.StringBuilder();
        foreach (var (key, page) in pages)
        {
            builder.AppendLine($"[{key}]");
            builder.Append(page.LayoutReport());
        }

        return builder.ToString();
    }

    /// <summary>Measured layout text for one page, used after that page has been navigated to.</summary>
    internal string Report(string key) => pages.TryGetValue(key, out var page) ? page.LayoutReport() : string.Empty;

    /// <summary>
    /// Simulates a higher display scale for the layout check: the same window, with every page
    /// and its fonts enlarged. It is the 125 % and 150 % stress case, not a real display setting.
    /// </summary>
    internal void ScaleContent(float factor)
    {
        foreach (var page in pages.Values) page.ApplySimulatedScale(factor);
    }

    /// <summary>
    /// Walks every page in tab order and reports interactive controls that have no accessible
    /// name, or that are unreachable by keyboard. Checked on the live controls by --ui-smoke.
    /// </summary>
    internal string AccessibilityReport(out int problems)
    {
        var builder = new System.Text.StringBuilder();
        var found = 0;
        foreach (var (key, page) in pages)
        {
            builder.AppendLine($"[{key}]");
            var step = 0;
            Walk(page);
            continue;

            void Walk(Control parent)
            {
                foreach (var control in parent.Controls.Cast<Control>().OrderBy(child => child.TabIndex))
                {
                    if (IsInteractive(control))
                    {
                        var issue = string.Empty;
                        var name = control.AccessibleName;
                        if (control is not Button && string.IsNullOrWhiteSpace(name))
                        {
                            issue += " MISSING-NAME";
                            found++;
                        }

                        if (!control.TabStop)
                        {
                            issue += " NOT-IN-TAB-ORDER";
                            found++;
                        }

                        builder.AppendLine($"  {++step:00} {control.GetType().Name} " +
                                           $"'{Brief(control.Text)}' name='{name}'{issue}");
                    }

                    if (control.HasChildren) Walk(control);
                }
            }
        }

        problems = found;
        return builder.ToString();

        static bool IsInteractive(Control control) =>
            control is TextBox or ComboBox or Button or CheckBox or TrackBar or ListView;

        static string Brief(string? text)
        {
            var single = (text ?? string.Empty).Replace('\n', ' ').Trim();
            return single.Length <= 40 ? single : single[..40] + "…";
        }
    }

    /// <summary>Measured layout defects on one page, prefixed with the page key.</summary>
    internal IReadOnlyList<string> LayoutProblems(string key)
    {
        if (!pages.TryGetValue(key, out var page)) return [];
        return page.LayoutProblems().Select(problem => $"[{key}] {problem}").ToArray();
    }

    public void Navigate(string key)
    {
        if (!pages.TryGetValue(key, out var page)) return;
        if (current is not null) current.Visible = false;
        current = page;
        page.Visible = true;
        page.BringToFront();
        page.EnterPage();
        foreach (var (name, button) in navButtons)
            button.Active = name == key;
        nav.Invalidate(true);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        statusLabel.Text = services.Status;

        var adapter = services.SelectedAdapter();
        var probe = services.Probe is null ? "probe off" : "probe listening";
        var session = services.Host is not null
            ? services.Host.State == Session.RoomState.Connected ? "guest paired" : "room open"
            : services.Guest is not null
                ? "paired to host"
                : "no session";
        headerStatus.Text = $"{(adapter is null ? "no local adapter" : adapter.Address.ToString())} · {probe} · {session}";
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!services.Settings.NeutralizeOnFocusLoss) return;
        services.Keys?.ReleaseAll();
        services.Guest?.Submit(GamepadState.Neutral);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        services.Dispose();
        base.OnFormClosed(e);
    }
}

internal sealed class LogoControl : Control
{
    public LogoControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        RectangleF bounds = new(1, 1, Width - 2, Height - 2);
        LogoMark.Draw(e.Graphics, bounds);
    }
}

