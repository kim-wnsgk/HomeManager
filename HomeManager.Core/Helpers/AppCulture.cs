using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace HomeManager.Core.Helpers
{
    /// <summary>앱 전체 한국어 형식: 날짜칸은 "2026.11.29 (일)"처럼 요일까지 보이게</summary>
    public static class AppCulture
    {
        private static bool _applied;
        public static CultureInfo Korean { get; } = Create();

        private static CultureInfo Create()
        {
            var ko = new CultureInfo("ko-KR");
            ko.DateTimeFormat.ShortDatePattern = "yyyy.MM.dd (ddd)";
            return ko;
        }

        public static void Apply()
        {
            CultureInfo.DefaultThreadCurrentCulture = Korean;
            CultureInfo.DefaultThreadCurrentUICulture = Korean;
            Thread.CurrentThread.CurrentCulture = Korean;
            Thread.CurrentThread.CurrentUICulture = Korean;
            if (_applied) return;
            _applied = true;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Korean.IetfLanguageTag)));
        }
    }
}
