using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Shell.Services;
using HomeManager.Shell.ViewModels;
using Microsoft.Web.WebView2.Core;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace HomeManager.Shell.Views
{
    public partial class OurHomeView : UserControl
    {
        private OurHomeViewModel? _vm;
        private Task? _init;

        public OurHomeView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) => Attach(DataContext as OurHomeViewModel);
            // 끌 때 '동기화하고 닫는 중' 화면이 웹 화면에 가리지 않게: 창이 잠기면 웹 화면도 숨김
            IsEnabledChanged += (_, e) => Web.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Hidden;
        }

        private void Attach(OurHomeViewModel? vm)
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = vm;
            if (_vm == null) return;
            _vm.PropertyChanged += OnVmChanged;
            _ = NavigateAsync(_vm.GameUrl);
        }

        private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OurHomeViewModel.GameUrl)) _ = NavigateAsync(_vm?.GameUrl);
        }

        private Task EnsureInitAsync() => _init ??= InitAsync();
        private async Task InitAsync()
        {
            // 브라우저 데이터(캐릭터 이름 등)는 HomeManager 데이터 폴더 옆에 (테스트 폴더를 쓰면 그 안에)
            var dir = Environment.GetEnvironmentVariable("HOMEMANAGER_DATA") is { Length: > 0 }
                ? Path.Combine(DataService.DataDir, "WebView2")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeManager", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dir);
            await Web.EnsureCoreWebView2Async(env);
            Web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            Web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            // 게임 밖 링크는 기본 브라우저로
            Web.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri) { UseShellExecute = true }); } catch { }
            };
            // 게임 안 일기장 ↔ HomeManager 일기 (게임 페이지가 보낸 요청에만 답함)
            Web.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                var game = _vm?.GameUrl;
                if (string.IsNullOrEmpty(game) || !SameOrigin(e.Source, game)) return;
                string reply;
                try { reply = OurHomeDiaryBridge.Handle(e.WebMessageAsJson); }
                catch (Exception ex) { AppLog.Error("우리집 일기 연결 실패", ex); return; }
                if (reply != "") Web.CoreWebView2.PostWebMessageAsJson(reply);
            };
        }

        private static bool SameOrigin(string a, string b) =>
            Uri.TryCreate(a, UriKind.Absolute, out var x) && Uri.TryCreate(b, UriKind.Absolute, out var y)
            && string.Equals(x.GetLeftPart(UriPartial.Authority), y.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

        private async Task NavigateAsync(string? url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                await EnsureInitAsync();
                if (Web.Source?.ToString().TrimEnd('/') == url.TrimEnd('/')) Web.CoreWebView2.Reload();
                else Web.CoreWebView2.Navigate(url);
                Web.Focus();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show("이 PC에 Microsoft Edge WebView2 런타임이 없어서 게임 화면을 띄울 수 없어요.\n[브라우저로 열기]를 눌러 크롬·엣지에서 하거나, WebView2 런타임을 설치해 주세요.",
                    "우리집 게임", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { AppLog.Error("우리집 게임 화면 열기 실패", ex); }
        }
    }
}
