using HomeManager.Transaction.Models;
using HomeManager.Transaction.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Transaction.Views
{
    /// <summary>입력/수정 팝업 창 띄우기</summary>
    public static class Dialogs
    {
        public static bool EditEntry(LedgerEntry? entry, DateTime? date, string owner, bool isCopy = false,
                                     Action<LedgerEntry>? beforeSave = null, string? title = null, string notice = "") =>
            Show(new EntryEditorViewModel(entry, date, owner, isCopy) { BeforeSave = beforeSave, TitleOverride = title, Notice = notice }, new EntryEditorView(), 560);

        public static bool EditAccount(AccountInfo? a, string owner) =>
            a != null && AccountKinds.IsLoan(a.Kind) ? EditLoan(a, owner)
            : Show(new AccountEditorViewModel(a, owner), new AccountEditorView(), 520);

        public static bool EditLoan(AccountInfo? a, string owner) =>
            Show(new LoanEditorViewModel(a, owner), new LoanEditorView(), 560);

        /// <summary>대출 납입 기록 (payDate: 그 회차 납입일, null이면 이번 달)</summary>
        public static bool RecordLoanPayment(AccountInfo loan, DateTime? payDate = null) =>
            Show(new LoanPaymentViewModel(loan, payDate), new LoanPaymentView(), 500);

        public static bool EditCard(CardInfo? c, string owner) =>
            Show(new CardEditorViewModel(c, owner), new CardEditorView(), 500);

        public static bool EditRecurring(RecurringItem? r, string owner) =>
            Show(new RecurringEditorViewModel(r, owner), new RecurringEditorView(), 560);

        public static bool EditVehicle(VehicleInfo? v, string owner) =>
            Show(new VehicleEditorViewModel(v, owner), new VehicleEditorView(), 460);

        public static bool EditCarRecord(CarRecordKind kind, object? log, string vehicleId, string owner) =>
            Show(new CarRecordEditorViewModel(kind, log, vehicleId, owner), new CarRecordEditorView(), 540);

        public static bool EditStock(StockHolding? s, string owner) =>
            Show(new StockEditorViewModel(s, owner), new StockEditorView(), 540);

        public static void ShowCardStatement(CardInfo c)
        {
            var vm = new CardStatementViewModel(c);
            Show(vm, new CardStatementView(), 640);
            vm.Detach();
        }

        /// <summary>통장 내역 (그동안 들어오고 나간 돈 + 잔액)</summary>
        public static void ShowAccountStatement(AccountInfo a)
        {
            var vm = new AccountStatementViewModel(a);
            Show(vm, new AccountStatementView(), 860);
            vm.Detach();
        }

        private static bool Show(EditorBase vm, FrameworkElement view, double width)
        {
            view.DataContext = vm;
            var win = new Window
            {
                Title = vm.GetType().GetProperty("Title")?.GetValue(vm)?.ToString() ?? "",
                Width = width,
                SizeToContent = SizeToContent.Height,
                MaxHeight = SystemParameters.WorkArea.Height - 40,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = (System.Windows.Media.Brush)Application.Current.Resources["BgBrush"],
                Content = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new Border { Padding = new Thickness(24, 18, 24, 18), Child = view }
                }
            };
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
            if (owner != null && owner != win) { win.Owner = owner; win.Icon = Application.Current.MainWindow?.Icon; }
            bool result = false;
            vm.CloseRequested += ok => { result = ok; win.Close(); };
            win.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { win.Close(); e.Handled = true; }
            };
            win.ShowDialog();
            return result;
        }
    }
}
