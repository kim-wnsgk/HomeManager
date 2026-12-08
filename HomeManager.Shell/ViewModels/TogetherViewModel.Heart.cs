using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Services;
using HomeManager.Together;

namespace HomeManager.Shell.ViewModels
{
    // ── 마음 나누기 줄 ──────────────────────────────────────────
    public class QuestionDayRow
    {
        public string DateText { get; init; } = "";
        public string Question { get; init; } = "";
        public string Husband { get; init; } = "";
        public string Wife { get; init; } = "";
    }

    public class NoteRow
    {
        public NoteRow(HeartNote n, string me) { N = n; _me = me; }
        private readonly string _me;
        public HeartNote N { get; }
        public string Emoji => HeartLogic.EmojiOf(N.Kind);
        public string Kind => N.Kind;
        public string Color => HeartLogic.ColorOf(N.Kind);
        public string Body => N.Body;
        public bool Liked => N.Liked;
        public string HeartGlyph => N.Liked ? "♥" : "♡";
        public bool IsCapsule => HeartLogic.IsCapsule(N);
        public string When => IsCapsule
            ? $"⏳ {N.CreatedAt:yyyy.M.d}에 쓴 타임캡슐"
            : $"{N.CreatedAt:M'/'d HH:mm}";
        public string SentState => N.From != _me ? "" :
            !HeartLogic.CanOpen(N) ? $"🔒 {HeartLogic.OpenOnText(N.OpenOn!.Value)}" :
            N.OpenedAt is { } o ? $"{N.To} 읽음 ✔ {o:M'/'d}" + (N.Liked ? " · ♥ 받았어요" : "") : "아직 안 읽었어요";
        public string SealedText => N.OpenOn is { } d ? $"{N.From}의 타임캡슐 · {HeartLogic.OpenOnText(d)}" : "";
    }

    public record KindChip(string Name, string Emoji, string Color);

    /// <summary>
    /// '우리 둘'의 마음 나누기 탭: 오늘의 질문 · 마음 쪽지(타임캡슐) · 데이트 뽑기 · 우리집 게임.
    /// 데이터는 hearts.json (HeartLogic). 데이트 뽑기에서 담은 건 together.json '가고 싶은 곳'으로 감
    /// </summary>
    public partial class TogetherViewModel
    {
        private static LifeStore<HeartData>? _hearts;
        public static LifeStore<HeartData> Hearts => _hearts ??= new LifeStore<HeartData>(HeartLogic.FileName);
        private HeartData H => Hearts.Data;

        public const string TabQuestion = "질문", TabNotes = "쪽지", TabDate = "뽑기", TabGame = "게임";

        /// <summary>우리집 게임 화면 (Shell이 넣어 줌 — 게임 탭을 처음 열 때 만듦)</summary>
        public static Func<object>? GameFactory;
        private object? _game;
        public object? Game => Tab == TabGame ? (_game ??= GameFactory?.Invoke()) : _game;
        public bool HasGame => GameFactory != null;

        private void SaveHearts(string label)
        {
            Hearts.Save(label);
            if (Hearts.LastError != null) ShowToast(Hearts.LastError);
            Refresh();   // 위쪽 요약("마음 쪽지 N")도 같이 바뀌게
            Changed?.Invoke();
        }

        /// <summary>메뉴 숫자에 더할 것 (안 읽은 쪽지 + 상대만 답한 오늘의 질문)</summary>
        public static int HeartPending()
        {
            try { Hearts.ReloadIfChanged(); return HeartLogic.Pending(Hearts.Data, DeviceSettings.Me); } catch { return 0; }
        }
        public static string HeartPendingText()
        {
            try { return HeartLogic.PendingText(Hearts.Data, DeviceSettings.Me); } catch { return ""; }
        }

        // ═══════════════ 오늘의 질문 ═══════════════
        [ObservableProperty] private string _questionTabText = "오늘의 질문";
        [ObservableProperty] private string _todayQuestion = "";
        [ObservableProperty] private string _todayLabel = "";
        [ObservableProperty] private string _myAnswer = "";
        [ObservableProperty] private string _myAnswerSaved = "";
        [ObservableProperty] private string _otherAnswer = "";
        [ObservableProperty] private string _otherState = "";
        [ObservableProperty] private bool _showOtherAnswer;
        [ObservableProperty] private string _streakText = "";
        [ObservableProperty] private List<QuestionDayRow> _pastQuestions = new();

