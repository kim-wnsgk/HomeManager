using System.ComponentModel;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 내역 입력/수정 창. PC EntryEditorView(HomeManager.Transaction/Views/EntryEditorView.xaml) + Dialogs.Show(폭 560)를 옮김.
/// 어두운 바탕 위 가운데 창. 데이터·규칙은 폰과 같은 EntryEditorVM.
/// </summary>
public static class EntryDesk
{
	public static Task OpenAsync(EntryEditorVM vm) => Shell.Current.Navigation.PushModalAsync(new EntryDeskPage(vm), false);
}

internal class EntryDeskPage : ContentPage
{
	internal static EntryDeskPage? Current;   // Esc 키가 닫을 창

	private const double DialogWidth = 560;   // PC Dialogs.EditEntry 폭
	private static readonly Color Purple = Color.FromArgb("#5B3FB8");
	private static readonly Color PurpleBg = Color.FromArgb("#F4F0FD");

	private readonly EntryEditorVM _vm;
	private readonly Entry _amount;
	private readonly Grid _typeBox = new() { ColumnSpacing = 0 };
	private readonly HorizontalStackLayout _owners = new() { Spacing = 0 };
	private readonly Action<string> _refreshMethod;
	private readonly Picker _category;
	private readonly FlexLayout _hints = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, 6, 0, 0) };
	private readonly FlexLayout _quickPicks = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
	private readonly VerticalStackLayout _quickBox = new();
	private readonly Label _billToggleText = DK.T("", 12.5, true, Purple);
	private readonly Label _billArrow = DK.T("▾", 11, false, Purple);
	private readonly VerticalStackLayout _billList = new();
	private readonly Border _billListBox;
	private readonly Border _billToggle;
	private bool _showBill, _closed, _syncingCategory;

	public EntryDeskPage(EntryEditorVM vm)
	{
		_vm = vm;
		vm.ShowAllCategories = true;   // 맥은 분류를 드롭다운으로 고르니 전부 (많이 쓴 순)
		BindingContext = vm;
		Title = vm.Title;
		BackgroundColor = Color.FromArgb("#66000000");   // 투명이면 맥에서도 뒤 화면 위에 겹쳐 뜸
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);

		var body = new VerticalStackLayout();

		// ── 제목 (PC SectionTitle, 아래 10) ──
		var title = DK.SectionTitle(vm.Title); title.Margin = new Thickness(0, 0, 0, 10);
		body.Add(title);
		// 영수증으로 채웠을 때: 무엇을 읽었는지 (PC와 같은 노란 띠)
		if (vm.HasNotice)
			body.Add(new Border
			{
				BackgroundColor = Color.FromArgb("#FFF6DD"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
				Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 10),
				Content = DK.T(vm.Notice, 12.5, false, Color.FromArgb("#7A5A00")),
			});

		// ── 구분: 지출 / 수입 / 이체 / 카드대금 (회색 칸 안에 4등분 알약) ──
		for (int i = 0; i < 4; i++) _typeBox.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		body.Add(new Border
		{
			BackgroundColor = Color.FromArgb("#EEF1F6"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = 4, Content = _typeBox,
		});

		// ── 자주 쓰는 내역 (새로 쓸 때만, 누르면 한 번에 채움) ──
		_quickBox.Add(DK.FieldLabel("자주 쓰는 내역 (누르면 채워져요)"));
		_quickBox.Add(_quickPicks);
		body.Add(_quickBox);

		// ── 금액 ──
		body.Add(DK.FieldLabel("금액"));
		_amount = new Entry { FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End, Keyboard = Keyboard.Numeric, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		_amount.SetBinding(Entry.TextProperty, nameof(EntryEditorVM.AmountText));
		_amount.Completed += (_, _) => Save();
		var amountBox = DK.Input(_amount); amountBox.MinimumHeightRequest = 44;
		body.Add(amountBox);
		var quick = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
		foreach (var (t, v) in new[] { ("+1천", "1000"), ("+1만", "10000"), ("+5만", "50000"), ("+10만", "100000"), ("지우기", "C") })
			quick.Add(Small(t, () => vm.AddAmountCommand.Execute(v)));
		var preview = DK.B(nameof(EntryEditorVM.AmountPreview), 12, false, DK.Sub);
		preview.HorizontalOptions = LayoutOptions.End;
		var quickRow = DK.Cols("Auto,*", 8, quick, preview); quickRow.Margin = new Thickness(0, 6, 0, 0);
		body.Add(quickRow);

		// ── 날짜 / 누구? ──
		var dateCol = DK.Stack(0, DK.FieldLabel("날짜"), DK.Date(nameof(EntryEditorVM.Date)),
			Pad(DK.Row(8, Link("오늘", () => vm.SetDateCommand.Execute("오늘")), Link("어제", () => vm.SetDateCommand.Execute("어제")), Link("그제", () => vm.SetDateCommand.Execute("그제"))), new Thickness(4, 4, 0, 0)));
		var ownerCol = DK.Stack(0, DK.FieldLabel("누구?"), _owners);
		var dateOwner = DK.Cols("*,16,*", 0, dateCol, new ContentView(), ownerCol);
		dateOwner.Margin = new Thickness(0, 4, 0, 0);
		body.Add(dateOwner);

		// ── 카드대금 (보라 상자) ──
		var stmtHead = DK.FieldLabel("어떤 신용카드 대금인가요?");
		var noCredit = DK.T("등록된 신용카드가 없어요. [설정 › 카드]에서 추가하세요.", 12, false, DK.Warning);
		noCredit.Margin = new Thickness(0, 4, 0, 0);
		var billHint = DK.B(nameof(EntryEditorVM.BillHint), 12, false, Purple);
		billHint.LineBreakMode = LineBreakMode.WordWrap; billHint.Margin = new Thickness(0, 0, 8, 0);
		var billHintRow = DK.Cols("*,Auto", 0, billHint, Small("이 금액 넣기", () => vm.UseBillAmountCommand.Execute(null)));
		billHintRow.Margin = new Thickness(0, 8, 0, 0);
		var toggleIcon = Desktop.Icon(Desktop.Icons.List, Purple, 13);
		_billToggle = new Border
		{
			BackgroundColor = Colors.White, Stroke = Color.FromArgb("#D9CFF5"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(12, 8), Margin = new Thickness(0, 10, 0, 6),
			Content = DK.Cols("Auto,*,Auto", 8, toggleIcon, _billToggleText, _billArrow),
		};
		Desktop.Tap(_billToggle, () => { _showBill = !_showBill; RefreshBill(); }, Color.FromArgb("#FBF9FF"));
		_billListBox = new Border
		{
			BackgroundColor = Colors.White, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = 4,
			Content = new ScrollView { Content = _billList, MaximumHeightRequest = 190 },
		};
		var cardPay = new Border
		{
			BackgroundColor = PurpleBg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(14, 4, 14, 12), Margin = new Thickness(0, 12, 0, 0),
			Content = DK.Stack(0, stmtHead, DK.Picker(nameof(EntryEditorVM.CreditCards), nameof(EntryEditorVM.ToCard), nameof(Opt.Display)),
				noCredit, billHintRow, _billToggle, _billListBox),
		};
		Show(cardPay, nameof(EntryEditorVM.IsCardPayment));
		noCredit.IsVisible = vm.CreditCards.Count == 0;
		body.Add(cardPay);
		void billHintVis() => billHintRow.IsVisible = !string.IsNullOrEmpty(vm.BillHint);
		billHintVis();

		// ── 내용 / 분류 ──
		var desc = DK.Entry(nameof(EntryEditorVM.Description));
		if (desc.Content is Entry de) { de.Completed += (_, _) => Save(); de.ClearButtonVisibility = ClearButtonVisibility.WhileEditing; }
		_category = new Picker { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		_category.SelectedIndexChanged += (_, _) => { if (!_syncingCategory && _category.SelectedItem is string c) vm.Category = c; };
		var descCat = DK.Cols("*,16,*", 0,
			DK.Stack(0, DK.FieldLabel("내용 (예: 이마트 장보기)"), desc, _hints),
			new ContentView(),
			DK.Stack(0, DK.FieldLabel("분류"), DK.Input(_category)));
		Show(descCat, nameof(EntryEditorVM.ShowDescription));
		body.Add(descCat);

		// ── 지출: 결제 수단 ──
		var (methodView, refreshMethod) = DK.Seg(PayMethods.List, vm.Method, m => vm.Method = m);
		_refreshMethod = refreshMethod;
		var method = DK.Stack(0, DK.FieldLabel("결제 수단"), methodView);
		Show(method, nameof(EntryEditorVM.IsExpense));
		body.Add(method);

		// ── 카드 / 할부 ──
		var noCards = DK.T("등록된 카드가 없어요. [설정 › 카드]에서 추가하세요.", 12, false, DK.Warning);
		noCards.Margin = new Thickness(0, 4, 0, 0);
		Show(noCards, nameof(EntryEditorVM.NoCards));
		var inst = DK.Stack(0, DK.FieldLabel("할부"), DK.Picker(nameof(EntryEditorVM.InstallmentList), nameof(EntryEditorVM.Installment)));
		Show(inst, nameof(EntryEditorVM.ShowInstallment));
		var card = DK.Cols("*,16,140", 0,
			DK.Stack(0, DK.FieldLabel("어떤 카드?"), DK.Picker(nameof(EntryEditorVM.Cards), nameof(EntryEditorVM.Card), nameof(Opt.Display)), noCards),
			new ContentView(), inst);
		Show(card, nameof(EntryEditorVM.ShowCard));
		body.Add(card);

		// ── 즉시결제 (보라 상자 + 체크) ──
		var check = new CheckBox { Color = Purple, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(-6, -6, 0, 0) };
		check.SetBinding(CheckBox.IsCheckedProperty, nameof(EntryEditorVM.PayImmediately));
		var payText = DK.Stack(2, DK.T("즉시결제 (카드값을 바로 갚음)", 13, true, Purple),
			new Label { Text = "체크하면 같은 날 결제 계좌에서 바로 빠져나간 것으로 처리해요. 결제일 청구액에서는 빠집니다.", FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.WordWrap });
		Desktop.Tap(payText, () => vm.PayImmediately = !vm.PayImmediately, null);
		var payNow = new Border
		{
			BackgroundColor = PurpleBg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(12, 8), Margin = new Thickness(0, 10, 0, 0), Content = DK.Cols("Auto,*", 0, check, payText),
		};
		Show(payNow, nameof(EntryEditorVM.ShowPayNow));
		body.Add(payNow);

		// ── 계좌 / 받는 계좌 ──
		var acc = DK.Stack(0, DK.B(nameof(EntryEditorVM.AccountLabel), 12, false, DK.Sub), DK.Picker(nameof(EntryEditorVM.Accounts), nameof(EntryEditorVM.Account), nameof(Opt.Display)));
		((View)acc.Children[0]).Margin = new Thickness(0, 10, 0, 4);
		Show(acc, nameof(EntryEditorVM.ShowAccount));
		body.Add(acc);
		var toAcc = DK.Stack(0, DK.FieldLabel("받는 계좌"), DK.Picker(nameof(EntryEditorVM.Accounts), nameof(EntryEditorVM.ToAccount), nameof(Opt.Display)));
		Show(toAcc, nameof(EntryEditorVM.IsTransfer));
		body.Add(toAcc);

		// ── 설명 (파란 옅은 상자) ──
		var hint = DK.B(nameof(EntryEditorVM.MethodHint), 12, false, Color.FromArgb("#2C4DB8"));
		hint.LineBreakMode = LineBreakMode.WordWrap;
		var hintBox = new Border
		{
			BackgroundColor = DK.PrimaryLight, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(10, 7), Margin = new Thickness(0, 10, 0, 0), Content = hint,
		};
		body.Add(hintBox);
		void hintVis() => hintBox.IsVisible = !string.IsNullOrEmpty(vm.MethodHint);
		hintVis();

		// ── 메모 ──
		body.Add(DK.FieldLabel("메모 (선택)"));
		var memo = DK.Entry(nameof(EntryEditorVM.Memo));
		if (memo.Content is Entry me) me.Completed += (_, _) => Save();
		body.Add(memo);

		// ── 오류 ──
		var err = DK.B(nameof(EntryEditorVM.Error), 13, false, DK.Error);
		err.LineBreakMode = LineBreakMode.WordWrap; err.Margin = new Thickness(0, 12, 0, 0);
		body.Add(err);
		void errVis() => err.IsVisible = !string.IsNullOrEmpty(vm.Error);
		errVis();

		// ── 버튼: 왼쪽 삭제, 오른쪽 취소 · 저장 후 계속 입력 · 저장 (Enter) ──
		var del = DK.DangerButton("삭제", () => vm.DeleteCommand.Execute(null));
		del.IsVisible = vm.IsEdit;
		var right = DK.Row(8, DK.SecondaryButton("취소", Close));
		if (!vm.IsEdit) right.Add(DK.SecondaryButton("저장 후 계속 입력", () => vm.SaveAndNewCommand.Execute(null)));
		var save = DK.PrimaryButton("저장 (Enter)", Save);
		save.Padding = new Thickness(22, 9);
		right.Add(save);
		right.HorizontalOptions = LayoutOptions.End;
		var buttons = DK.Cols("Auto,*", 0, del, right);
		buttons.Margin = new Thickness(0, 18, 0, 0);
		body.Add(buttons);

		// ── 창 (PC 창: 제목줄 + 회색 바탕 + 안쪽 24,18) ──
		var closeX = new Label { Text = "✕", FontSize = 13, TextColor = DK.Sub, Padding = new Thickness(10, 4), VerticalOptions = LayoutOptions.Center };
		Desktop.Tap(closeX, Close, DK.Hover);
		var titleBar = DK.Cols("*,Auto", 0, DK.T(vm.Title, 12.5, false, DK.Text), closeX);
		titleBar.Padding = new Thickness(14, 6, 6, 6);
		titleBar.BackgroundColor = Colors.White;
		var scroll = new ScrollView { Content = new ContentView { Padding = new Thickness(24, 18), Content = body } };
		var frame = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
		frame.Add(titleBar, 0, 0);
		frame.Add(new BoxView { HeightRequest = 1, Color = DK.Line }, 0, 1);
		frame.Add(scroll, 0, 2);
		var dialog = new Border
		{
			WidthRequest = DialogWidth, BackgroundColor = DK.Bg, Stroke = Color.FromArgb("#C9CED8"), StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 10 }, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
			Content = frame,
			Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.25f, Radius = 30, Offset = new Point(0, 8) },
		};
		// 창 높이 - 40 까지만 (PC MaxHeight = 작업영역 - 40)
		SizeChanged += (_, _) => { if (Height > 0) dialog.MaximumHeightRequest = Height - 40; };
		Content = new Grid { Children = { dialog } };

		// ── VM 바뀜 → 그리기 ──
		RefreshType(); RefreshOwner(); RefreshCategory(); RefreshHints(); RefreshBill(); RefreshQuick();
		vm.PropertyChanged += OnVm;
		_vmHandlers = name =>
		{
			switch (name)
			{
				case nameof(EntryEditorVM.TypeChips): RefreshType(); break;
				case nameof(EntryEditorVM.OwnerChips): RefreshOwner(); break;
				case nameof(EntryEditorVM.MethodChips): _refreshMethod(vm.Method); break;
				case nameof(EntryEditorVM.CategoryChips): RefreshCategory(); break;
				case nameof(EntryEditorVM.DescriptionHints): RefreshHints(); break;
				case nameof(EntryEditorVM.QuickChips): RefreshQuick(); break;
				case nameof(EntryEditorVM.BillHint): billHintVis(); break;
				case nameof(EntryEditorVM.BillEntries): RefreshBill(); break;
				case nameof(EntryEditorVM.MethodHint): hintVis(); break;
				case nameof(EntryEditorVM.Error): errVis(); break;
				case nameof(EntryEditorVM.CreditCards): noCredit.IsVisible = vm.CreditCards.Count == 0; break;
				case nameof(EntryEditorVM.Owner): RefreshOwner(); break;
				case nameof(EntryEditorVM.Method): _refreshMethod(vm.Method); break;
				case nameof(EntryEditorVM.Category): RefreshCategory(); break;
				// 저장 후 계속 입력 → 금액칸으로 (PC와 같음)
				case nameof(EntryEditorVM.AmountText) when vm.AmountText == "": _amount.Focus(); break;
			}
		};
		vm.CloseRequested += OnCloseRequested;
	}

	private readonly Action<string?> _vmHandlers;
	private void OnVm(object? s, PropertyChangedEventArgs e) => MainThread.BeginInvokeOnMainThread(() => _vmHandlers(e.PropertyName));
	private void OnCloseRequested() => MainThread.BeginInvokeOnMainThread(Close);

	// ── 그리기 ──
	private void RefreshType()
	{
		_typeBox.Children.Clear();
		int i = 0;
		foreach (var t in EntryTypes.List.Take(4))
		{
			var on = t == _vm.Type;
			var b = new Border
			{
				BackgroundColor = on ? DK.Primary : Colors.White, Stroke = on ? DK.Primary : DK.ButtonLine, StrokeThickness = 1,
				StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = new Thickness(6, 8), Margin = new Thickness(2, 0),
				Content = new Label { Text = t, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center, TextColor = on ? Colors.White : DK.Text, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None },
			};
			var v = t;
			Desktop.Tap(b, () => _vm.SetTypeCommand.Execute(v), on ? null : DK.Hover);
			_typeBox.Add(b, i++, 0);
		}
	}

	/// <summary>PC OwnerRadio: 사람 색 점 + 이름, 고르면 사람 색 바탕</summary>
	private void RefreshOwner()
	{
		_owners.Children.Clear();
		foreach (var o in new[] { Owners.Husband, Owners.Wife, Owners.Joint })
		{
			var on = o == _vm.Owner;
			var color = AppState.OwnerColor(o);
			var row = DK.Row(6, new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = on ? Colors.White : color, VerticalOptions = LayoutOptions.Center },
				DK.T(o, 13, on, on ? Colors.White : DK.Text));
			var b = new Border
			{
				BackgroundColor = on ? color : Colors.White, Stroke = on ? color : DK.FieldLine, StrokeThickness = 1.5,
				StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = new Thickness(12, 6), Margin = new Thickness(0, 0, 6, 0), Content = row,
			};
			var v = o;
			Desktop.Tap(b, () => _vm.SetOwnerCommand.Execute(v), on ? null : DK.Hover);
			_owners.Add(b);
		}
	}

	private void RefreshCategory()
	{
		_syncingCategory = true;
		var list = _vm.CategoryChips.Select(c => c.Value).ToList();
		if (!string.IsNullOrEmpty(_vm.Category) && !list.Contains(_vm.Category)) list.Insert(0, _vm.Category);
		if (_category.ItemsSource is not List<string> old || !old.SequenceEqual(list)) _category.ItemsSource = list;
		_category.SelectedItem = _vm.Category;
		_syncingCategory = false;
	}

	/// <summary>자주 쓰는 내역 버튼 (PC·폰과 같음)</summary>
	private void RefreshQuick()
	{
		_quickPicks.Children.Clear();
		foreach (var q in _vm.QuickChips)
		{
			var b = Small(q.Text, () => _vm.ApplyQuickCommand.Execute(q.Value));
			b.Margin = new Thickness(0, 0, 4, 4);
			_quickPicks.Children.Add(b);
		}
		_quickBox.IsVisible = _vm.HasQuick;
	}

	/// <summary>PC의 "최근 내용" 콤보 대신: 비슷한 예전 내용 작은 버튼</summary>
	private void RefreshHints()
	{
		_hints.Children.Clear();
		foreach (var h in _vm.DescriptionHints)
		{
			var b = Small(h.Text, () => _vm.PickDescriptionCommand.Execute(h.Value));
			b.Margin = new Thickness(0, 0, 4, 4);
			_hints.Children.Add(b);
		}
		_hints.IsVisible = _hints.Children.Count > 0;
	}

	private void RefreshBill()
	{
		var list = _vm.BillEntries;
		_billToggle.IsVisible = list.Count > 0;
		_billToggleText.Text = list.Count == 0 ? "" : $"결제내역 {list.Count}건 · {list.Sum(r => r.Entry.Amount):N0}원 " + (_showBill ? "접기" : "보기");
		_billArrow.Text = _showBill ? "▴" : "▾";
		_billListBox.IsVisible = _showBill && list.Count > 0;
		_billList.Children.Clear();
		if (!_billListBox.IsVisible) return;
		foreach (var it in list)
		{
			var name = new Label { FontSize = 12, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
			name.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = it.Entry.Description + " ", TextColor = DK.Text },
					new Span { Text = it.Entry.Category, TextColor = DK.Sub, FontSize = 11 },
				},
			};
			var row = DK.Cols("72,*,Auto", 0, DK.T(it.Entry.Date.ToString("M.d (ddd)"), 11, false, DK.Sub), name, DK.T($"{it.Entry.Amount:N0}원", 12, true));
			row.Margin = new Thickness(6, 3);
			_billList.Add(row);
		}
	}

	// ── 동작 ──
	private void Save() { if (!_closed) _vm.SaveCommand.Execute(null); }

	internal async void Close()
	{
		if (_closed) return;
		_closed = true;
		_vm.PropertyChanged -= OnVm;
		_vm.CloseRequested -= OnCloseRequested;
		if (Current == this) Current = null;
		if (Navigation.ModalStack.Contains(this)) await Navigation.PopModalAsync(false);
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Current = this;
		Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () =>
		{
			_amount.Focus();
			_amount.CursorPosition = 0;
			_amount.SelectionLength = _amount.Text?.Length ?? 0;
		});
	}

	protected override bool OnBackButtonPressed() { Close(); return true; }

	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();
