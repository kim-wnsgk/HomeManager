using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HomeManager.Notes;
using HomeManager.Shell.ViewModels;

namespace HomeManager.Shell.Views
{
    /// <summary>페이지 버전 기록: 왼쪽 시간 목록, 오른쪽 그때 내용, "이 버전으로 되돌리기"</summary>
    public class HistoryDialog : Window
    {
        public HistoryDialog(NotesViewModel vm, NotePage page)
        {
            Title = $"버전 기록 · {NoteLogic.TitleOf(page)}";
            Width = 900; Height = 620; MinWidth = 600; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");

            var versions = NoteHistory.Load(page.Id);
            versions.Reverse();   // 최근 것이 위
            var list = new ListBox { BorderThickness = new Thickness(0), Background = NotesView.Br("#F7F6F3") };
            foreach (var v in versions)
            {
                var chars = v.Blocks.Sum(b => Inline.Plain(b.Text).Length);
                list.Items.Add(new ListBoxItem
                {
                    Tag = v, Padding = new Thickness(12, 8, 12, 8),
                    Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = When(v.Time), FontWeight = FontWeights.SemiBold, FontSize = 13 },
                            new TextBlock { Text = $"{v.Time:yyyy.M.d HH:mm} · 블록 {v.Blocks.Count}개 · {chars:N0}자", Foreground = NotesView.Br("#91918E"), FontSize = 11.5 },
                        }
                    },
                });
            }
            var preview = new TextBox
            {
                IsReadOnly = true, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(24, 18, 24, 18), FontSize = 13.5, Foreground = NotesView.Br("#37352F"),
            };
            var restore = new Button { Content = "이 버전으로 되돌리기", Padding = new Thickness(14, 6, 14, 6), IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
            var close = new Button { Content = "닫기", Padding = new Thickness(14, 6, 14, 6), IsCancel = true };
            NotionDialog.Flat(restore, true); NotionDialog.Flat(close, false);
            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is not ListBoxItem { Tag: NoteVersion v }) { preview.Text = ""; restore.IsEnabled = false; return; }
                var tmp = new NotePage { Title = v.Title, Icon = v.Icon, Blocks = v.Blocks };
                preview.Text = NoteLogic.ToMarkdown(vm.Data, tmp);
                restore.IsEnabled = list.SelectedIndex > 0;   // 맨 위 = 지금 모습
            };
            restore.Click += (_, _) =>
            {
                if (list.SelectedItem is not ListBoxItem { Tag: NoteVersion v }) return;
                if (MessageBox.Show(this, $"{v.Time:M월 d일 HH:mm} 모습으로 되돌릴까요?\n지금 모습도 버전 기록에 남아서 다시 돌아올 수 있어요.", "되돌리기", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                NoteHistory.Restore(page, v);
                DialogResult = true;
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(list);
            Grid.SetColumn(preview, 1); grid.Children.Add(preview);
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
            var hint = new TextBlock { Text = "버전은 이 PC에만 남아요 (10분 안에 이어 고친 것은 한 버전). 최근 60개까지.", Foreground = NotesView.Br("#91918E"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            Grid.SetRow(hint, 1); Grid.SetColumnSpan(hint, 2); grid.Children.Add(hint);
            bottom.Children.Add(restore); bottom.Children.Add(close);
            Grid.SetRow(bottom, 1); Grid.SetColumn(bottom, 1); grid.Children.Add(bottom);
            if (versions.Count == 0) preview.Text = "아직 버전 기록이 없어요. 페이지를 고치면 저장할 때마다 남아요.";
            Content = grid;
            Loaded += (_, _) => { if (list.Items.Count > 1) list.SelectedIndex = 1; else if (list.Items.Count > 0) list.SelectedIndex = 0; };
        }

        static string When(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "방금";
            if (d.TotalHours < 1) return $"{(int)d.TotalMinutes}분 전";
            if (t.Date == DateTime.Today) return $"오늘 {t:HH:mm}";
            if (t.Date == DateTime.Today.AddDays(-1)) return $"어제 {t:HH:mm}";
            return t.ToString("M월 d일 (ddd) HH:mm");
        }
    }
}
