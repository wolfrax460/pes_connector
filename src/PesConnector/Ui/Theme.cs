using System.Drawing.Drawing2D;

namespace PesConnector.Ui;

/// <summary>Palette and control styling taken from the supplied design references.</summary>
internal static class Theme
{
    public static readonly Color Background = ColorTranslator.FromHtml("#081525");
    public static readonly Color Surface = ColorTranslator.FromHtml("#10243A");
    public static readonly Color SurfaceDeep = ColorTranslator.FromHtml("#0D1D30");
    public static readonly Color Blue = ColorTranslator.FromHtml("#087AFF");
    public static readonly Color Cyan = ColorTranslator.FromHtml("#27C5FF");
    public static readonly Color Text = ColorTranslator.FromHtml("#F4F8FF");
    public static readonly Color Muted = ColorTranslator.FromHtml("#9BB2CC");
    public static readonly Color NavText = ColorTranslator.FromHtml("#AEC9E5");
    public static readonly Color Border = ColorTranslator.FromHtml("#244463");
    public static readonly Color Success = ColorTranslator.FromHtml("#37DA79");
    public static readonly Color Warning = ColorTranslator.FromHtml("#F2B544");
    public static readonly Color Danger = ColorTranslator.FromHtml("#F26D6D");
    public static readonly Color Pitch = ColorTranslator.FromHtml("#15553E");

    /// <summary>Field background while a text box or drop-down has keyboard focus.</summary>
    public static readonly Color FocusSurface = ColorTranslator.FromHtml("#14304D");

    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font Small = new("Segoe UI", 8.75f);
    public static readonly Font Bold = new("Segoe UI", 9.75f, FontStyle.Bold);
    public static readonly Font CardTitle = new("Segoe UI", 11.5f, FontStyle.Bold);
    public static readonly Font PageTitle = new("Segoe UI", 20f, FontStyle.Bold);
    public static readonly Font Display = new("Segoe UI", 25f, FontStyle.Bold);
    public static readonly Font Mono = new("Consolas", 9.5f);

    /// <summary>
    /// Primary action button. The fill is darker than <see cref="Blue"/> so that white label text
    /// reaches 5.24:1 contrast; the brighter blue is kept for accents and the hover state.
    /// </summary>
    public static void StylePrimary(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = ColorTranslator.FromHtml("#0663D6");
        button.ForeColor = Text;
        button.Font = Bold;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = ColorTranslator.FromHtml("#0A5FCB");
        button.FlatAppearance.MouseDownBackColor = ColorTranslator.FromHtml("#0057B8");
        button.Cursor = Cursors.Hand;
        button.AutoSize = true;
        button.MinimumSize = new Size(120, 36);
        button.Padding = new Padding(12, 4, 12, 6);
        button.UseVisualStyleBackColor = false;
        AttachFocus(button);
    }

    public static void StyleGhost(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = Surface;
        button.ForeColor = Text;
        button.Font = Body;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = ColorTranslator.FromHtml("#16314F");
        button.Cursor = Cursors.Hand;
        button.AutoSize = true;
        button.MinimumSize = new Size(120, 34);
        button.Padding = new Padding(10, 3, 10, 5);
        button.UseVisualStyleBackColor = false;
        AttachFocus(button);
    }

    public static void StyleInput(Control control)
    {
        control.BackColor = SurfaceDeep;
        control.ForeColor = Text;
        control.Font = Body;
    }

    /// <summary>
    /// Gives a control a visible keyboard focus cue: a cyan ring on buttons, a lighter field on
    /// text boxes and drop-downs. The cue is local only and never changes the layout.
    /// </summary>
    public static void AttachFocus(Control control)
    {
        if (control is Button button)
        {
            var width = button.FlatAppearance.BorderSize;
            var color = button.FlatAppearance.BorderColor;
            button.GotFocus += (_, _) =>
            {
                button.FlatAppearance.BorderSize = Math.Max(2, width);
                button.FlatAppearance.BorderColor = Cyan;
                button.Invalidate();
            };
            button.LostFocus += (_, _) =>
            {
                button.FlatAppearance.BorderSize = width;
                button.FlatAppearance.BorderColor = color;
                button.Invalidate();
            };
            return;
        }

        if (control is TextBox or ComboBox)
        {
            control.GotFocus += (_, _) => control.BackColor = FocusSurface;
            control.LostFocus += (_, _) => control.BackColor = SurfaceDeep;
        }
    }

    public static Label TextLabel(string text, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = color ?? Theme.Text,
        Font = Body,
        Margin = new Padding(0, 2, 0, 2),
        UseMnemonic = false,
    };

    public static Label MutedLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Muted,
        Font = Small,
        Margin = new Padding(0, 2, 0, 4),
        UseMnemonic = false,
    };

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var size = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, size, size, 180, 90);
        path.AddArc(bounds.Right - size, bounds.Top, size, size, 270, 90);
        path.AddArc(bounds.Right - size, bounds.Bottom - size, size, size, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - size, size, size, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// A card with the design's thin border. It is a one-column table so that every row is
/// measured before the card decides its height. Nested rows therefore never clip.
/// </summary>
internal sealed class Card : TableLayoutPanel
{
    public Card(string title, string? subtitle = null)
    {
        ColumnCount = 1;
        RowCount = 0;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Surface;
        Padding = new Padding(16, 13, 16, 15);
        Margin = new Padding(0, 0, 0, 12);
        DoubleBuffered = true;

        var heading = new Label
        {
            Text = title,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = Theme.Cyan,
            Font = Theme.CardTitle,
            Margin = new Padding(0, 0, 0, subtitle is null ? 6 : 2),
            UseMnemonic = false,
        };
        Controls.Add(heading);
        if (subtitle is not null)
        {
            var note = Theme.MutedLabel(subtitle);
            note.Anchor = AnchorStyles.Left;
            Controls.Add(note);
        }
    }

    /// <summary>Places every new child in its own row, so callers keep using Controls.Add.</summary>
    protected override ControlCollection CreateControlsInstance() => new CardCollection(this);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private sealed class CardCollection(Card owner) : TableLayoutControlCollection(owner)
    {
        public override void Add(Control? value)
        {
            if (value is null) return;
            owner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            owner.RowCount = owner.RowStyles.Count;
            base.Add(value);
            owner.SetCellPosition(value, new TableLayoutPanelCellPosition(0, owner.RowCount - 1));
        }
    }
}

/// <summary>Row helper. A table nests reliably inside an auto-sized card.</summary>
internal static class Row
{
    public static TableLayoutPanel Of(params Control[] controls)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = Math.Max(1, controls.Length),
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 4, 0, 4),
            BackColor = Color.Transparent,
        };
        foreach (var control in controls)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            control.Margin = new Padding(0, 0, 8, 0);
            row.Controls.Add(control);
        }

        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return row;
    }
}

/// <summary>Dark drop-down list that follows the design palette.</summary>
internal sealed class DarkComboBox : ComboBox
{
    public DarkComboBox(bool editable = false)
    {
        DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.SurfaceDeep;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        ItemHeight = 21;
        Theme.AttachFocus(this);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(selected ? Theme.Surface : Theme.SurfaceDeep);
        e.Graphics.FillRectangle(background, e.Bounds);
        var text = GetItemText(Items[e.Index]);
        TextRenderer.DrawText(e.Graphics, text, Theme.Body,
            new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
            Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}
