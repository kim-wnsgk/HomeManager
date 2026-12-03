using CommunityToolkit.Mvvm.Input;
using System.Windows;
using System.Windows.Input;

namespace HomeManager.Core.Helpers
{
    /// <summary>화면 아무 데서나 알림(토스트)을 띄우고 싶을 때 (가계부 화면이 받아서 보여줌)</summary>
    public static class AppToast
    {
        public static event Action<string>? Requested;
        public static void Show(string text) => Requested?.Invoke(text);
    }

    /// <summary>클립보드 복사 (계좌번호 복사 버튼·오른쪽 클릭 메뉴) — 맥·폰 Clip.cs와 같은 동작</summary>
    public static class Clip
    {
        public static ICommand CopyAccountNumber { get; } = new RelayCommand<string?>(n =>
        {
            if (string.IsNullOrWhiteSpace(n)) { AppToast.Show("계좌번호가 없어요"); return; }
            try { Clipboard.SetText(n.Trim()); AppToast.Show($"계좌번호를 복사했어요  ({n.Trim()})"); }
            catch { AppToast.Show("복사하지 못했어요. 다시 눌러 주세요"); }
        });
    }
}
