namespace PesConnector.Ui;

/// <summary>Shared page layout: title, subtitle, scrollable card stack and responsive widths.</summary>
internal abstract class PageBase : UserControl
{
    protected AppServices Services { get; }
    protected FlowLayoutPanel Stack { get; }
    private readonly Label statusNote;

    protected PageBase(AppServices services, string title, string subtitle)
    {
        Services = services;
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        Padding = new Padding(26, 16, 26, 16);

        var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Theme.Background };
        var titleLabel = new Label
        {
            Text = title,
            Font = Theme.PageTitle,
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(0, 2),
        };
        var subtitleLabel = new Label
        {
            Text = subtitle,
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(2, 44),
            UseMnemonic = false,
        };
        header.Controls.Add(titleLabel);
        header.Controls.Add(subtitleLabel);

        statusNote = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Bottom,
            Height = 34,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted,
            Font = Theme.Small,
            Padding = new Padding(2, 0, 0, 0),
            UseMnemonic = false,
        };

        Stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Background,
            Padding = new Padding(0, 2, 6, 8),
        };
        Stack.Resize += (_, _) => FitCards();

        Controls.Add(Stack);
        Controls.Add(statusNote);
        Controls.Add(header);
    }

    /// <summary>Shows a plain local status line. It is never used for invented network results.</summary>
    protected void Note(string text, Color? color = null)
    {
        statusNote.Text = text;
        statusNote.ForeColor = color ?? Theme.Muted;
    }

    protected void FitCards()
    {
        var scrollbar = Stack.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
        var width = Math.Max(320, Stack.ClientSize.Width - Stack.Padding.Horizontal - scrollbar - 4);
        Stack.SuspendLayout();
        foreach (Control control in Stack.Controls)
        {
            if (control is Card card)
            {
                // AutoSize controls the height; the minimum width keeps the card full width.
                if (card.MinimumSize.Width != width) card.MinimumSize = new Size(width, 0);
            }
            else
            {
                control.Width = width;
            }

            WrapLabels(control, Math.Max(240, width - 36));
        }

        foreach (var control in stretches)
        {
            if (!control.IsDisposed) control.Width = Math.Max(160, width - 44);
        }

        Stack.ResumeLayout();
    }

    private readonly List<Control> stretches = [];

    /// <summary>Keeps a wide control (list, field) inside the card width at every window size.</summary>
    protected void StretchToCardWidth(params Control[] controls)
    {
        foreach (var control in controls)
        {
            if (!stretches.Contains(control)) stretches.Add(control);
        }
    }

    /// <summary>Lets long explanatory labels wrap inside the card instead of forcing a horizontal scrollbar.</summary>
    private static void WrapLabels(Control parent, int width)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Label { AutoSize: true } label)
                label.MaximumSize = new Size(width, 0);
            if (child.HasChildren) WrapLabels(child, width);
        }
    }

    /// <summary>Called when the page becomes visible so that real values refresh.</summary>
    protected virtual void RefreshPage() { }

    /// <summary>Diagnostic text for the UI smoke check. It reports measured layout values only.</summary>
    internal string LayoutReport()
    {
        var builder = new System.Text.StringBuilder();
        foreach (Control control in Stack.Controls)
        {
            var preferred = control.GetPreferredSize(new Size(control.Width, 0));
            var childBottom = control.Controls.Cast<Control>().Select(child => child.Bottom).DefaultIfEmpty(0).Max();
            builder.AppendLine(
                $"  {control.GetType().Name} size={control.Width}x{control.Height} " +
                $"preferred={preferred.Width}x{preferred.Height} childBottom={childBottom}");
            foreach (Control child in control.Controls)
                builder.AppendLine($"    {child.GetType().Name} '{child.Text}' bounds={child.Bounds} " +
                                   $"pref={child.GetPreferredSize(Size.Empty)}");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reports layout defects that would clip text or content on this page: a card shorter
    /// than its rows, a label that needs more height than it has, a child wider than its card,
    /// or a horizontal scrollbar. Measured on the live controls, never guessed.
    /// </summary>
    internal IReadOnlyList<string> LayoutProblems()
    {
        var problems = new List<string>();
        if (Stack.HorizontalScroll.Visible) problems.Add("horizontal scrollbar is visible");
        foreach (Control control in Stack.Controls) Visit(control, problems);
        return problems;

        static void Visit(Control control, List<string> problems)
        {
            if (control is Card card && card.Controls.Count > 0)
            {
                var bottom = card.Controls.Cast<Control>().Select(child => child.Bottom).DefaultIfEmpty(0).Max();
                if (bottom > card.Height + 1)
                    problems.Add($"card '{card.Controls[0].Text}' clips rows: child bottom {bottom} > card height {card.Height}");

                var padding = card.Padding;
                var widest = card.Controls.Cast<Control>().Select(child => child.Right).DefaultIfEmpty(0).Max();
                if (widest > card.ClientSize.Width - padding.Right + 1)
                    problems.Add($"card '{card.Controls[0].Text}' clips a wide child: right {widest} > client width {card.ClientSize.Width}");
            }

            if (control is Label { AutoSize: true } label && label.Width > 4 && label.Text.Length > 0)
            {
                var needed = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (needed.Height > label.Height + 2)
                    problems.Add($"label '{Brief(label.Text)}' clips text: needs {needed.Height} px, has {label.Height} px");
            }

            foreach (Control child in control.Controls) Visit(child, problems);
        }

        static string Brief(string text)
        {
            var single = text.Replace('\n', ' ').Trim();
            return single.Length <= 42 ? single : single[..42] + "…";
        }
    }

    /// <summary>
    /// Simulates a higher display scale for the layout check: the page area and its fonts grow
    /// inside the same window, which is the 125 % and 150 % stress case. It is a simulation,
    /// not a real display setting, and is only used by --ui-smoke and --layout-report.
    /// </summary>
    internal void ApplySimulatedScale(float factor)
    {
        Scale(new SizeF(factor, factor));
        ScaleFonts(this, factor);
        FitCards();

        static void ScaleFonts(Control parent, float factor)
        {
            foreach (Control control in parent.Controls)
            {
                var font = control.Font;
                control.Font = new Font(font.FontFamily, font.Size * factor, font.Style, GraphicsUnit.Point);
                ScaleFonts(control, factor);
            }
        }
    }

    public void EnterPage()
    {
        FitCards();
        RefreshPage();
    }

    protected static Label Value(string text, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Theme.Body,
        ForeColor = color ?? Theme.Text,
        Margin = new Padding(0, 2, 0, 6),
        UseMnemonic = false,
    };

    /// <summary>
    /// Shows the steps in a card. The labels are created once and updated in place, because a card
    /// gives every child its own table row and rows are not reclaimed when a child is removed.
    /// Each step shows a text state, not only a color.
    /// </summary>
    protected static void FillGuide(Card card, IReadOnlyList<Session.GuideStep> steps)
    {
        var labels = card.Controls.OfType<Label>().Where(label => label.Tag as string == "guide").ToList();
        while (labels.Count < steps.Count)
        {
            var created = new Label
            {
                Tag = "guide",
                AutoSize = true,
                MaximumSize = new Size(900, 0),
                Font = Theme.Body,
                Margin = new Padding(0, 3, 0, 5),
                UseMnemonic = false,
            };
            card.Controls.Add(created);
            labels.Add(created);
        }

        for (var i = 0; i < labels.Count; i++)
        {
            if (i >= steps.Count)
            {
                labels[i].Visible = false;
                continue;
            }

            var step = steps[i];
            var text = $"{i + 1}. {step.Title} — {step.StateLabel}\n    {step.Detail}";
            if (labels[i].Text != text) labels[i].Text = text;
            labels[i].Visible = true;
            labels[i].ForeColor = step.State switch
            {
                Session.GuideState.Done => Theme.Success,
                Session.GuideState.ToDo => Theme.Cyan,
                Session.GuideState.Blocked => Theme.Warning,
                _ => Theme.Muted,
            };
            labels[i].AccessibleName = $"Step {i + 1}, {step.Title}, {step.StateLabel}";
        }
    }

    protected static Label KeyLabel(string key) => new()
    {
        Text = key,
        AutoSize = true,
        Font = Theme.Small,
        ForeColor = Theme.Muted,
        Margin = new Padding(0, 6, 0, 0),
        UseMnemonic = false,
    };

    protected static TextBox Input(string text, int width = 230)
    {
        var box = new TextBox
        {
            Text = text,
            Width = width,
            BackColor = Theme.SurfaceDeep,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.Body,
        };
        Theme.AttachFocus(box);
        return box;
    }

    protected static Button Primary(string text)
    {
        var button = new Button { Text = text };
        Theme.StylePrimary(button);
        return button;
    }

    protected static Button Ghost(string text)
    {
        var button = new Button { Text = text };
        Theme.StyleGhost(button);
        return button;
    }
}