        [RelayCommand] private void SaveAnswer()
        {
            var text = MyAnswer.Trim();
            if (text == "") { ShowToast("한 줄이라도 적어 주세요"); return; }
            var first = HeartLogic.AnswerOf(H, DateTime.Today, Me) == null;
            HeartLogic.SetAnswer(H, DateTime.Today, Me, text);
            SaveHearts($"오늘의 질문 답: {Me}");
            ShowToast(HeartLogic.BothAnswered(H, DateTime.Today) ? $"둘 다 답했어요 💞 {Other}의 답을 열어 봐요" :
                first ? $"답했어요. {Other}도 답하면 서로의 답이 보여요" : "답을 고쳤어요");
        }

        // ═══════════════ 마음 쪽지 · 타임캡슐 ═══════════════
        [ObservableProperty] private string _notesTabText = "마음 쪽지";
        public List<KindChip> KindChips { get; } = HeartLogic.NoteKinds.Select(k => new KindChip(k.Name, k.Emoji, k.Color)).ToList();
        [ObservableProperty] private string _nKind = "사랑해";
        [ObservableProperty] private string _nBody = "";
        [ObservableProperty] private bool _nCapsule;
        [ObservableProperty] private DateTime? _nOpenOn = DateTime.Today.AddYears(1);
        [ObservableProperty] private string _nError = "";
        [ObservableProperty] private int _unreadCount;
        [ObservableProperty] private NoteRow? _justOpened;
        [ObservableProperty] private List<NoteRow> _openedNotes = new();
        [ObservableProperty] private List<NoteRow> _sealedNotes = new();
        [ObservableProperty] private List<NoteRow> _sentNotes = new();
        public bool HasUnread => UnreadCount > 0;
        public bool HasJustOpened => JustOpened != null;
        public string JarText => UnreadCount > 0 ? $"{TogetherLogic.Ga(Other)} 보낸 쪽지 {UnreadCount}개가 들어 있어요" : "새 쪽지가 없어요. 먼저 보내 볼까요?";
        partial void OnUnreadCountChanged(int value) { OnPropertyChanged(nameof(HasUnread)); OnPropertyChanged(nameof(JarText)); }
        partial void OnJustOpenedChanged(NoteRow? value) => OnPropertyChanged(nameof(HasJustOpened));

        [RelayCommand] private void SetKind(string? k) { if (k != null) NKind = k; }
        [RelayCommand] private void SetOpenOn(string? when)
        {
            NCapsule = true;
            var t = DateTime.Today;
            NOpenOn = when switch { "100일" => t.AddDays(100), "6개월" => t.AddMonths(6), "1년" => t.AddYears(1), "3년" => t.AddYears(3), _ => NOpenOn };
        }

        [RelayCommand] private void SendNote()
        {
            var body = NBody.Trim();
            if (body == "") { NError = "마음을 한 줄 적어 주세요."; return; }
            if (NCapsule && (NOpenOn is not { } d || d.Date <= DateTime.Today)) { NError = "타임캡슐은 내일 이후 날짜로 정해 주세요."; return; }
            var n = new HeartNote { From = Me, To = Other, Kind = NKind, Body = body, OpenOn = NCapsule ? NOpenOn!.Value.Date : null };
            H.Notes.Add(n);
            NBody = ""; NError = ""; NCapsule = false;
            SaveHearts(n.OpenOn != null ? "타임캡슐 보냄" : $"마음 쪽지 보냄: {n.Kind}");
            ShowToast(n.OpenOn is { } o ? $"⏳ 타임캡슐을 묻었어요. {o:yyyy.M.d}에 {Other} 화면에서 열려요" : $"{HeartLogic.EmojiOf(n.Kind)} {Other}에게 쪽지를 보냈어요. 동기화되면 도착해요");
        }

        /// <summary>저금통에서 쪽지 하나 꺼내 읽기</summary>
        [RelayCommand] private void OpenNote()
        {
            var n = HeartLogic.Unread(H, Me).FirstOrDefault();
            if (n == null) return;
            n.OpenedAt = DateTime.Now;
            SaveHearts("마음 쪽지 읽음");
            JustOpened = new NoteRow(n, Me);
        }

        [RelayCommand] private void LikeNote(NoteRow? row)
        {
            if (row == null) return;
            row.N.Liked = !row.N.Liked;
            SaveHearts(row.N.Liked ? "마음 쪽지 ♥" : "마음 쪽지 ♥ 취소");
            if (JustOpened?.N == row.N) JustOpened = new NoteRow(row.N, Me);
        }

        [RelayCommand] private void CloseOpened() => JustOpened = null;

