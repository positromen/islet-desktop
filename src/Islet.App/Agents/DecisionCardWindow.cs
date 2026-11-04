using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Agents;
using Islet.Platform.Windows;

namespace Islet.App.Agents;

/// <summary>
/// AGT-12/13/14: the decision card under the island. Never takes focus from a click; it activates
/// only when the owner clicks into the note box to type. Every button maps to one documented
/// hook output; closing or timing out means "no decision" (the terminal prompt takes over).
/// </summary>
public sealed class DecisionCardWindow : Window
{
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly IslandPalette _palette;
    private readonly TaskCompletionSource<string?> _result;
    private readonly DateTimeOffset _deadline;
    private readonly TextBlock _countdown;
    private readonly DispatcherTimer _timer;
    private readonly StackPanel _body = new();

    public DecisionCardWindow(IslandPalette palette, TaskCompletionSource<string?> result, DateTimeOffset deadline)
    {
        _palette = palette;
        _result = result;
        _deadline = deadline;
        Title = "Islet decision";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 440;
        UseLayoutRounding = true;
        _countdown = new TextBlock { FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, Margin = new Thickness(0, 10, 0, 0) };
        _timer = UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Tick(), Dispatcher);
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(20, 16, 20, 16),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = _body,
        };
        Loaded += (_, _) =>
        {
            Tick();
            UiTimers.Start(_timer);
        };
        Closed += (_, _) =>
        {
            UiTimers.Stop(_timer);
            _result.TrySetResult(null);
        };
    }

    public void ShowPermission(AgentSession? session, AgentEvent e)
    {
        Header("", $"Allow {e.ToolName ?? "this tool"}?", session?.Project ?? e.Cwd);
        Block(e.Command ?? e.Path ?? e.Pattern ?? "(no details)", e.Cwd);
        var note = NoteBox("Tell Claude why (optional)");
        Buttons(
            ("Approve", true, () => Finish(AgentDecisions.AllowPermission())),
            ("Deny", false, () => Finish(AgentDecisions.DenyPermission(note.Text))),
            ("Answer in terminal", false, () => Finish(null)));
        _body.Children.Add(_countdown);
    }

    public void ShowQuestions(AgentSession? session, string payload)
    {
        var questions = AgentDecisions.Questions(payload);
        Header("", questions.Count == 1 ? "Claude has a question" : $"Claude has {questions.Count} questions", session?.Project);
        var answers = new Dictionary<string, string>();
        var send = new Button();
        foreach (var q in questions)
        {
            _body.Children.Add(new TextBlock { Text = q.Text, FontFamily = TextFont, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6) });
            var chosen = new HashSet<string>();
            var options = new WrapPanel();
            foreach (var (label, description) in q.Options)
            {
                var toggle = Chip(label, description);
                System.Windows.Automation.AutomationProperties.SetHelpText(toggle, description ?? string.Empty);
                toggle.Checked += (_, _) =>
                {
                    if (!q.MultiSelect)
                    {
                        chosen.Clear();
                        foreach (var other in options.Children.OfType<ToggleButton>().Where(t => t != toggle))
                        {
                            other.IsChecked = false;
                        }
                    }

                    chosen.Add(label);
                    Update();
                };
                toggle.Unchecked += (_, _) =>
                {
                    chosen.Remove(label);
                    Update();
                };
                options.Children.Add(toggle);
            }

            _body.Children.Add(options);

            void Update()
            {
                if (chosen.Count == 0)
                {
                    answers.Remove(q.Text);
                }
                else
                {
                    answers[q.Text] = string.Join(", ", q.Options.Select(o => o.Label).Where(chosen.Contains));
                }

                send.IsEnabled = answers.Count == questions.Count;
            }
        }

        var row = Buttons(
            ("Send answer", true, () => Finish(AgentDecisions.AnswerQuestions(payload, answers))),
            ("Answer in terminal", false, () => Finish(AgentDecisions.AskInTerminal())));
        send = (Button)row.Children[0];
        send.IsEnabled = false;
        _body.Children.Add(_countdown);
    }

    public void ShowPlan(AgentSession? session, AgentEvent e)
    {
        Header("", "Approve this plan?", session?.Project);
        var plan = new TextBlock { Text = e.Plan ?? "(The plan is empty.)", FontFamily = TextFont, FontSize = 13, Foreground = _palette.TextPrimary, TextWrapping = TextWrapping.Wrap };
        _body.Children.Add(new Border
        {
            Background = _palette.Raised,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 10, 0, 0),
            Child = new ScrollViewer { Content = plan, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        });
        var note = NoteBox("What should change? (optional)");
        Buttons(
            ("Approve", true, () => Finish(AgentDecisions.ApprovePlan())),
            ("Keep planning", false, () => Finish(AgentDecisions.KeepPlanning(note.Text))),
            ("Answer in terminal", false, () => Finish(AgentDecisions.AskInTerminal())));
        _body.Children.Add(_countdown);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(new WindowInteropHelper(this).Handle, clickThrough: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Finish(null);
        }
    }

    private void Header(string glyph, string title, string? project)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        row.Children.Add(new TextBlock { Text = title, FontFamily = DisplayFont, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        _body.Children.Add(row);
        if (project is not null)
        {
            _body.Children.Add(new TextBlock { Text = project, FontFamily = TextFont, FontSize = 12, Foreground = _palette.TextSecondary, Margin = new Thickness(26, 2, 0, 0) });
        }
    }

    private void Block(string text, string? cwd)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = text, FontFamily = TextFont, FontSize = 13, Foreground = _palette.TextPrimary, TextWrapping = TextWrapping.Wrap });
        if (cwd is not null)
        {
            content.Children.Add(new TextBlock { Text = $"in {cwd}", FontFamily = TextFont, FontSize = 11, Foreground = _palette.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        }

        _body.Children.Add(new Border { Background = _palette.Raised, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 10, 0, 0), Child = new ScrollViewer { Content = content, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
    }

    private TextBox NoteBox(string placeholder)
    {
        var box = new TextBox { FontFamily = TextFont, FontSize = 13, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(10, 6, 10, 6), TextWrapping = TextWrapping.Wrap, MaxLength = 500 };
        System.Windows.Automation.AutomationProperties.SetName(box, placeholder);
        box.ToolTip = placeholder;
        box.Tag = placeholder;

        // The card never takes focus from a click, except here: typing needs the keyboard.
        box.PreviewMouseLeftButtonDown += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            WindowStyles.AllowActivation(hwnd);
            Islet.Platform.Windows.Focus.Give(hwnd);
            box.Focus();
        };
        _body.Children.Add(new TextBlock { Text = placeholder, FontFamily = TextFont, FontSize = 12, Foreground = _palette.TextSecondary, Margin = new Thickness(0, 12, 0, 0) });
        _body.Children.Add(box);
        return box;
    }

    /// <summary>An answer option: raised when off, the island accent with black text when chosen (not the Windows accent).</summary>
    private ToggleButton Chip(string label, string? description)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);

        var toggle = new ToggleButton
        {
            Content = label,
            ToolTip = description,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(14, 6, 14, 6),
            FontFamily = TextFont,
            FontSize = 13,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            Template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = border },
        };
        var accent = new SolidColorBrush(_palette.Accent);
        accent.Freeze();

        void Paint()
        {
            var on = toggle.IsChecked == true;
            toggle.Background = on ? accent : _palette.Raised;
            toggle.BorderBrush = on ? accent : toggle.IsMouseOver ? _palette.TextSecondary : _palette.Stroke;
            toggle.Foreground = on ? _palette.OnAccent : _palette.TextPrimary;
            toggle.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }

        Paint();
        toggle.Checked += (_, _) => Paint();
        toggle.Unchecked += (_, _) => Paint();
        toggle.MouseEnter += (_, _) => Paint();
        toggle.MouseLeave += (_, _) => Paint();
        return toggle;
    }

    private StackPanel Buttons(params (string Label, bool Primary, Action Click)[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (label, primary, click) in buttons)
        {
            var button = new Wpf.Ui.Controls.Button
            {
                Content = label,
                Appearance = primary ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(16, 7, 16, 7),
                FontFamily = TextFont,
                FontSize = 13,
            };
            if (primary)
            {
                // The island's accent, not the system one: the card belongs to the island (DESIGN.md §2.1).
                var accent = new SolidColorBrush(_palette.Accent);
                accent.Freeze();
                button.MouseOverBorderBrush = Brushes.Transparent;
                button.FontWeight = FontWeights.SemiBold;

                // Accent only while it can be pressed; disabled it reads as a quiet raised button.
                void Paint()
                {
                    var fill = button.IsEnabled ? accent : _palette.Raised;
                    button.Background = fill;
                    button.MouseOverBackground = fill;
                    button.PressedBackground = fill;
                    button.Foreground = button.IsEnabled ? _palette.OnAccent : _palette.TextSecondary;
                }

                Paint();
                button.IsEnabledChanged += (_, _) => Paint();
            }

            button.Click += (_, _) => click();
            row.Children.Add(button);
        }

        _body.Children.Add(row);
        return row;
    }

    private void Tick()
    {
        var left = Math.Max(0, (int)Math.Ceiling((_deadline - DateTimeOffset.UtcNow).TotalSeconds));
        _countdown.Text = string.Create(CultureInfo.InvariantCulture, $"If you don't answer in {left} s, the terminal asks instead.");
    }

    private void Finish(string? output)
    {
        _result.TrySetResult(output);
        Close();
    }
}
