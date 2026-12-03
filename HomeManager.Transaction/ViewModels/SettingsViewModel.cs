using HomeManager.Core.Infrastructure.Logging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Views;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    public partial class SettingsViewModel : LedgerPageBase
    {
        public SettingsViewModel(LedgerViewModel root) : base(root)
        {
            Budgets.CollectionChanged += (_, _) => BudgetChecks.Attach(Budgets);
        }

        public string[] Sections { get; } = { "계좌", "카드", "분류", "예산", "동기화", "데이터", "로그" };

        // ── 동기화 (GitHub 비공개 저장소) ──
        [ObservableProperty] private string _syncOwner = "";
        [ObservableProperty] private string _syncRepo = "";
        [ObservableProperty] private string _syncBranch = "main";
        [ObservableProperty] private bool _syncAutoStart = true;
        [ObservableProperty] private bool _syncAutoExit = true;
        [ObservableProperty] private string _syncStatus = "";
        [ObservableProperty] private bool _syncStatusOk;
        [ObservableProperty] private string _syncLast = "";
        [ObservableProperty] private bool _syncBusy;
        [ObservableProperty] private bool _hasToken;
        /// <summary>새로 입력한 토큰 (화면의 비밀번호 칸에서 넣어줌, 저장 후 비움)</summary>
        public string TokenInput { get; set; } = "";
        public event Action? ClearTokenBox;

        // 로그인 상태
        [ObservableProperty] private string _login = "";
        [ObservableProperty] private bool _isOwner;
        [ObservableProperty] private bool _loginWaiting;
        [ObservableProperty] private string _loginCode = "";
        [ObservableProperty] private string _clientIdInput = "";
        [ObservableProperty] private string _inviteName = "";
        [ObservableProperty] private bool _showAdvanced;
        public bool NeedsClientId => string.IsNullOrWhiteSpace(HomeManager.Core.Sync.GitHubAuth.ClientId);
        private CancellationTokenSource? _loginCts;

        // 이 PC를 쓰는 사람 (새 내역·계좌의 기본 사용자, 변경 기록의 "누가"). 이 PC에만 저장, 동기화 안 함
        public string Me
        {
            get => HomeManager.Core.Services.DeviceSettings.Me;
            set
            {
                if (string.IsNullOrEmpty(value) || value == Me) return;
                HomeManager.Core.Services.DeviceSettings.Me = value;
                EntryEditorViewModel.LastOwner = value;
                OnPropertyChanged();
            }
        }

        // 프로그램 업데이트
        public string AppVersion => HomeManager.Core.Update.AppUpdater.CurrentText;
        public bool IsPublishedBuild => HomeManager.Core.Update.AppUpdater.IsPublishedBuild;
        [ObservableProperty] private string _updateStatus = "";

        private void LoadSync()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            SyncOwner = s.Owner; SyncRepo = s.Repo; SyncBranch = s.Branch; SyncAutoStart = s.AutoOnStart; SyncAutoExit = s.AutoOnExit;
            HasToken = s.TokenProtected != "";
            Login = HasToken ? s.Login : "";
            IsOwner = HasToken && string.Equals(s.Login, s.Owner, StringComparison.OrdinalIgnoreCase);
            ClientIdInput = s.ClientId;
            SyncLast = s.LastSync is { } t ? $"마지막 동기화: {t:yyyy.MM.dd HH:mm} · {s.LastResult}" : "아직 동기화한 적 없어요";
        }

        /// <summary>GitHub로 로그인: 코드를 보여주고 브라우저에서 승인하면 토큰을 암호화해 저장 (PC마다 한 번)</summary>
        [RelayCommand]
        private async Task LoginGitHub()
        {
            var s = SaveSyncSettings();
            var clientId = HomeManager.Core.Sync.GitHubAuth.EffectiveClientId(s);
            if (clientId == "")
            {
                ShowAdvanced = true;
                SyncStatus = "지금은 토큰으로 연결해요. 아래 '고급 설정'의 안내대로 토큰을 만들어 붙여넣고 [저장]을 눌러주세요."; SyncStatusOk = false; return;
            }
            _loginCts?.Cancel();
            _loginCts = new CancellationTokenSource();
            try
            {
                SyncBusy = true; SyncStatus = "GitHub에 연결 중..."; SyncStatusOk = true;
                var dc = await HomeManager.Core.Sync.GitHubAuth.StartAsync(clientId);
                LoginCode = dc.UserCode; LoginWaiting = true;
                try { Clipboard.SetText(dc.UserCode); } catch { }
                OpenUrl(dc.VerifyUrl);
                SyncStatus = $"열린 브라우저에 코드 {dc.UserCode} 를 붙여넣고(이미 복사됨) [Authorize]를 눌러주세요.";
                var token = await HomeManager.Core.Sync.GitHubAuth.WaitForTokenAsync(clientId, dc, _loginCts.Token);
                var login = await HomeManager.Core.Sync.GitHubAuth.GetLoginAsync(token) ?? "";
                s = HomeManager.Core.Sync.SyncSettings.Load();
                s.SetToken(token); s.Login = login; s.Save();
                LoginWaiting = false; LoginCode = "";
                AppLog.Info($"GitHub 로그인: {login}");
                LoadSync();
                await ConnectAsync(s);
            }
            catch (OperationCanceledException) { SyncStatus = "로그인을 취소했어요."; SyncStatusOk = true; }
            catch (Exception ex) { SyncStatus = $"로그인 실패: {ex.Message}"; SyncStatusOk = false; AppLog.Warn($"GitHub 로그인 실패: {ex.Message}"); }
            finally { LoginWaiting = false; SyncBusy = false; }
        }

        [RelayCommand] private void CancelLogin() => _loginCts?.Cancel();

        /// <summary>로그인 직후: 연결 확인 → (주인이면 저장소가 없을 때 자동으로 만듦) → 첫 동기화</summary>
        private async Task ConnectAsync(HomeManager.Core.Sync.SyncSettings s)
        {
            SyncBusy = true; SyncStatus = "데이터 저장소 확인 중..."; SyncStatusOk = true;
            var (ok, msg) = await HomeManager.Core.Sync.GitHubSync.TestAsync(s);
            if (!ok && IsOwner && msg.Contains("아직 없어요"))
            {
                var (made, m2) = await HomeManager.Core.Sync.GitHubSync.CreateRepoAsync(s);
                if (made) (ok, msg) = await HomeManager.Core.Sync.GitHubSync.TestAsync(s);
                else msg = m2;
            }
            SyncBusy = false; SyncStatus = msg; SyncStatusOk = ok;
            if (ok) await SyncNow();
        }

        [RelayCommand]
        private void Logout()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            s.TokenProtected = ""; s.Login = ""; s.Save();
            LoadSync();
            SyncStatus = "이 PC에서 로그아웃했어요. (데이터는 그대로 있어요)"; SyncStatusOk = true;
        }

        [RelayCommand]
        private async Task CreateDataRepo()
        {
            var s = SaveSyncSettings();
            SyncBusy = true; SyncStatus = "저장소 만드는 중...";
            var (ok, msg) = await HomeManager.Core.Sync.GitHubSync.CreateRepoAsync(s);
            SyncBusy = false; SyncStatus = msg; SyncStatusOk = ok;
        }

        [RelayCommand]
        private async Task Invite()
        {
            if (string.IsNullOrWhiteSpace(InviteName)) { SyncStatus = "초대할 GitHub 아이디를 넣어주세요."; SyncStatusOk = false; return; }
            var s = SaveSyncSettings();
            SyncBusy = true; SyncStatus = "초대 중...";
            var (ok, msg) = await HomeManager.Core.Sync.GitHubSync.InviteAsync(s, InviteName);
            SyncBusy = false; SyncStatus = msg; SyncStatusOk = ok;
            if (ok) InviteName = "";
        }

        [RelayCommand]
        private async Task CheckUpdate()
        {
            if (!IsPublishedBuild) { UpdateStatus = "개발용 실행이라 자동 업데이트를 하지 않아요."; return; }
            UpdateStatus = "확인 중...";
            var info = await HomeManager.Core.Update.AppUpdater.CheckAsync();
            if (info == null) { UpdateStatus = $"최신 버전이에요 ({AppVersion})."; return; }
            UpdateStatus = $"새 버전 {info.VersionText} 받는 중...";
            UpdateStatus = await HomeManager.Core.Update.AppUpdater.DownloadAsync(info)
                ? $"새 버전 {info.VersionText}을 받아뒀어요. 프로그램을 껐다 켜면 적용돼요."
                : "받기에 실패했어요. 잠시 후 다시 해주세요.";
        }

        private HomeManager.Core.Sync.SyncSettings SaveSyncSettings()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            s.Owner = SyncOwner.Trim(); s.Repo = SyncRepo.Trim(); s.Branch = string.IsNullOrWhiteSpace(SyncBranch) ? "main" : SyncBranch.Trim();
            s.AutoOnStart = SyncAutoStart; s.AutoOnExit = SyncAutoExit; s.ClientId = ClientIdInput.Trim();
            if (!string.IsNullOrWhiteSpace(TokenInput)) { s.SetToken(TokenInput); TokenInput = ""; ClearTokenBox?.Invoke(); }
            s.Save();
            HasToken = s.TokenProtected != "";
            return s;
        }

        [RelayCommand]
        private async Task SaveAndTestSync()
        {
            var s = SaveSyncSettings();
            if (!s.IsConfigured) { SyncStatus = "먼저 [GitHub로 로그인]을 해주세요."; SyncStatusOk = false; return; }
            if (s.Login == "") { s.Login = await HomeManager.Core.Sync.GitHubAuth.GetLoginAsync(s.GetToken()) ?? ""; s.Save(); LoadSync(); }
            SyncBusy = true; SyncStatus = "연결 확인 중...";
            var (ok, msg) = await HomeManager.Core.Sync.GitHubSync.TestAsync(s);
            SyncBusy = false; SyncStatus = msg; SyncStatusOk = ok;
            AppLog.Info($"동기화 설정 저장: {s.Owner}/{s.Repo} → {msg}");
        }

        [RelayCommand]
        private async Task SyncNow()
        {
            SaveSyncSettings();
            SyncBusy = true; SyncStatus = "동기화 중...";
            var r = await HomeManager.Core.Sync.SyncCenter.RunAsync();
            SyncBusy = false; SyncStatus = r.Message; SyncStatusOk = r.Ok;
            LoadSync();
        }

        [RelayCommand]
        private void ForgetToken()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            s.TokenProtected = ""; s.Login = ""; s.Save(); LoadSync();
            SyncStatus = "이 PC에서 토큰을 지웠어요."; SyncStatusOk = true;
        }

        [RelayCommand]
        private void OpenUrl(string? url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        // ── 로그 보기 ──
        [ObservableProperty] private List<string> _logDays = new();
        [ObservableProperty] private string? _logDay;
        [ObservableProperty] private string _logSearch = "";
        [ObservableProperty] private bool _logErrorsOnly;
        [ObservableProperty] private bool _logHideScreens = true;
        [ObservableProperty] private List<LogLine> _logLines = new();
        public string LogFolder => AppLog.Dir;
        partial void OnLogDayChanged(string? value) => LoadLog();
        partial void OnLogSearchChanged(string value) => LoadLog();
        partial void OnLogErrorsOnlyChanged(bool value) => LoadLog();
        partial void OnLogHideScreensChanged(bool value) => LoadLog();
        partial void OnSectionChanged(string value) { if (value == "로그") RefreshLog(); if (value == "동기화") LoadSync(); }

        [RelayCommand] private void RefreshLog()
        {
            LogDays = AppLog.Files();
            if (LogDay == null || !LogDays.Contains(LogDay)) LogDay = LogDays.FirstOrDefault();
            else LoadLog();
        }
        [RelayCommand] private void OpenLogFolder()
        {
            try { Directory.CreateDirectory(AppLog.Dir); Process.Start(new ProcessStartInfo("explorer.exe", AppLog.Dir) { UseShellExecute = true }); } catch { }
        }
        private void LoadLog()
        {
            if (LogDay == null) { LogLines = new(); return; }
            IEnumerable<LogLine> lines = AppLog.Read(LogDay).Select(LogLine.Parse);
            if (LogErrorsOnly) lines = lines.Where(l => l.Level != "INFO");
            if (LogHideScreens) lines = lines.Where(l => !l.Text.StartsWith("화면:") && !l.Text.StartsWith("보기 전환:") && !l.Text.StartsWith("상태 전이:"));
            if (!string.IsNullOrWhiteSpace(LogSearch)) lines = lines.Where(l => l.Raw.Contains(LogSearch.Trim(), StringComparison.OrdinalIgnoreCase));
            LogLines = lines.Reverse().ToList();
        }
        [ObservableProperty] private string _section = "계좌";
        /// <summary>true: 왼쪽 메뉴 › 앱 › 설정 (동기화·데이터·로그) / false: 가계부 › 설정 탭 (계좌·카드·분류·예산)</summary>
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLedgerMode))] private bool _appMode;
        public bool IsLedgerMode => !AppMode;
        private static readonly string[] AppSections = { "동기화", "데이터", "로그" };
        partial void OnAppModeChanged(bool value)
        {
            if (value && !AppSections.Contains(Section)) Section = "동기화";
            if (!value && AppSections.Contains(Section)) Section = "계좌";
        }

        [ObservableProperty] private List<AccountCheckRow> _accounts = new();
        [ObservableProperty] private List<CardCheckRow> _cards = new();
        public ObservableCollection<CategoryCheckRow> ExpenseCategories { get; } = new();
        public ObservableCollection<CategoryCheckRow> IncomeCategories { get; } = new();
        public ObservableCollection<BudgetEditRow> Budgets { get; } = new();

        // 체크해서 여러 개 지우기 (목록마다 따로)
        public CheckGroup AccountChecks { get; } = new();
        public CheckGroup CardChecks { get; } = new();
        public CheckGroup ExpenseChecks { get; } = new();
        public CheckGroup IncomeChecks { get; } = new();
        public CheckGroup BudgetChecks { get; } = new();
        [ObservableProperty] private string _newExpenseCategory = "";
        [ObservableProperty] private string _newIncomeCategory = "";
        [ObservableProperty] private string _budgetMessage = "";

        public string[] BudgetOwners { get; } = { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint };
        public List<string> BudgetCategories => new[] { "전체" }.Concat(Data.ExpenseCategories).ToList();
        public string DataFolder => Store.DataFolder;
        public string FileInfoText
        {
            get
            {
                try
                {
                    var fi = new FileInfo(Store.FilePath);
                    return fi.Exists ? $"내역 {Data.Entries.Count:N0}건 · 계좌 {Data.Accounts.Count}개 · 카드 {Data.Cards.Count}개 · 마지막 저장 {fi.LastWriteTime:yyyy.MM.dd HH:mm}" : "아직 저장된 파일이 없습니다";
                }
                catch { return ""; }
            }
        }

        // ── 계좌/카드 ──
        [RelayCommand] private void AddAccount() => Dialogs.EditAccount(null, Root.DefaultOwner);
        [RelayCommand] private void EditAccount(AccountRow? r) { if (r != null) Dialogs.EditAccount(r.Account, r.Account.Owner); }
        [RelayCommand] private void AddCard() => Dialogs.EditCard(null, Root.DefaultOwner);
        [RelayCommand] private void EditCard(CardRow? r) { if (r != null) Dialogs.EditCard(r.Card, r.Card.Owner); }

        /// <summary>체크한 계좌 한꺼번에 삭제 (한 개 삭제와 같은 방법 · 저장은 한 번)</summary>
        [RelayCommand] private void DeleteCheckedAccounts()
        {
            var list = Accounts.Where(r => r.IsChecked).Select(r => r.Account).ToList();
            if (list.Count == 0) return;
            var ids = list.Select(a => a.Id).ToHashSet();
            var used = Data.Entries.Count(e => ids.Contains(e.AccountId) || ids.Contains(e.ToAccountId));
            var msg = $"{list.Count}개를 삭제할까요?" + (used > 0
                ? $"\n\n선택한 계좌를 쓴 내역이 {used}건 있습니다.\n삭제하면 그 내역들에서 계좌 정보가 빠집니다. (내역 자체는 남음)\n삭제 대신 '해지됨'으로 표시하는 걸 추천해요."
                : "");
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            foreach (var a in list) Data.Accounts.Remove(a);
            foreach (var r in Accounts) r.IsChecked = false;
            Store.Save($"계좌 삭제: {list.Count}개");
        }

        /// <summary>체크한 카드 한꺼번에 삭제</summary>
        [RelayCommand] private void DeleteCheckedCards()
        {
            var list = Cards.Where(r => r.IsChecked).Select(r => r.Card).ToList();
            if (list.Count == 0) return;
            var ids = list.Select(c => c.Id).ToHashSet();
            var used = Data.Entries.Count(e => ids.Contains(e.CardId));
            var msg = $"{list.Count}개를 삭제할까요?" + (used > 0
                ? $"\n\n선택한 카드로 쓴 내역이 {used}건 있습니다.\n삭제하면 통계에서 카드 이름이 사라집니다. 삭제 대신 '해지됨' 표시를 추천해요."
                : "");
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            foreach (var c in list) Data.Cards.Remove(c);
            foreach (var r in Cards) r.IsChecked = false;
            Store.Save($"카드 삭제: {list.Count}개");
        }

        // ── 끌어서 순서 바꾸기 ──
        [RelayCommand] private void ReorderAccount(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Accounts, (a?.Item as AccountRow)?.Account, (a?.Target as AccountRow)?.Account, "계좌");
        [RelayCommand] private void ReorderCard(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Cards, (a?.Item as CardRow)?.Card, (a?.Target as CardRow)?.Card, "카드");
        [RelayCommand] private void ReorderExpense(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.ExpenseCategories, (a?.Item as CategoryCheckRow)?.Name, (a?.Target as CategoryCheckRow)?.Name, "분류");
        [RelayCommand] private void ReorderIncome(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.IncomeCategories, (a?.Item as CategoryCheckRow)?.Name, (a?.Target as CategoryCheckRow)?.Name, "분류");
        /// <summary>예산 줄 순서: 편집 중인 줄만 옮김 — [예산 저장]을 눌러야 반영 (지금까지와 같음)</summary>
        [RelayCommand] private void ReorderBudget(HomeManager.Core.Helpers.DragReorderArgs? a)
        {
            if (a?.Item is not BudgetEditRow item || a.Target is not BudgetEditRow target) return;
            int from = Budgets.IndexOf(item), to = Budgets.IndexOf(target);
            if (from < 0 || to < 0 || from == to) return;
            Budgets.Move(from, to);
            BudgetMessage = "순서를 바꿨어요. [예산 저장]을 눌러야 반영돼요.";
        }

        // ── 분류 ──
        [RelayCommand] private void AddExpenseCategory()
        {
            var n = NewExpenseCategory.Trim();
            if (n == "" || Data.ExpenseCategories.Contains(n)) return;
            Data.ExpenseCategories.Add(n); NewExpenseCategory = ""; Store.Save($"분류 추가: {n}");
        }
        [RelayCommand] private void AddIncomeCategory()
        {
            var n = NewIncomeCategory.Trim();
            if (n == "" || Data.IncomeCategories.Contains(n)) return;
            Data.IncomeCategories.Add(n); NewIncomeCategory = ""; Store.Save($"분류 추가: {n}");
        }
        [RelayCommand] private void RemoveExpenseCategory(string? n) { if (n != null && Data.ExpenseCategories.Remove(n)) Store.Save($"분류 삭제: {n}"); }
        [RelayCommand] private void RemoveIncomeCategory(string? n)  { if (n != null && Data.IncomeCategories.Remove(n)) Store.Save($"분류 삭제: {n}"); }
        [RelayCommand] private void DeleteCheckedExpense() => DeleteCheckedCategories(ExpenseCategories, Data.ExpenseCategories);
        [RelayCommand] private void DeleteCheckedIncome()  => DeleteCheckedCategories(IncomeCategories, Data.IncomeCategories);
        /// <summary>체크한 분류 한꺼번에 빼기 (한 개 삭제와 같은 방법 · 저장은 한 번)</summary>
        private void DeleteCheckedCategories(IEnumerable<CategoryCheckRow> rows, List<string> list)
        {
            var names = rows.Where(r => r.IsChecked).Select(r => r.Name).ToList();
            if (names.Count == 0) return;
            if (MessageBox.Show($"{names.Count}개를 삭제할까요?\n(이 분류로 적은 기존 내역은 그대로 남습니다)", "삭제 확인",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            int n = names.Count(list.Remove);
            foreach (var r in rows) r.IsChecked = false;
            if (n > 0) Store.Save($"분류 삭제: {n}개");
        }
        [RelayCommand] private void MoveExpenseUp(string? n) { if (Move(Data.ExpenseCategories, n)) Store.Save(HomeManager.Core.Helpers.ListOrder.Label("분류")); }
        [RelayCommand] private void MoveIncomeUp(string? n)  { if (Move(Data.IncomeCategories, n)) Store.Save(HomeManager.Core.Helpers.ListOrder.Label("분류")); }
        private static bool Move(List<string> list, string? n)
        {
            if (n == null) return false;
            var i = list.IndexOf(n);
            if (i <= 0) return false;
            list.RemoveAt(i); list.Insert(i - 1, n);
            return true;
        }
        [RelayCommand] private void ResetCategories()
        {
            if (MessageBox.Show("분류를 기본값으로 되돌릴까요? (기존 내역의 분류 이름은 그대로 남습니다)", "분류 초기화",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Data.ExpenseCategories = new(Defaults.ExpenseCategories);
            Data.IncomeCategories = new(Defaults.IncomeCategories);
            Store.Save("분류 기본값으로");
        }

        // ── 예산 ──
        [RelayCommand] private void AddBudget() => Budgets.Add(new BudgetEditRow { Owner = Owners.All, Category = "전체" });
        [RelayCommand] private void RemoveBudget(BudgetEditRow? r) { if (r != null) Budgets.Remove(r); }
        /// <summary>체크한 예산 줄 한꺼번에 지우기 — 한 줄 삭제처럼 목록에서만 빼고, [예산 저장]을 눌러야 반영</summary>
        [RelayCommand] private void DeleteCheckedBudgets()
        {
            var list = Budgets.Where(b => b.IsChecked).ToList();
            if (list.Count == 0) return;
            if (MessageBox.Show($"{list.Count}개를 삭제할까요?", "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            foreach (var b in list) Budgets.Remove(b);
            BudgetMessage = $"{list.Count}줄을 지웠어요. [예산 저장]을 눌러야 반영돼요.";
        }
        [RelayCommand] private void SaveBudgets()
        {
            Data.Budgets = Budgets.Select(b => new BudgetItem { Owner = b.Owner, Category = b.Category, Amount = Money.Parse(b.AmountText) ?? 0 })
                                  .Where(b => b.Amount > 0)
                                  .GroupBy(b => (b.Owner, b.Category)).Select(g => g.Last()).ToList();
            Store.Save("예산 변경");
            BudgetMessage = $"예산 {Data.Budgets.Count}개를 저장했어요 ✔";
        }

        // ── 데이터 ──
        [RelayCommand] private void OpenFolder()
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", Store.DataFolder) { UseShellExecute = true }); } catch { }
        }
        [RelayCommand] private void ChangeFolder()
        {
            var dlg = new OpenFolderDialog { Title = "가계부 파일을 저장할 폴더 (예: 둘이 같이 쓰는 OneDrive/구글드라이브 폴더)" };
            if (dlg.ShowDialog() != true) return;
            var target = Path.Combine(dlg.FolderName, "ledger.json");
            bool exists = File.Exists(target);
            var msg = exists
                ? "선택한 폴더에 이미 가계부 파일이 있습니다.\n그 파일을 불러와서 사용할까요?\n(지금 이 PC의 데이터는 원래 위치에 그대로 남아 있습니다)"
                : "현재 가계부 데이터를 선택한 폴더로 복사해서 사용할까요?";
            if (MessageBox.Show(msg, "저장 위치 변경", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Store.ChangeDataFolder(dlg.FolderName, copyCurrent: !exists);
            OnPropertyChanged(nameof(DataFolder));
        }
        [RelayCommand] private void ResetFolder()
        {
            if (MessageBox.Show("저장 위치를 기본 위치(이 PC)로 되돌릴까요?", "저장 위치", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Store.ChangeDataFolder(Core.Services.DataService.DataDir, copyCurrent: true);
            OnPropertyChanged(nameof(DataFolder));
        }
        [RelayCommand] private void BackupNow()
        {
            var dlg = new SaveFileDialog { Filter = "가계부 백업|*.json", FileName = $"가계부백업_{DateTime.Now:yyyyMMdd_HHmm}.json" };
            if (dlg.ShowDialog() != true) return;
            File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(Data, new JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
            }));
            MessageBox.Show("백업 파일을 저장했습니다.", "백업");
        }
        [RelayCommand] private void Restore()
        {
            var dlg = new OpenFileDialog { Filter = "가계부 백업|*.json", InitialDirectory = Store.BackupFolder };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var d = JsonSerializer.Deserialize<LedgerData>(File.ReadAllText(dlg.FileName));
                if (d == null) throw new Exception("빈 파일");
                if (MessageBox.Show($"백업 내용: 내역 {d.Entries.Count}건, 계좌 {d.Accounts.Count}개, 카드 {d.Cards.Count}개\n\n" +
                                    "현재 데이터를 이 백업으로 바꿀까요? (현재 데이터는 backup 폴더에 자동 보관됩니다)",
                                    "복원 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                Directory.CreateDirectory(Store.BackupFolder);
                if (File.Exists(Store.FilePath))
                    File.Copy(Store.FilePath, Path.Combine(Store.BackupFolder, $"복원전_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true);
                Data.Accounts = d.Accounts; Data.Cards = d.Cards; Data.Entries = d.Entries; Data.Recurrings = d.Recurrings;
                Data.Budgets = d.Budgets; Data.ExpenseCategories = d.ExpenseCategories; Data.IncomeCategories = d.IncomeCategories;
                Store.Save("백업에서 복원");
                MessageBox.Show("복원했습니다.", "복원");
            }
            catch (Exception ex) { MessageBox.Show($"복원 실패: {ex.Message}", "복원", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
        [RelayCommand] private void ExportAll()
        {
            var dlg = new SaveFileDialog { Filter = "CSV (엑셀에서 열기)|*.csv", FileName = $"가계부_전체_{DateTime.Today:yyyyMMdd}.csv" };
            if (dlg.ShowDialog() != true) return;
            CsvExport.Write(dlg.FileName, Data.Entries, Store);
            MessageBox.Show($"{Data.Entries.Count}건을 저장했습니다.", "내보내기");
        }

        public override void Refresh()
        {
            // 순서 = 저장된 목록 순서 (끌어서 바꿈). 묶음만: 종류별(AccountKinds 순) · 해지는 맨 뒤
            Accounts = Data.Accounts.OrderBy(a => a.IsClosed).ThenBy(a => KindOrder(a.Kind))
                                    .Select(a => new AccountCheckRow(a, Store)).ToList();
            var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            Cards = Data.Cards.OrderBy(c => c.IsClosed).ThenBy(c => c.Kind != PayMethods.Credit)
                              .Select(c => new CardCheckRow(c, Store, Store.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)), 0)).ToList();
            ExpenseCategories.Clear(); foreach (var c in Data.ExpenseCategories) ExpenseCategories.Add(new CategoryCheckRow(c));
            IncomeCategories.Clear();  foreach (var c in Data.IncomeCategories)  IncomeCategories.Add(new CategoryCheckRow(c));
            AccountChecks.Attach(Accounts); CardChecks.Attach(Cards);
            ExpenseChecks.Attach(ExpenseCategories); IncomeChecks.Attach(IncomeCategories);
            if (Budgets.Count == 0 || !BudgetsDirty())
            {
                Budgets.Clear();
                foreach (var b in Data.Budgets) Budgets.Add(new BudgetEditRow { Owner = b.Owner, Category = b.Category, AmountText = b.Amount.ToString("N0") });
            }
            BudgetChecks.Attach(Budgets);
            OnPropertyChanged(nameof(BudgetCategories));
            OnPropertyChanged(nameof(DataFolder));
            OnPropertyChanged(nameof(FileInfoText));
        }

        private static int KindOrder(string kind) { var i = Array.IndexOf(AccountKinds.List, kind); return i < 0 ? int.MaxValue : i; }

        private bool BudgetsDirty() =>
            Budgets.Count != Data.Budgets.Count ||
            Budgets.Zip(Data.Budgets).Any(p => p.First.Owner != p.Second.Owner || p.First.Category != p.Second.Category
                                            || (Money.Parse(p.First.AmountText) ?? 0) != p.Second.Amount);
    }

    public partial class BudgetEditRow : ObservableObject, ICheckRow
    {
        [ObservableProperty] private string _owner = Owners.All;
        [ObservableProperty] private string _category = "전체";
        [ObservableProperty] private string _amountText = "";
        [ObservableProperty] private bool _isChecked;   // 화면에서만 (저장 안 함)
    }

    // ── 설정 목록 체크 선택 (화면에서만 쓰는 값, 저장 안 함) ──
    public interface ICheckRow : System.ComponentModel.INotifyPropertyChanged
    {
        bool IsChecked { get; set; }
    }

    /// <summary>분류 한 줄 (이름 + 체크)</summary>
    public partial class CategoryCheckRow : ObservableObject, ICheckRow
    {
        public CategoryCheckRow(string name) { Name = name; }
        public string Name { get; }
        [ObservableProperty] private bool _isChecked;
    }

    /// <summary>설정 화면 계좌 줄 = AccountRow + 체크</summary>
    public class AccountCheckRow : AccountRow, ICheckRow
    {
        public AccountCheckRow(AccountInfo a, HomeManager.Transaction.Services.LedgerStore store) : base(a, store) { }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { if (_isChecked == value) return; _isChecked = value; PropertyChanged?.Invoke(this, new(nameof(IsChecked))); }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>설정 화면 카드 줄 = CardRow + 체크</summary>
    public class CardCheckRow : CardRow, ICheckRow
    {
        public CardCheckRow(CardInfo c, HomeManager.Transaction.Services.LedgerStore store, decimal thisMonth, decimal lastMonth) : base(c, store, thisMonth, lastMonth) { }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { if (_isChecked == value) return; _isChecked = value; PropertyChanged?.Invoke(this, new(nameof(IsChecked))); }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>한 목록의 체크 상태: 머리줄 '전체 선택', 선택 수, '선택 삭제 (N)' 글자</summary>
    public class CheckGroup : ObservableObject
    {
        private List<ICheckRow> _rows = new();
        private bool _sync;
        public void Attach(IEnumerable<ICheckRow> rows)
        {
            foreach (var r in _rows) r.PropertyChanged -= OnRow;
            _rows = rows.ToList();
            foreach (var r in _rows) r.PropertyChanged += OnRow;
            Notify();
        }
        private void OnRow(object? s, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ICheckRow.IsChecked) && !_sync) Notify();
        }
        public int CheckedCount => _rows.Count(r => r.IsChecked);
        public bool HasChecked => CheckedCount > 0;
        public string DeleteText => $"선택 삭제 ({CheckedCount})";
        /// <summary>보이는 줄 모두 체크/해제</summary>
        public bool AllChecked
        {
            get => _rows.Count > 0 && _rows.All(r => r.IsChecked);
            set
            {
                _sync = true;
                foreach (var r in _rows) r.IsChecked = value;
                _sync = false;
                Notify();
            }
        }
        private void Notify()
        {
            foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteText), nameof(AllChecked) }) OnPropertyChanged(p);
        }
    }
}

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>로그 한 줄: [HH:mm:ss] [LEVEL] [PC] 내용</summary>
    public class LogLine
    {
        public string Raw { get; init; } = "";
        public string Time { get; init; } = "";
        public string Level { get; init; } = "INFO";
        public string Machine { get; init; } = "";
        public string Text { get; init; } = "";
        public string LevelText => Level switch { "ERROR" => "오류", "WARN" => "주의", _ => "정보" };
        public string Color => Level switch { "ERROR" => "#E5484D", "WARN" => "#F39C12", _ => "#6B7280" };

        private static readonly System.Text.RegularExpressions.Regex Rx =
            new(@"^\[(?<t>[^\]]+)\] \[(?<l>[A-Z ]+)\](?: \[(?<m>[^\]]*)\])? ?(?<x>.*)$");

        public static LogLine Parse(string raw)
        {
            var m = Rx.Match(raw);
            if (!m.Success) return new LogLine { Raw = raw, Text = raw };
            var t = m.Groups["t"].Value;
            if (t.Length > 8) t = t[..8];
            return new LogLine { Raw = raw, Time = t, Level = m.Groups["l"].Value.Trim(), Machine = m.Groups["m"].Value, Text = m.Groups["x"].Value };
        }
    }
}
