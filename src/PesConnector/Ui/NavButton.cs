namespace PesConnector.Ui;

internal sealed class NavButton : Button
{
    private bool active;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => active;
        set
        {
            active = value;
            BackColor = value ? Theme.Surface : Theme.SurfaceDeep;
            ForeColor = value ? Theme.Cyan : Theme.NavText;
            Font = value ? Theme.Bold : Theme.Body;
            Invalidate();
        }
    }

    public NavButton(string text)
    {
        Text = text;
        Height = 42;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = ColorTranslator.FromHtml("#16314F");
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(18, 0, 0, 0);
        BackColor = Theme.SurfaceDeep;
        ForeColor = Theme.NavText;
        Font = Theme.Body;
        UseVisualStyleBackColor = false;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleName = text;
        Margin = new Padding(0);
    }
}
