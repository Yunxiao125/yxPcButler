using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace YxPcButler
{
    public class GlowTextControl : Grid
    {
        private readonly System.Windows.Shapes.Path _haloPath = new System.Windows.Shapes.Path();
        private readonly System.Windows.Shapes.Path _mainPath = new System.Windows.Shapes.Path();
        private string _text = "";
        private double _fontSize = 20;
        private FontWeight _fontWeight = FontWeights.Bold;
        private string _themeKey = "holywhite";
        private string _fontKey = "brush";
        private string _customColor = "";
        private double _strokeScale = 1.0;
        private bool _forceEnFont;
        private bool _forceSilverBlackCore;

        public GlowTextControl(string text, double fontSize, FontWeight weight, double strokeScale, bool forceEnFont, bool forceSilverBlackCore)
        {
            _text = text ?? "";
            _fontSize = fontSize;
            _fontWeight = weight;
            _strokeScale = strokeScale;
            _forceEnFont = forceEnFont;
            _forceSilverBlackCore = forceSilverBlackCore;
            IsHitTestVisible = false;
            ClipToBounds = false;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;

            _haloPath.StrokeLineJoin = PenLineJoin.Round;
            _haloPath.StrokeStartLineCap = PenLineCap.Round;
            _haloPath.StrokeEndLineCap = PenLineCap.Round;

            _mainPath.StrokeLineJoin = PenLineJoin.Round;
            _mainPath.StrokeStartLineCap = PenLineCap.Round;
            _mainPath.StrokeEndLineCap = PenLineCap.Round;

            Children.Add(_haloPath);
            Children.Add(_mainPath);
        }

        public GlowTextControl(string text, double fontSize, FontWeight weight, double strokeScale)
            : this(text, fontSize, weight, strokeScale, false, false) { }

        public GlowTextControl(string text, double fontSize, FontWeight weight)
            : this(text, fontSize, weight, 1.0, false, false) { }

        public string Text
        {
            get { return _text; }
            set
            {
                string next = value ?? "";
                if (_text == next) return;
                _text = next;
                Rebuild();
            }
        }

        public void SetThemeAndFont(string themeKey, string fontKey, string customColor)
        {
            _themeKey = themeKey ?? "holywhite";
            _fontKey = fontKey ?? "brush";
            _customColor = customColor ?? "";
            Rebuild();
        }

        public void Rebuild()
        {
            if (string.IsNullOrEmpty(_text))
            {
                _haloPath.Data = null;
                _mainPath.Data = null;
                Width = 0;
                Height = 0;
                return;
            }

            string effectiveTheme = _forceSilverBlackCore
                ? "bombarda"
                : ((!string.IsNullOrEmpty(_customColor) && ThemeManager.Palettes.ContainsKey(_customColor))
                    ? _customColor
                    : _themeKey);

            ThemeManager.Palette pal = ThemeManager.GetPalette(effectiveTheme);
            FontFamily ff = _forceEnFont ? ThemeManager.BuildDisplayEnFont() : ThemeManager.BuildFontFamily(_fontKey);
            Typeface tf = new Typeface(ff, FontStyles.Normal, _fontWeight, FontStretches.Normal);
            FormattedText ft = new FormattedText(
                _text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                tf,
                _fontSize,
                Brushes.White,
                1.0);

            Geometry geo = ft.BuildGeometry(new Point(0, 0));
            geo.Freeze();

            double stroke = Math.Max(0.45, Math.Min(1.75, _fontSize * 0.036)) * _strokeScale;
            Color cCore = pal.GlowCore;
            Color cStroke = pal.GlowStroke;
            Color cHalo = pal.GlowHalo;
            bool darkCore = pal.DarkCoreGlow;

            Color custom;
            if (!_forceSilverBlackCore && !ThemeManager.Palettes.ContainsKey(_customColor ?? "") && ThemeManager.TryParseColor(_customColor, out custom))
            {
                cCore = (Color)ColorConverter.ConvertFromString("#08090B");
                cStroke = custom;
                cHalo = custom;
                darkCore = true;
            }
            if (_forceSilverBlackCore)
            {
                cCore = (Color)ColorConverter.ConvertFromString("#08090B");
                cStroke = (Color)ColorConverter.ConvertFromString("#F4F7FA");
                cHalo = (Color)ColorConverter.ConvertFromString("#98BCC4");
                darkCore = true;
            }

            SolidColorBrush haloBrush = new SolidColorBrush(cHalo); haloBrush.Freeze();
            SolidColorBrush strokeBrush = new SolidColorBrush(cStroke); strokeBrush.Freeze();
            SolidColorBrush coreBrush = new SolidColorBrush(cCore); coreBrush.Freeze();

            double haloBlur = Math.Max(2.0, Math.Min(7.0, _fontSize * 0.12));
            double rimBlur = Math.Max(1.6, Math.Min(6.0, _fontSize * 0.09));

            _haloPath.Data = geo;
            _haloPath.Stroke = haloBrush;
            _haloPath.StrokeThickness = stroke * 1.35;
            _haloPath.Fill = null;
            _haloPath.Opacity = darkCore ? 0.58 : 0.4;
            _haloPath.Effect = new BlurEffect { Radius = haloBlur };

            _mainPath.Data = geo;
            _mainPath.Fill = coreBrush;
            _mainPath.Stroke = strokeBrush;
            _mainPath.StrokeThickness = stroke;
            _mainPath.Effect = new DropShadowEffect
            {
                Color = cHalo,
                BlurRadius = rimBlur,
                ShadowDepth = 0,
                Opacity = darkCore ? 0.65 : 0.42,
            };

            Width = Math.Ceiling(ft.Width) + 8;
            Height = Math.Ceiling(ft.Height) + 6;
        }
    }

    /// <summary>
    /// Crisp circular donut ring gauge (CPU / RAM / Disk / Health Score).
    /// </summary>
    public class RingGaugeControl : Grid
    {
        private readonly double _size;
        private readonly double _stroke;
        private readonly System.Windows.Shapes.Path _arcPath = new System.Windows.Shapes.Path();
        private readonly System.Windows.Shapes.Path _spinArc = new System.Windows.Shapes.Path();
        private readonly RotateTransform _spinRotate = new RotateTransform();
        private readonly TextBlock _valText = new TextBlock();
        private readonly TextBlock _subText = new TextBlock();
        private bool _isSpinning;

        public RingGaugeControl(double size, double stroke, double valFontSize)
        {
            _size = size;
            _stroke = stroke;
            Width = size;
            Height = size;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;

            Ellipse innerFill = new Ellipse
            {
                Width = size - stroke * 1.6,
                Height = size - stroke * 1.6,
                Opacity = 0.45,
            };
            innerFill.SetResourceReference(Shape.FillProperty, "AccentSoftBrush");
            Children.Add(innerFill);

            Ellipse track = new Ellipse
            {
                Width = size - stroke,
                Height = size - stroke,
                StrokeThickness = stroke,
            };
            track.SetResourceReference(Shape.StrokeProperty, "Surface2Brush");
            Children.Add(track);

            _arcPath.StrokeThickness = stroke;
            _arcPath.StrokeStartLineCap = PenLineCap.Round;
            _arcPath.StrokeEndLineCap = PenLineCap.Round;
            _arcPath.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            Children.Add(_arcPath);

            // Dual opposing comet sweep arcs sized to exact full canvas so RotateTransform spins dead-center
            double r = (_size - _stroke) / 2.0;
            double cx = _size / 2.0;
            double cy = _size / 2.0;
            PathGeometry spg = new PathGeometry();

            double a1End = (130.0 - 90.0) * Math.PI / 180.0;
            PathFigure pf1 = new PathFigure { StartPoint = new Point(cx, cy - r) };
            pf1.Segments.Add(new ArcSegment
            {
                Point = new Point(cx + r * Math.Cos(a1End), cy + r * Math.Sin(a1End)),
                Size = new Size(r, r),
                IsLargeArc = false,
                SweepDirection = SweepDirection.Clockwise,
            });
            spg.Figures.Add(pf1);

            double a2Start = (180.0 - 90.0) * Math.PI / 180.0;
            double a2End = (265.0 - 90.0) * Math.PI / 180.0;
            PathFigure pf2 = new PathFigure { StartPoint = new Point(cx + r * Math.Cos(a2Start), cy + r * Math.Sin(a2Start)) };
            pf2.Segments.Add(new ArcSegment
            {
                Point = new Point(cx + r * Math.Cos(a2End), cy + r * Math.Sin(a2End)),
                Size = new Size(r, r),
                IsLargeArc = false,
                SweepDirection = SweepDirection.Clockwise,
            });
            spg.Figures.Add(pf2);

            _spinArc.Width = _size;
            _spinArc.Height = _size;
            _spinArc.Stretch = Stretch.None;
            _spinArc.Data = spg;
            _spinArc.StrokeThickness = stroke + 0.8;
            _spinArc.StrokeStartLineCap = PenLineCap.Round;
            _spinArc.StrokeEndLineCap = PenLineCap.Round;
            _spinArc.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            _spinRotate.CenterX = cx;
            _spinRotate.CenterY = cy;
            _spinArc.RenderTransform = _spinRotate;
            _spinArc.Visibility = Visibility.Collapsed;
            Children.Add(_spinArc);

            StackPanel center = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            _valText.Text = "--";
            _valText.FontSize = valFontSize;
            _valText.FontWeight = FontWeights.Bold;
            _valText.HorizontalAlignment = HorizontalAlignment.Center;
            _valText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            center.Children.Add(_valText);

            _subText.Text = "";
            _subText.FontSize = Math.Max(8.2, valFontSize * 0.56);
            _subText.HorizontalAlignment = HorizontalAlignment.Center;
            _subText.Margin = new Thickness(0, -1, 0, 0);
            _subText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            center.Children.Add(_subText);

            Children.Add(center);
        }

        public void SetSpinning(bool spinning)
        {
            if (_isSpinning == spinning) return;
            _isSpinning = spinning;
            if (spinning)
            {
                _arcPath.Opacity = 0.16;
                _spinArc.Visibility = Visibility.Visible;
                DoubleAnimation anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(680)))
                {
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                _spinRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
            }
            else
            {
                _spinRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                _spinRotate.Angle = 0;
                _spinArc.Visibility = Visibility.Collapsed;
                _arcPath.Opacity = 1.0;
            }
        }

        public void SetValue(double percent, string displayText, string subText, bool highIsGood)
        {
            double clamped = Math.Max(0, Math.Min(100, percent));
            _valText.Text = displayText ?? (Math.Round(clamped).ToString() + "%");
            _subText.Text = subText ?? "";
            _subText.Visibility = string.IsNullOrEmpty(subText) ? Visibility.Collapsed : Visibility.Visible;

            if (clamped <= 0.1)
            {
                _arcPath.Data = null;
                return;
            }
            double angle = clamped >= 100 ? 359.6 : (clamped * 3.6);
            double r = (_size - _stroke) / 2.0;
            double cx = _size / 2.0;
            double cy = _size / 2.0;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            Point start = new Point(cx, cy - r);
            Point end = new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));

            PathFigure pf = new PathFigure { StartPoint = start };
            pf.Segments.Add(new ArcSegment
            {
                Point = end,
                Size = new Size(r, r),
                IsLargeArc = angle > 180.0,
                SweepDirection = SweepDirection.Clockwise,
            });
            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(pf);
            _arcPath.Data = pg;

            if (highIsGood)
                _arcPath.SetResourceReference(Shape.StrokeProperty, clamped >= 85 ? "GoodBrush" : (clamped >= 60 ? "WarnBrush" : "BadBrush"));
            else
                _arcPath.SetResourceReference(Shape.StrokeProperty, clamped >= 90 ? "BadBrush" : (clamped >= 76 ? "WarnBrush" : "AccentBrush"));
        }
    }

    /// <summary>
    /// Compact rotating arc spinner for boost buttons.
    /// </summary>
    public class SpinIndicatorControl : Grid
    {
        private readonly RotateTransform _rot = new RotateTransform();

        public SpinIndicatorControl(double size, double stroke, Brush brush)
        {
            Width = size;
            Height = size;
            VerticalAlignment = VerticalAlignment.Center;

            Ellipse bg = new Ellipse
            {
                Width = size - stroke,
                Height = size - stroke,
                Stroke = brush,
                StrokeThickness = stroke,
                Opacity = 0.28,
            };
            Children.Add(bg);

            double r = (size - stroke) / 2.0;
            double cx = size / 2.0;
            double cy = size / 2.0;
            double rad = (105.0 - 90.0) * Math.PI / 180.0;
            PathFigure pf = new PathFigure { StartPoint = new Point(cx, cy - r) };
            pf.Segments.Add(new ArcSegment
            {
                Point = new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad)),
                Size = new Size(r, r),
                IsLargeArc = false,
                SweepDirection = SweepDirection.Clockwise,
            });
            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(pf);
            System.Windows.Shapes.Path arc = new System.Windows.Shapes.Path
            {
                Data = pg,
                Stroke = brush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            _rot.CenterX = cx;
            _rot.CenterY = cy;
            arc.RenderTransform = _rot;
            Children.Add(arc);

            Loaded += (s, e) =>
            {
                DoubleAnimation anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(720)))
                {
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                _rot.BeginAnimation(RotateTransform.AngleProperty, anim);
            };
            Unloaded += (s, e) => _rot.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }

    /// <summary>
    /// Microsoft PC Manager style vertical capsule bar (e.g. 64% 内存 / 1.8GB 临时文件).
    /// </summary>
    public class VerticalCapsuleGauge : StackPanel
    {
        private readonly double _trackHeight;
        private readonly Border _fill = new Border();
        private readonly TextBlock _valText = new TextBlock();
        private readonly TextBlock _labelText = new TextBlock();

        public VerticalCapsuleGauge(string label, double trackHeight, double valFontSize)
        {
            _trackHeight = trackHeight;
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;

            Border track = new Border
            {
                Width = 7,
                Height = trackHeight,
                CornerRadius = new CornerRadius(3.5),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
                ClipToBounds = true,
            };
            track.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");

            _fill.CornerRadius = new CornerRadius(3.5);
            _fill.HorizontalAlignment = HorizontalAlignment.Stretch;
            _fill.VerticalAlignment = VerticalAlignment.Bottom;
            _fill.Height = 8;
            _fill.SetResourceReference(Border.BackgroundProperty, "CapsuleFillBrush");
            track.Child = _fill;
            Children.Add(track);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _valText.Text = "--";
            _valText.FontSize = valFontSize;
            _valText.FontWeight = FontWeights.Bold;
            _valText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            _labelText.Text = label;
            _labelText.FontSize = 11.5;
            _labelText.Margin = new Thickness(0, 1, 0, 0);
            _labelText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            texts.Children.Add(_valText);
            texts.Children.Add(_labelText);
            Children.Add(texts);
        }

        public void SetValue(double percent, string displayValue, string labelOverride)
        {
            double clamped = Math.Max(0, Math.Min(100, percent));
            _fill.Height = Math.Max(5, _trackHeight * (clamped / 100.0));
            _valText.Text = displayValue;
            if (!string.IsNullOrEmpty(labelOverride)) _labelText.Text = labelOverride;
            if (clamped >= 90) _fill.SetResourceReference(Border.BackgroundProperty, "BadBrush");
            else if (clamped >= 78) _fill.SetResourceReference(Border.BackgroundProperty, "WarnBrush");
            else _fill.SetResourceReference(Border.BackgroundProperty, "CapsuleFillBrush");
        }
    }
}