        // ═══════════════ 데이트 뽑기 ═══════════════
        private readonly Random _rnd = new();
        public string[] DateCats { get; } = new[] { "아무거나" }.Concat(HeartLogic.DateCategories).ToArray();
        [ObservableProperty] private string _dateCat = "아무거나";
        [ObservableProperty] private string _pickedText = "";
        [ObservableProperty] private string _pickedCat = "";
        [ObservableProperty] private string _pickedKind = "데이트";
        [ObservableProperty] private bool _picking;
        public bool HasPicked => PickedText != "";
        partial void OnPickedTextChanged(string value) => OnPropertyChanged(nameof(HasPicked));
        partial void OnDateCatChanged(string value) => _ = PickDate();

        [RelayCommand] private async Task PickDate()
        {
            if (Picking) return;
            Picking = true;
            var plans = Data.Memories.Select(m => m.Title).ToList();
            // 룰렛처럼 몇 번 바뀌다가 멈춤
            for (int i = 0; i < 9; i++)
            {
                var r = HeartLogic.Pick(DateCat, _rnd, plans.Append(PickedText));
                PickedText = r.Text; PickedCat = r.Cat; PickedKind = r.Kind;
                await Task.Delay(45 + i * 18);
            }
            Picking = false;
        }

        [RelayCommand] private void KeepDate()
        {
            if (!HasPicked) return;
            if (Data.Memories.Any(m => m.IsPlan && m.Title == PickedText)) { ShowToast("이미 '가고 싶은 곳'에 있어요"); return; }
            Data.Memories.Add(new TogetherMemory { IsPlan = true, Title = PickedText, Kind = PickedKind, By = Me });
            Save($"데이트 뽑기 → 가고 싶은 곳: {PickedText}");
            ShowToast("'추억 › 가고 싶은 곳'에 담았어요 💑");
        }

        // ═══════════════ 새로 그리기 ═══════════════
        partial void OnTabChanged(string? oldValue, string newValue)
        {
            if (newValue == TabGame) OnPropertyChanged(nameof(Game));
            if (newValue == TabDate && !HasPicked) _ = PickDate();
        }

        private void RefreshHearts()
        {
            Hearts.ReloadIfChanged();
            var me = Me; var other = Other; var today = DateTime.Today;
            TodayQuestion = HeartLogic.QuestionFor(today);
            TodayLabel = $"{today:M월 d일 dddd}의 질문";
            var mine = HeartLogic.AnswerOf(H, today, me);
            if (mine != null && (MyAnswer == "" || MyAnswer == MyAnswerSaved)) MyAnswer = mine.Body;
            MyAnswerSaved = mine?.Body ?? "";
            var theirs = HeartLogic.AnswerOf(H, today, other);
            ShowOtherAnswer = mine != null && theirs != null;
            OtherAnswer = ShowOtherAnswer ? theirs!.Body : "";
            OtherState = theirs == null ? $"{TogetherLogic.Ga(other)} 아직 답하지 않았어요"
                       : mine == null ? $"{TogetherLogic.Ga(other)} 답했어요! 나도 답하면 보여요 👀" : "";
            var s = HeartLogic.Streak(H);
            StreakText = s >= 2 ? $"🔥 {s}일 연속 둘 다 답했어요" : "";
            PastQuestions = HeartLogic.PastDays(H).Select(d => new QuestionDayRow
            {
                DateText = d.ToString(d.Year == today.Year ? "M월 d일 (ddd)" : "yyyy.M.d (ddd)"),
                Question = HeartLogic.QuestionFor(d),
                Husband = HeartLogic.AnswerOf(H, d, "남편")?.Body ?? "",
                Wife = HeartLogic.AnswerOf(H, d, "아내")?.Body ?? "",
            }).ToList();
            QuestionTabText = theirs != null && mine == null ? "오늘의 질문  1" : "오늘의 질문";

            UnreadCount = HeartLogic.Unread(H, me).Count;
            OpenedNotes = HeartLogic.Opened(H, me).Select(n => new NoteRow(n, me)).ToList();
            SealedNotes = HeartLogic.Sealed(H, me).Select(n => new NoteRow(n, me)).ToList();
            SentNotes = HeartLogic.Sent(H, me).Take(30).Select(n => new NoteRow(n, me)).ToList();
            NotesTabText = UnreadCount > 0 ? $"마음 쪽지  {UnreadCount}" : "마음 쪽지";
            OnPropertyChanged(nameof(JarText));
        }
    }
}
