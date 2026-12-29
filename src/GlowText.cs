using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace YxPcButler
{
    public class GlowTextControl : Grid
    {
        private readonly System.Windows.Shapes.Path _haloPath = new System.Windows.Shapes.Path();
        private readonly System.Windows.Shapes.Path _mainPath = new System.Windows.Shapes.Path();
        private string _text = "";
        private double _fontSize = 20;
        private FontWeight _fontWeight = FontWeights.Bold;
        private string _themeKey = "bombarda";
        private string _fontKey = "xiaowei";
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
            _themeKey = themeKey ?? "bombarda";
            _fontKey = fontKey ?? "xiaowei";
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
                cHalo = (Color)ColorConverter.ConvertFromString("#BAC8D4");
                darkCore = true;
            }

            SolidColorBrush haloBrush = new SolidColorBrush(cHalo); haloBrush.Freeze();
            SolidColorBrush strokeBrush = new SolidColorBrush(cStroke); strokeBrush.Freeze();
            SolidColorBrush coreBrush = new SolidColorBrush(cCore); coreBrush.Freeze();

            double haloBlur = Math.Max(2.0, Math.Min(8.0, _fontSize * 0.13));
            double rimBlur = Math.Max(1.8, Math.Min(7.0, _fontSize * 0.10));

            _haloPath.Data = geo;
            _haloPath.Stroke = haloBrush;
            _haloPath.StrokeThickness = stroke * 1.4;
            _haloPath.Fill = null;
            _haloPath.Opacity = darkCore ? 0.65 : 0.42;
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
                Opacity = darkCore ? 0.72 : 0.45,
            };

            Width = Math.Ceiling(ft.Width) + 8;
            Height = Math.Ceiling(ft.Height) + 6;
        }
    }
}
