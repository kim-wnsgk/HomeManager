using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 입력칸에 붙이는 편의 기능.
    ///  · DatePicker: "20261129", "1129", "오늘", "+3" 같은 입력을 날짜로 바꿔줌 (모든 날짜칸에 기본 적용)
    ///  · TextBox (Time=True): "1300", "930", "오후 3시"를 "13:00" 형식으로 바꿔줌
    /// </summary>
    public static class SmartInputBehavior
    {
        // ── 날짜 ──
        public static readonly DependencyProperty DateProperty =
            DependencyProperty.RegisterAttached("Date", typeof(bool), typeof(SmartInputBehavior), new PropertyMetadata(false, OnDateChanged));
        public static bool GetDate(DependencyObject o) => (bool)o.GetValue(DateProperty);
        public static void SetDate(DependencyObject o, bool v) => o.SetValue(DateProperty, v);

        private static void OnDateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not DatePicker dp) return;
            dp.DateValidationError -= OnDateError;
            dp.PreviewKeyDown -= OnDateKey;
            if (e.NewValue is true) { dp.DateValidationError += OnDateError; dp.PreviewKeyDown += OnDateKey; }
        }

        /// <summary>기본 해석에 실패한 글자를 우리 규칙으로 다시 해석</summary>
        private static void OnDateError(object? sender, DatePickerDateValidationErrorEventArgs e)
        {
            if (sender is not DatePicker dp) return;
            if (SmartInput.ParseDate(e.Text) is DateTime v)
            {
                e.ThrowException = false;
                dp.Dispatcher.BeginInvoke(() => { dp.SelectedDate = v; dp.DisplayDate = v; });
            }
        }

        /// <summary>
        /// 엔터·포커스 이동 전에 먼저 해석: "1129"처럼 기본 해석이 다른 뜻으로 읽을 수 있는 숫자도 우리 규칙을 따르게
        /// </summary>
        private static void OnDateKey(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Tab) || sender is not DatePicker dp) return;
            if (dp.Template.FindName("PART_TextBox", dp) is TextBox tb && Normalize(dp, tb.Text)) e.Handled = e.Key == Key.Enter;
        }

        /// <summary>숫자만 쓴 날짜(20261129 등)나 오늘/어제는 우리 규칙으로 바로 적용</summary>
        public static bool Normalize(DatePicker dp, string text)
        {
            var t = text.Trim();
            bool ours = t.All(char.IsDigit) || t is "오늘" or "어제" or "그제" or "그저께" or "내일" or "모레" || (t.Length > 1 && (t[0] == '+' || t[0] == '-') && t[1..].All(char.IsDigit));
            if (!ours || SmartInput.ParseDate(t) is not DateTime v) return false;
            dp.SelectedDate = v; dp.DisplayDate = v;
            if (dp.Template.FindName("PART_TextBox", dp) is TextBox tb) tb.Text = v.ToString(dp.SelectedDateFormat == DatePickerFormat.Long ? "D" : "d");
            return true;
        }

        // ── 숫자만 쓴 날짜는 포커스를 잃을 때도 우리 규칙으로 ──
        public static readonly DependencyProperty DateTextBoxProperty =
            DependencyProperty.RegisterAttached("DateTextBox", typeof(bool), typeof(SmartInputBehavior), new PropertyMetadata(false, OnDateTextBoxChanged));
        public static bool GetDateTextBox(DependencyObject o) => (bool)o.GetValue(DateTextBoxProperty);
        public static void SetDateTextBox(DependencyObject o, bool v) => o.SetValue(DateTextBoxProperty, v);
        private static void OnDateTextBoxChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox tb) return;
            tb.PreviewLostKeyboardFocus -= OnDateBoxLost;
            if (e.NewValue is true) tb.PreviewLostKeyboardFocus += OnDateBoxLost;
        }
        private static void OnDateBoxLost(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox tb && tb.TemplatedParent is DatePicker dp) Normalize(dp, tb.Text);
        }

        // ── 시간 ──
        public static readonly DependencyProperty TimeProperty =
            DependencyProperty.RegisterAttached("Time", typeof(bool), typeof(SmartInputBehavior), new PropertyMetadata(false, OnTimeChanged));
        public static bool GetTime(DependencyObject o) => (bool)o.GetValue(TimeProperty);
        public static void SetTime(DependencyObject o, bool v) => o.SetValue(TimeProperty, v);

        private static void OnTimeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox tb) return;
            tb.LostKeyboardFocus -= OnTimeLost;
            tb.PreviewKeyDown -= OnTimeKey;
            if (e.NewValue is true) { tb.LostKeyboardFocus += OnTimeLost; tb.PreviewKeyDown += OnTimeKey; }
        }
        private static void OnTimeLost(object sender, KeyboardFocusChangedEventArgs e) => FixTime((TextBox)sender);
        private static void OnTimeKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) FixTime((TextBox)sender); }
        public static void FixTime(TextBox tb)
        {
            if (SmartInput.ParseTime(tb.Text) is string t && t != tb.Text) { tb.Text = t; tb.CaretIndex = t.Length; }
        }
    }
}
