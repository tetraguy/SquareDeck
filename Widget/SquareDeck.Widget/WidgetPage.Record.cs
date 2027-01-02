using System;
using System.Collections.Generic;
using Windows.Data.Json;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Microsoft.Gaming.XboxGameBar;

namespace SquareDeck.Widget
{
    /// <summary>
    /// The Recording card: SquareDeck's own screen recorder (MainWindow.Recording.cs in the launcher). Record closes Game
    /// Bar, counts down and records; coming back here shows the time with Stop and Pause. Its settings (the shortcut
    /// buttons and key, the counter, the countdown and the quality) are under Options; a press goes to the next choice.
    /// </summary>
    public sealed partial class WidgetPage
    {
        private static readonly Color RecordRed = Color.FromArgb(255, 0xF0, 0x3E, 0x4D);

        private Button _recordButton, _recordPause, _recordMore;
        private TextBlock _recordStatus;
        private StackPanel _recordOptions;
        private string _recordState = "off";
        private readonly Dictionary<string, TextBlock> _recordValues = new Dictionary<string, TextBlock>();

        private static readonly (string Id, string Name)[] RecordSettings =
        {
            ("combo", "Controller shortcut"), ("key", "Keyboard shortcut"), ("counter", "Counter on the screen"), ("countdown", "Countdown"), ("quality", "Quality"),
        };

        private void BuildRecord(StackPanel cards)
        {
            _recordStatus = Line("", 13, Colors.White, true);
            var body = new StackPanel();
            var buttons = Columns(2);
            _recordButton = Segment("Record", "\uE7C8");
            _recordButton.Click += (s, e) => SendRecord("record", _recordState == "off");
            buttons.Children.Add(_recordButton);
            _recordPause = Segment("Pause", "\uE769");
            _recordPause.Click += (s, e) => SendRecord("recordpause", _recordState == "paused");
            Grid.SetColumn(_recordPause, 1);
            buttons.Children.Add(_recordPause);
            body.Children.Add(buttons);

            _recordMore = SmallButton("\uE713", "Options");
            _recordMore.Margin = new Thickness(0, 10, 0, 0);
            _recordMore.Click += (s, e) => _recordOptions.Visibility = _recordOptions.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            body.Children.Add(_recordMore);
            _recordOptions = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
            foreach (var (id, name) in RecordSettings)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = Line(name, 13, Colors.White);
                label.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(label);
                var value = Line("", 13, Subtle, true);
                value.VerticalAlignment = VerticalAlignment.Center;
                value.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(value, 1);
                row.Children.Add(value);
                _recordValues[id] = value;
                var b = new Button
                {
                    Style = DeckButton, Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(12, 9, 12, 10), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 6), Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))
                };
                string what = id;
                b.Click += (s, e) => _link.Send("recordset", "what", what);
                _recordOptions.Children.Add(b);
            }
            _recordOptions.Children.Add(Line("Hold the controller shortcut for half a second over the game to start or stop recording.", 12, Subtle));
            body.Children.Add(_recordOptions);

            var card = AddCard(cards, "record", "\uE7C8", "Recording", body, _recordStatus);
            // Under the Power card, unless the cards are arranged some other way.
            cards.Children.Remove(card);
            cards.Children.Insert(cards.Children.IndexOf(_powerCard) + 1, card);
        }

        /// <summary>Sends it, and whether Game Bar has to close first (so it isn't in the video).</summary>
        private void SendRecord(string op, bool close)
        {
            bool open = false;
            if (close)
            {
                open = true;
                try { open = _widget == null || _widget.GameBarDisplayMode == XboxGameBarDisplayMode.Foreground; } catch (Exception) { }
            }
            var o = new JsonObject();
            o["op"] = JsonValue.CreateStringValue(op);
            o["bar"] = JsonValue.CreateBooleanValue(open);
            _link.Send(o);
        }

        private void ApplyRecord(JsonObject s)
        {
            var record = Obj(s, "record");
            ShowCard("record", record != null && Bool(s, "recordcard") != false);
            if (record == null) return;
            _recordState = Str(record, "state") ?? "off";
            bool going = _recordState == "on" || _recordState == "paused";
            SetSegmentText(_recordButton, going ? "Stop" : _recordState == "countdown" ? "Cancel" : _recordState == "saving" ? "Saving…" : "Record");
            _recordButton.IsEnabled = _recordState != "saving";
            _recordButton.Background = new SolidColorBrush(going ? Color.FromArgb(0xC8, RecordRed.R, RecordRed.G, RecordRed.B) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            _recordPause.IsEnabled = going;
            SetSegmentText(_recordPause, _recordState == "paused" ? "Resume" : "Pause");
            Mark(_recordPause, _recordState == "paused");
            int seconds = (int)(Num(record, "seconds") ?? 0);
            string time = seconds >= 3600 ? (seconds / 3600) + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00") : (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            _recordStatus.Text = _recordState == "on" ? "\u25CF " + time : _recordState == "paused" ? "Paused " + time : "";
            _recordStatus.Foreground = new SolidColorBrush(_recordState == "paused" ? AmberColor : RecordRed);
            var settings = Arr(record, "settings");
            if (settings == null) return;
            foreach (var v in settings)
            {
                if (v.ValueType != JsonValueType.Object) continue;
                var o = v.GetObject();
                TextBlock shown;
                if (_recordValues.TryGetValue(Str(o, "id") ?? "", out shown)) shown.Text = Str(o, "now") ?? "";
            }
        }
    }
}
