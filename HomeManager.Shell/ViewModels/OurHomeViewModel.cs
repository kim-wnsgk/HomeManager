using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Shell.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace HomeManager.Shell.ViewModels
{
    /// <summary>
    /// PC: '우리집' 게임 화면. 이 PC가 서버(데이터 보관)거나, 같은 공유기 안의 서버 PC를 자동으로 찾아 접속.
    /// 게임 자체는 웹 화면(WebView2)으로 띄움. (PC 전용 — 폰·맥에는 없음)
    /// </summary>
    public partial class OurHomeViewModel : ObservableObject
    {
        private OurHomeHost.Settings _s = OurHomeHost.LoadSettings();

        /// <summary>처음 고르는 화면 / 다시 고르는 화면</summary>
        [ObservableProperty] private bool _showSetup;
        [ObservableProperty] private bool _busy;
        [ObservableProperty] private string _status = "";
        [ObservableProperty] private bool _statusIsError;
        /// <summary>게임 주소 (null이면 게임 화면 숨김)</summary>
        [ObservableProperty] private string? _gameUrl;
        [ObservableProperty] private string _manualAddress = "";
        [ObservableProperty] private string _hostInfo = "";
        [ObservableProperty] private bool _searched;
        public ObservableCollection<OurHomeServerInfo> Found { get; } = new();

        public bool IsHost => _s.Mode == "host";
        public string ModeText => _s.Mode switch { "host" => "🏠 이 PC가 서버", "join" => "🔗 다른 PC 서버에 접속", _ => "" };
        public bool HasGame => GameUrl != null;
        partial void OnGameUrlChanged(string? value) => OnPropertyChanged(nameof(HasGame));
        public bool NodeInstalled => OurHomeHost.FindNode() != null;

        private bool _activating;

        /// <summary>메뉴를 눌러 들어올 때</summary>
        public void OnShown()
        {
            _s = OurHomeHost.LoadSettings();
            OnPropertyChanged(nameof(IsHost)); OnPropertyChanged(nameof(ModeText)); OnPropertyChanged(nameof(NodeInstalled));
            if (_s.Mode == "") { ShowSetup = true; if (!Searched) _ = SearchAsync(); return; }
            if (GameUrl == null) _ = ActivateAsync();
        }

        private void SetStatus(string text, bool error = false) { Status = text; StatusIsError = error; }

        private async Task ActivateAsync()
        {
            if (_activating) return;
            _activating = true; Busy = true;
            try
            {
                if (_s.Mode == "host")
                {
                    SetStatus("서버를 켜는 중…");
                    var (ok, msg) = await OurHomeHost.StartServerAsync();
                    SetStatus(msg, !ok);
                    if (!ok) { ShowSetup = true; return; }
                    var ips = OurHomeHost.LanAddresses();
                    HostInfo = ips.Count == 0 ? "내부망 주소를 찾지 못했어요 (공유기에 연결돼 있나요?)"
                        : $"다른 PC는 '우리 둘 › 우리집 게임'에서 자동으로 이 PC를 찾아요. 직접 넣을 주소: {string.Join(", ", ips.Select(ip => $"http://{ip}:{OurHomeHost.Port}"))}";
                    ShowSetup = false;
                    GameUrl = OurHomeHost.LocalUrl;
                    return;
                }
                // join: 지난번 주소 → 안 되면 같은 공유기 안에서 다시 찾기
                if (_s.Address != "")
                {
                    SetStatus("서버 PC에 연결하는 중…");
                    if (await OurHomeHost.PingAsync(_s.Address) is { } info) { Join(info); return; }
                }
                SetStatus("같은 공유기 안에서 서버 PC를 찾는 중…");
                var list = await OurHomeHost.DiscoverAsync();
                Found.Clear(); foreach (var f in list) Found.Add(f);
                Searched = true;
                if (list.Count == 1) { Join(list[0]); return; }
                SetStatus(list.Count == 0
                    ? "서버 PC를 찾지 못했어요. 서버 PC에서 HomeManager를 켜고 '우리 둘 › 우리집 게임'을 한 번 열어 주세요."
                    : "서버가 여러 개 있어요. 접속할 곳을 골라 주세요.", list.Count == 0);
                ShowSetup = true;
            }
            finally { Busy = false; _activating = false; }
        }

        private void Join(OurHomeServerInfo info)
        {
            _s.Mode = "join"; _s.Address = info.Url; OurHomeHost.SaveSettings(_s);
            OnPropertyChanged(nameof(IsHost)); OnPropertyChanged(nameof(ModeText));
            SetStatus($"{info.Host}의 우리집에 연결했어요");
            HostInfo = $"서버 PC: {info.Host} ({info.Url})";
            ShowSetup = false;
            GameUrl = info.Url;
        }

        [RelayCommand]
        private async Task SearchAsync()
        {
            if (Busy && Searched) return;
            Busy = true;
            SetStatus("같은 공유기 안에서 우리집 서버를 찾는 중…");
            try
            {
                var list = await OurHomeHost.DiscoverAsync();
                Found.Clear(); foreach (var f in list) Found.Add(f);
                SetStatus(list.Count == 0 ? "아직 켜진 서버가 없어요" : $"서버 {list.Count}개를 찾았어요");
            }
            finally { Busy = false; Searched = true; }
        }

        /// <summary>이 PC를 서버로 (게임 데이터를 이 PC에 보관)</summary>
        [RelayCommand]
        private async Task ChooseHostAsync()
        {
            // 다른 PC에 이미 서버가 있으면 데이터가 둘로 나뉘지 않게 한 번 묻기
            var others = Found.Where(f => !f.IsThisPc).ToList();
            if (others.Count > 0 && MessageBox.Show(
                    $"같은 공유기 안에 이미 우리집 서버가 있어요 ({others[0].Host}).\n이 PC를 서버로 하면 게임 데이터가 따로 생겨요. 그래도 이 PC를 서버로 할까요?",
                    "우리집 게임", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _s.Mode = "host"; OurHomeHost.SaveSettings(_s);
            OnPropertyChanged(nameof(IsHost)); OnPropertyChanged(nameof(ModeText));
            GameUrl = null;
            await ActivateAsync();
        }

        [RelayCommand]
        private async Task ConnectToAsync(OurHomeServerInfo? info)
        {
            if (info == null) return;
            // 이 PC의 서버면: 서버 PC로 쓰기 (자기 서버를 끄지 않게)
            if (info.IsThisPc)
            {
                if (_s.Mode == "host" && GameUrl != null) { ShowSetup = false; return; }
                _s.Mode = "host"; OurHomeHost.SaveSettings(_s);
                OnPropertyChanged(nameof(IsHost)); OnPropertyChanged(nameof(ModeText));
                GameUrl = null; await ActivateAsync();
                return;
            }
            StopIfHost(); Join(info);
        }

        [RelayCommand]
        private async Task ConnectManualAsync()
        {
            var a = ManualAddress.Trim();
            if (a == "") return;
            if (!a.StartsWith("http")) a = "http://" + a;
            if (!a[7..].Contains(':')) a += $":{OurHomeHost.Port}";
            Busy = true; SetStatus("연결하는 중…");
            try
            {
                if (await OurHomeHost.PingAsync(a, 2500) is { } info) await ConnectToAsync(info);
                else SetStatus($"{a}에서 우리집 서버를 찾지 못했어요", true);
            }
            finally { Busy = false; }
        }

        private void StopIfHost() { if (_s.Mode == "host") OurHomeHost.Stop(); }

        /// <summary>서버·접속 방식 다시 고르기</summary>
        [RelayCommand]
        private void ChangeSetup() { ShowSetup = true; if (!Searched) _ = SearchAsync(); }

        [RelayCommand]
        private void CloseSetup() { if (GameUrl != null) ShowSetup = false; }

        [RelayCommand]
        private async Task ReconnectAsync() { GameUrl = null; await ActivateAsync(); }

        [RelayCommand]
        private void OpenInBrowser()
        {
            var url = GameUrl ?? (_s.Mode == "host" ? OurHomeHost.LocalUrl : _s.Address);
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        [RelayCommand]
        private void OpenNodeSite()
        {
            try { Process.Start(new ProcessStartInfo("https://nodejs.org/ko") { UseShellExecute = true }); } catch { }
        }

        /// <summary>따로 켜던 게임 폴더의 저장 파일(state.json) 가져오기 — 서버 PC에서만</summary>
        [RelayCommand]
        private async Task ImportAsync()
        {
            if (_s.Mode != "host") { SetStatus("저장 파일은 서버 PC에서만 가져올 수 있어요", true); return; }
            if (!OurHomeHost.IsRunningHere && await OurHomeHost.PingAsync(OurHomeHost.LocalUrl, 800) != null)
            {
                SetStatus("이 PC에서 따로 켠 우리집 서버(검은 창)가 있어요. 그 창을 먼저 닫은 뒤 다시 가져오기를 눌러 주세요.", true);
                return;
            }
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "가져올 우리집 저장 파일 (data 폴더의 state.json)",
                Filter = "우리집 저장 파일|state.json|JSON 파일|*.json",
            };
            if (dlg.ShowDialog() != true) return;
            if (MessageBox.Show("지금 게임 데이터를 이 파일로 바꿀까요?\n(지금 데이터는 backups 폴더에 남겨 둬요)", "우리집 게임",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Busy = true;
            try
            {
                var url = GameUrl; GameUrl = null;
                var (ok, msg) = await OurHomeHost.ImportAsync(dlg.FileName);
                SetStatus(msg, !ok);
                if (!OurHomeHost.IsRunningHere) await OurHomeHost.StartServerAsync();
                GameUrl = url ?? OurHomeHost.LocalUrl;
            }
            finally { Busy = false; }
        }

        /// <summary>앱 시작 때: 이 PC가 서버면 미리 켜 둠 (다른 PC가 바로 들어올 수 있게)</summary>
        public static async Task AutoStartAsync()
        {
            var s = OurHomeHost.LoadSettings();
            if (s.Mode != "host") return;
            var (ok, msg) = await OurHomeHost.StartServerAsync();
            HomeManager.Core.Infrastructure.Logging.AppLog.Info($"우리집 서버 자동 시작: {msg}");
        }
    }
}