#if MACCATALYST || IOS
		EscKey.Attach(this);
#endif
	}

	// ── 작은 부품 (PC SmallButton / LinkButton) ──
	private static Border Small(string text, Action onTap)
	{
		var b = new Border
		{
			BackgroundColor = Colors.White, Stroke = DK.ButtonLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(8, 3), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
			Content = new Label { Text = text, FontSize = 12, TextColor = DK.Text },
		};
		Desktop.Tap(b, onTap, DK.Bg);
		return b;
	}
	private static Label Link(string text, Action onTap) { var l = DK.LinkButton(text, onTap); l.FontSize = 12; return l; }
	private static View Pad(View v, Thickness m) { v.Margin = m; return v; }

	/// <summary>VM의 bool 속성으로 보이기/숨기기</summary>
	private static void Show(VisualElement v, string boolPath) => v.SetBinding(IsVisibleProperty, boolPath);
}

#if MACCATALYST || IOS
/// <summary>Esc 키 = 닫기 (PC Dialogs.Show의 PreviewKeyDown Escape). 창의 뷰컨트롤러에 키 명령을 붙임</summary>
internal static class EscKey
{
	public static void Attach(EntryDeskPage page)
	{
		if (page.Handler is not Microsoft.Maui.IPlatformViewHandler h || h.ViewController is not UIKit.UIViewController vc) return;
		if (vc.KeyCommands?.Any(k => k.Input == UIKit.UIKeyCommand.Escape) == true) return;
		var cmd = UIKit.UIKeyCommand.Create(new Foundation.NSString(UIKit.UIKeyCommand.Escape), 0, new ObjCRuntime.Selector("hmDeskEscape:"));
		if (OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsIOSVersionAtLeast(15)) cmd.WantsPriorityOverSystemBehavior = true;
		vc.AddKeyCommand(cmd);
	}
}

/// <summary>모든 UIViewController에 hmDeskEscape: 를 붙임 (키 명령이 부르는 곳)</summary>
[ObjCRuntime.Category(typeof(UIKit.UIViewController))]
internal static class EscKeyCategory
{
	[Foundation.Export("hmDeskEscape:")]
	public static void HmDeskEscape(this UIKit.UIViewController self, UIKit.UIKeyCommand cmd) =>
		MainThread.BeginInvokeOnMainThread(() => EntryDeskPage.Current?.Close());
}
#endif
